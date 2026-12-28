using System.Net;
using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class InterpretadorDatagramaSnmpV1V2c : IInterpretadorDatagramaSnmp
{
    private readonly byte[][] comunidadesPermitidas;
    private const int TamanhoMaximo = 8192;
    private const int QuantidadeMaximaDeVarbinds = 256;
    private const string OidSysName = "1.3.6.1.2.1.1.5.0";
    private const string OidTrap = "1.3.6.1.6.3.1.1.4.1.0";

    public InterpretadorDatagramaSnmpV1V2c(IReadOnlySet<string> comunidadesAutorizadas)
    {
        ArgumentNullException.ThrowIfNull(comunidadesAutorizadas);
        if (comunidadesAutorizadas.Count == 0)
            throw new ArgumentException("Informe ao menos uma comunidade SNMP autorizada.", nameof(comunidadesAutorizadas));
        comunidadesPermitidas = comunidadesAutorizadas.Select(comunidade =>
        {
            if (string.IsNullOrWhiteSpace(comunidade)) throw new ArgumentException("Comunidade SNMP vazia.", nameof(comunidadesAutorizadas));
            byte[] bytes = Encoding.UTF8.GetBytes(comunidade);
            if (bytes.Length > 255) throw new ArgumentException("Comunidade SNMP excede 255 bytes.", nameof(comunidadesAutorizadas));
            return bytes;
        }).ToArray();
    }

    public ValueTask<NotificacaoSnmp?> InterpretarAsync(ReadOnlyMemory<byte> datagrama, IPEndPoint origem, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(origem);
        if (datagrama.IsEmpty || datagrama.Length > TamanhoMaximo)
            throw new InvalidDataException("Datagrama SNMP vazio ou acima do limite.");

        byte[] dados = datagrama.ToArray();
        var leitor = new LeitorBer(dados);
        var mensagem = leitor.Ler(0x30);
        leitor.ExigirFim();
        var campos = new LeitorBer(mensagem.Conteudo);
        long versao = campos.LerInteiro(0x02);
        if (versao is not (0 or 1))
            throw new InvalidDataException("Somente SNMPv1 e SNMPv2c são aceitos por este interpretador.");

        byte[] comunidade = campos.LerOctetos(0x04);
        if (comunidade.Length is 0 or > 255 || !ComunidadePermitida(comunidade))
            throw new UnauthorizedAccessException("Comunidade SNMP não autorizada.");

        var pdu = campos.LerQualquer([0xA4, 0xA6, 0xA7]);
        campos.ExigirFim();
        var corpo = new LeitorBer(pdu.Conteudo);
        string oid;
        List<VariavelDeNotificacaoSnmp> variaveis;
        string? nome = null;

        if (pdu.Tag == 0xA4)
        {
            if (versao != 0) throw new InvalidDataException("PDU Trap v1 incompatível com a versão declarada.");
            oid = InterpretarTrapV1(corpo, out variaveis);
        }
        else
        {
            if (versao != 1) throw new InvalidDataException("PDU SNMPv2c incompatível com a versão declarada.");
            _ = corpo.LerInteiro(0x02);
            long status = corpo.LerInteiro(0x02);
            long indice = corpo.LerInteiro(0x02);
            if (status != 0 || indice != 0) throw new InvalidDataException("Campos de erro inválidos em SNMP Trap v2c.");
            var lista = corpo.Ler(0x30);
            corpo.ExigirFim();
            variaveis = InterpretarVarbinds(lista.Conteudo);
            if (variaveis.Count < 2
                || variaveis[0].Oid != "1.3.6.1.2.1.1.3.0"
                || variaveis[0].Tipo != nameof(TipoSnmp.TimeTicks)
                || variaveis[1].Oid != OidTrap
                || variaveis[1].Tipo != nameof(TipoSnmp.ObjectId))
                throw new InvalidDataException("Trap v2c não respeita a ordem obrigatória de sysUpTime.0 e snmpTrapOID.0.");
            oid = variaveis[1].Valor;
            nome = variaveis.FirstOrDefault(v => v.Oid == OidSysName)?.Valor;
        }

        if (!NormalizadorDeNotificacoesSnmp.OidValido(oid))
            throw new InvalidDataException("OID de notificação inválido.");

        return ValueTask.FromResult<NotificacaoSnmp?>(new NotificacaoSnmp(
            IdentidadeDeNotificacaoSnmp.Criar(datagrama.Span), DateTimeOffset.UtcNow, (origem.Address.IsIPv4MappedToIPv6 ? origem.Address.MapToIPv4() : origem.Address).ToString(),
            versao == 0 ? VersaoNotificacaoSnmp.V1 : VersaoNotificacaoSnmp.V2c,
            oid, nome, variaveis, pdu.Tag == 0xA6));
    }

    public byte[]? CriarConfirmacao(ReadOnlyMemory<byte> datagrama)
    {
        if (datagrama.IsEmpty || datagrama.Length > TamanhoMaximo) return null;
        var leitor = new LeitorBer(datagrama.ToArray());
        var mensagem = leitor.Ler(0x30);
        leitor.ExigirFim();
        var campos = new LeitorBer(mensagem.Conteudo);
        long versao = campos.LerInteiro(0x02);
        byte[] comunidade = campos.LerOctetos(0x04);
        var pdu = campos.LerQualquer([0xA4, 0xA6, 0xA7]);
        campos.ExigirFim();
        if (versao != 1 || pdu.Tag != 0xA6 || !ComunidadePermitida(comunidade)) return null;
        return CodificadorDeConfirmacaoInformSnmp.CriarRespostaV1V2c(datagrama.Span);
    }

    private bool ComunidadePermitida(byte[] recebida)
    {
        foreach (byte[] esperada in comunidadesPermitidas)
        {
            if (esperada.Length == recebida.Length && CryptographicOperations.FixedTimeEquals(esperada, recebida))
                return true;
        }
        return false;
    }

    private static string InterpretarTrapV1(LeitorBer corpo, out List<VariavelDeNotificacaoSnmp> variaveis)
    {
        var empresaTlv = corpo.Ler(0x06);
        string empresa = DecodificarOidEstrito(empresaTlv.Conteudo);
        var agente = corpo.Ler(0x40);
        if (agente.Conteudo.Length != 4) throw new InvalidDataException("AgentAddress SNMPv1 inválido.");
        long generico = corpo.LerInteiro(0x02);
        long especifico = corpo.LerInteiro(0x02);
        _ = corpo.LerInteiroSemSinal(0x43, 32);
        var lista = corpo.Ler(0x30);
        corpo.ExigirFim();
        if (generico is < 0 or > 6 || especifico < 0)
            throw new InvalidDataException("Tipo de Trap SNMPv1 inválido.");
        variaveis = InterpretarVarbinds(lista.Conteudo);
        string[] padroes = [
            "1.3.6.1.6.3.1.1.5.1", "1.3.6.1.6.3.1.1.5.2", "1.3.6.1.6.3.1.1.5.3",
            "1.3.6.1.6.3.1.1.5.4", "1.3.6.1.6.3.1.1.5.5", "1.3.6.1.6.3.1.1.5.6"
        ];
        if (generico < 6) return padroes[generico];
        return $"{empresa}.0.{especifico}";
    }

    private static string DecodificarOidEstrito(byte[] conteudo)
    {
        if (conteudo.Length == 0) throw new InvalidDataException("OID BER vazio.");
        bool inicioDeSubidentificador = true;
        foreach (byte octeto in conteudo)
        {
            if (inicioDeSubidentificador && octeto == 0x80)
                throw new InvalidDataException("OID BER não canônico.");
            inicioDeSubidentificador = (octeto & 0x80) == 0;
        }
        if (!inicioDeSubidentificador) throw new InvalidDataException("OID BER truncado.");
        return Ber.DecodificarOid(conteudo, 0, conteudo.Length);
    }

    private static List<VariavelDeNotificacaoSnmp> InterpretarVarbinds(byte[] conteudo)
    {
        var lista = new LeitorBer(conteudo);
        var resultado = new List<VariavelDeNotificacaoSnmp>();
        while (!lista.NoFim)
        {
            if (resultado.Count >= QuantidadeMaximaDeVarbinds) throw new InvalidDataException("Quantidade de varbinds excede o limite.");
            var sequencia = lista.Ler(0x30);
            var par = new LeitorBer(sequencia.Conteudo);
            var oidTlv = par.Ler(0x06);
            string oid = DecodificarOidEstrito(oidTlv.Conteudo);
            var valor = par.LerQualquer([0x02, 0x04, 0x05, 0x06, 0x40, 0x41, 0x42, 0x43, 0x44, 0x46, 0x80, 0x81, 0x82]);
            par.ExigirFim();
            if ((valor.Tag == 0x40 && valor.Conteudo.Length != 4)
                || (valor.Tag == 0x05 && valor.Conteudo.Length != 0)
                || (valor.Tag == 0x06 && valor.Conteudo.Length == 0))
                throw new InvalidDataException("Comprimento inválido para tipo de varbind.");
            if ((valor.Tag is 0x41 or 0x42 or 0x43)
                && (valor.Conteudo.Length is < 1 or > 5
                    || (valor.Conteudo.Length == 5 && valor.Conteudo[0] != 0)))
                throw new InvalidDataException("Contador SNMP de 32 bits excede o limite.");
            if (valor.Tag == 0x46
                && (valor.Conteudo.Length is < 1 or > 9
                    || (valor.Conteudo.Length == 9 && valor.Conteudo[0] != 0)))
                throw new InvalidDataException("Counter64 excede o limite.");
            ValorSnmp decodificado = valor.Tag == 0x06
                ? new ValorSnmp(TipoSnmp.ObjectId, Oid: DecodificarOidEstrito(valor.Conteudo))
                : Ber.DecodificarValor(valor.Tag, valor.Conteudo, 0, valor.Conteudo.Length);
            string tipo = decodificado.Kind.ToString();
            string texto = decodificado.ComoTexto();
            if (texto.Length > NormalizadorDeNotificacoesSnmp.TamanhoMaximoDeCampo)
                throw new InvalidDataException("Valor de varbind excede o limite.");
            resultado.Add(new VariavelDeNotificacaoSnmp(oid, tipo, texto));
        }
        return resultado;
    }

    private sealed class LeitorBer(byte[] dados)
    {
        private int posicao;
        public bool NoFim => posicao == dados.Length;

        public Tlv Ler(byte tagEsperada)
        {
            var tlv = LerQualquer([tagEsperada]);
            return tlv;
        }

        public Tlv LerQualquer(byte[] tags)
        {
            if (posicao > dados.Length - 2) throw new InvalidDataException("TLV BER truncado.");
            byte tag = dados[posicao++];
            if (!tags.Contains(tag)) throw new InvalidDataException("Tag BER inesperada.");
            int primeiro = dados[posicao++];
            int tamanho;
            if ((primeiro & 0x80) == 0) tamanho = primeiro;
            else
            {
                int octetos = primeiro & 0x7F;
                if (octetos is 0 or > 3 || posicao > dados.Length - octetos)
                    throw new InvalidDataException("Comprimento BER inválido.");
                if (dados[posicao] == 0) throw new InvalidDataException("Comprimento BER não canônico.");
                tamanho = 0;
                for (int i = 0; i < octetos; i++) tamanho = checked((tamanho << 8) | dados[posicao++]);
                if (tamanho < 128 || (octetos > 1 && tamanho < (1 << (8 * (octetos - 1)))))
                    throw new InvalidDataException("Comprimento BER não canônico.");
            }
            if (tamanho < 0 || tamanho > dados.Length - posicao) throw new InvalidDataException("Conteúdo BER truncado.");
            byte[] conteudo = dados.AsSpan(posicao, tamanho).ToArray();
            posicao += tamanho;
            return new Tlv(tag, conteudo);
        }

        public long LerInteiro(byte tag)
        {
            var tlv = Ler(tag);
            if (tlv.Conteudo.Length is < 1 or > sizeof(long))
                throw new InvalidDataException("INTEGER BER fora do intervalo suportado.");
            if (tlv.Conteudo.Length > 1
                && ((tlv.Conteudo[0] == 0x00 && (tlv.Conteudo[1] & 0x80) == 0)
                    || (tlv.Conteudo[0] == 0xFF && (tlv.Conteudo[1] & 0x80) != 0)))
                throw new InvalidDataException("INTEGER BER não canônico.");
            return Ber.DecodificarInteiroComSinal(tlv.Conteudo, 0, tlv.Conteudo.Length);
        }

        public ulong LerInteiroSemSinal(byte tag, int bits)
        {
            var tlv = Ler(tag);
            int limite = bits == 32 ? 5 : 9;
            if (tlv.Conteudo.Length is < 1 || tlv.Conteudo.Length > limite
                || (tlv.Conteudo.Length == limite && tlv.Conteudo[0] != 0))
                throw new InvalidDataException("INTEGER sem sinal BER fora do intervalo.");
            return Ber.DecodificarInteiroSemSinal(tlv.Conteudo, 0, tlv.Conteudo.Length);
        }

        public byte[] LerOctetos(byte tag) => Ler(tag).Conteudo;
        public void ExigirFim() { if (!NoFim) throw new InvalidDataException("Dados BER excedentes."); }
    }

    private sealed record Tlv(byte Tag, byte[] Conteudo);
}
