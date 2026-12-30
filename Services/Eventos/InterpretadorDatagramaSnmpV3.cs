using System.Net;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Services.Eventos;

public sealed class InterpretadorDatagramaSnmpV3 : IInterpretadorDatagramaSnmp
{
    private const int TamanhoMaximoDoDatagrama = 8192;
    private const int QuantidadeMaximaDeVarbinds = 256;
    private const int JanelaDeTimelinessSegundos = 150;
    private const string OidSysName = "1.3.6.1.2.1.1.5.0";
    private const string OidSysUpTime = "1.3.6.1.2.1.1.3.0";
    private const string OidTrap = "1.3.6.1.6.3.1.1.4.1.0";
    private readonly MotorDeSegurancaSnmpV3 motorLocal;
    private readonly IReadOnlyDictionary<IPAddress, PerfilPreparado> perfis;
    private readonly object travaDeConfirmacoes = new();
    private readonly Dictionary<string, ConfirmacaoPendente> confirmacoesPendentes = new(StringComparer.Ordinal);
    private readonly Queue<(string Chave, Guid Token)> ordemDeConfirmacoes = new();

    public InterpretadorDatagramaSnmpV3(MotorDeSegurancaSnmpV3 motorLocal,
        IEnumerable<PerfilDeRecepcaoSnmpV3> perfisConfigurados)
    {
        this.motorLocal = motorLocal ?? throw new ArgumentNullException(nameof(motorLocal));
        ArgumentNullException.ThrowIfNull(perfisConfigurados);
        var lista = perfisConfigurados.ToArray();
        if (lista.Length > 4096) throw new ArgumentOutOfRangeException(nameof(perfisConfigurados));
        var mapa = new Dictionary<IPAddress, PerfilPreparado>();
        foreach (var perfil in lista)
        {
            perfil.Validar(motorLocal);
            if (!mapa.TryAdd(NormalizarEndereco(perfil.Origem), new PerfilPreparado(perfil, perfil.CriarRegistroDeUsuarios())))
                throw new ArgumentException("Há mais de um perfil SNMPv3 para o mesmo endereço de origem.", nameof(perfisConfigurados));
        }
        perfis = mapa;
    }

    public ValueTask<NotificacaoSnmp?> InterpretarAsync(ReadOnlyMemory<byte> datagrama,
        IPEndPoint origem, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var (mensagem, perfil) = LerMensagem(datagrama, origem);
        var pdu = mensagem.Scope.Pdu;
        bool inform = pdu.TypeCode == SnmpType.InformRequestPdu;
        if (inform) RegistrarConfirmacaoPendente(datagrama.Span, mensagem, perfil);
        var variaveis = pdu.Variables.Select(ConverterVariavel).ToArray();
        string oid = variaveis[1].Valor;
        string? nome = variaveis.FirstOrDefault(x => x.Oid == OidSysName)?.Valor;
        string enderecoNormalizado = NormalizarEndereco(origem.Address).ToString();
        string engineIdHex = Convert.ToHexString(mensagem.Parameters.EngineId!.GetRaw());
        string contextEngineIdHex = Convert.ToHexString(mensagem.Scope.ContextEngineId?.GetRaw() ?? []);
        string contextName = mensagem.Scope.ContextName?.ToString(Encoding.ASCII) ?? string.Empty;
        string usuarioSnmp = mensagem.Parameters.UserName!.ToString(Encoding.ASCII);
        int requestId = pdu.RequestId.ToInt32();
        int engineBoots = mensagem.Parameters.EngineBoots!.ToInt32();
        int bootsParaIdentidade = inform ? 0 : engineBoots;
        Guid identidade = IdentidadeDeNotificacaoSnmp.Criar(enderecoNormalizado, engineIdHex,
            contextEngineIdHex, contextName, usuarioSnmp, pdu.TypeCode.ToString(),
            requestId, bootsParaIdentidade, oid, variaveis);
        return ValueTask.FromResult<NotificacaoSnmp?>(new NotificacaoSnmp(identidade,
            DateTimeOffset.UtcNow, enderecoNormalizado, VersaoNotificacaoSnmp.V3, oid, nome,
            variaveis, inform, false, requestId, engineIdHex, contextEngineIdHex, engineBoots, contextName));
    }

    public void DescartarConfirmacao(ReadOnlyMemory<byte> datagrama)
    {
        string chave = Convert.ToHexString(SHA256.HashData(datagrama.Span));
        lock (travaDeConfirmacoes) confirmacoesPendentes.Remove(chave);
    }

    public byte[]? CriarConfirmacao(ReadOnlyMemory<byte> datagrama)
    {
        var chave = Convert.ToHexString(SHA256.HashData(datagrama.Span));
        ConfirmacaoPendente pendente;
        lock (travaDeConfirmacoes)
        {
            if (!confirmacoesPendentes.Remove(chave, out pendente!)) return null;
        }
        var mensagem = pendente.Mensagem;
        var perfil = pendente.Perfil;
        if (mensagem.Scope.Pdu.TypeCode != SnmpType.InformRequestPdu || !perfil.Configuracao.AceitarInform) return null;

        int requestId = mensagem.Scope.Pdu.RequestId.ToInt32();
        var respostaPdu = new ResponsePdu(requestId, ErrorCode.NoError, 0, mensagem.Scope.Pdu.Variables);
        var escopo = new Scope(
            mensagem.Scope.ContextEngineId ?? new OctetString(motorLocal.EngineId),
            mensagem.Scope.ContextName ?? OctetString.Empty,
            respostaPdu);
        var nivel = mensagem.Header.SecurityLevel & ~Levels.Reportable;
        var cabecalho = new Header(new Integer32(mensagem.Header.MessageId),
            new Integer32(Messenger.MaxMessageSize), nivel);
        var parametros = new SecurityParameters(
            new OctetString(motorLocal.EngineId),
            new Integer32(motorLocal.EngineBoots),
            new Integer32(motorLocal.EngineTime),
            mensagem.Parameters.UserName,
            mensagem.Privacy.AuthenticationProvider.CleanDigest,
            mensagem.Privacy.Salt);
        var resposta = new ResponseMessage(VersionCode.V3, cabecalho, parametros, escopo,
            mensagem.Privacy, true, null);
        return resposta.ToBytes();
    }

    private (ISnmpMessage Mensagem, PerfilPreparado Perfil) LerMensagem(ReadOnlyMemory<byte> datagrama, IPEndPoint origem)
    {
        ArgumentNullException.ThrowIfNull(origem);
        var endereco = NormalizarEndereco(origem.Address);
        if (!perfis.TryGetValue(endereco, out var perfil))
            throw new UnauthorizedAccessException("Origem SNMPv3 não cadastrada.");
        var mensagem = LerMensagem(datagrama, perfil);
        return (mensagem, perfil);
    }

    private void RegistrarConfirmacaoPendente(ReadOnlySpan<byte> datagrama, ISnmpMessage mensagem, PerfilPreparado perfil)
    {
        string chave = Convert.ToHexString(SHA256.HashData(datagrama));
        Guid token = Guid.NewGuid();
        lock (travaDeConfirmacoes)
        {
            confirmacoesPendentes[chave] = new ConfirmacaoPendente(mensagem, perfil, token);
            ordemDeConfirmacoes.Enqueue((chave, token));
            while (confirmacoesPendentes.Count > 4096 && ordemDeConfirmacoes.TryDequeue(out var antigo))
            {
                if (confirmacoesPendentes.TryGetValue(antigo.Chave, out var atual) && atual.Token == antigo.Token)
                    confirmacoesPendentes.Remove(antigo.Chave);
            }
        }
    }

    private ISnmpMessage LerMensagem(ReadOnlyMemory<byte> datagrama, PerfilPreparado perfil)
    {
        if (datagrama.IsEmpty || datagrama.Length > TamanhoMaximoDoDatagrama)
            throw new InvalidDataException("Datagrama SNMPv3 vazio ou acima do limite.");
        try
        {
            var mensagens = MessageFactory.ParseMessages(datagrama.ToArray(), perfil.Registro);
            if (mensagens.Count != 1) throw new InvalidDataException("Datagrama SNMPv3 deve conter exatamente uma mensagem.");
            ValidarMensagem(mensagens[0], perfil);
            return mensagens[0];
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not InvalidDataException and not UnauthorizedAccessException)
        {
            throw new InvalidDataException("Falha ao decodificar ou validar a mensagem SNMPv3.", ex);
        }
    }

    private void ValidarMensagem(ISnmpMessage mensagem, PerfilPreparado perfil)
    {
        if (mensagem.Version != VersionCode.V3 || mensagem.Parameters.IsInvalid)
            throw new UnauthorizedAccessException("Mensagem SNMPv3 inválida ou com digest de autenticação incorreto.");
        Levels obrigatorios = Levels.Authentication | Levels.Privacy;
        if ((mensagem.Header.SecurityLevel & obrigatorios) != obrigatorios)
            throw new UnauthorizedAccessException("O receptor aceita somente SNMPv3 authPriv.");
        if (mensagem.Parameters.EngineId is null || mensagem.Parameters.UserName is null
            || !string.Equals(mensagem.Parameters.UserName.ToString(Encoding.ASCII), perfil.Configuracao.Usuario, StringComparison.Ordinal))
            throw new UnauthorizedAccessException("Usuário ou Engine ID SNMPv3 ausente.");
        string engineIdRecebido = Convert.ToHexString(mensagem.Parameters.EngineId.GetRaw());
        if (!string.Equals(engineIdRecebido, perfil.Configuracao.EngineIdEsperadoHex, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Engine ID SNMPv3 não corresponde ao perfil autorizado.");
        int boots = mensagem.Parameters.EngineBoots?.ToInt32() ?? -1;
        int tempo = mensagem.Parameters.EngineTime?.ToInt32() ?? -1;
        if (boots < 0 || tempo < 0 || boots == int.MaxValue)
            throw new InvalidDataException("Engine boots/time SNMPv3 inválidos.");

        if (mensagem.Scope?.Pdu is null) throw new InvalidDataException("Scoped PDU SNMPv3 ausente.");
        var tipoPdu = mensagem.Scope.Pdu.TypeCode;
        byte[] contextoRecebido = mensagem.Scope.ContextName?.GetRaw() ?? [];
        byte[] contextoEsperado = Encoding.ASCII.GetBytes(perfil.Configuracao.ContextoPermitido);
        if (!contextoRecebido.AsSpan().SequenceEqual(contextoEsperado))
            throw new UnauthorizedAccessException("Contexto SNMPv3 não autorizado para a origem.");
        if (perfil.Configuracao.ContextEngineIdEsperadoHex is { } contextEngineHex)
        {
            byte[] esperado = Convert.FromHexString(contextEngineHex);
            byte[] recebido = mensagem.Scope.ContextEngineId?.GetRaw() ?? [];
            if (!recebido.AsSpan().SequenceEqual(esperado))
                throw new UnauthorizedAccessException("Context Engine ID SNMPv3 não autorizado para a origem.");
        }
        if (tipoPdu == SnmpType.TrapV2Pdu)
        {
            if (!perfil.Configuracao.AceitarTrap) throw new UnauthorizedAccessException("Trap não habilitado neste perfil.");
            if ((mensagem.Header.SecurityLevel & Levels.Reportable) != 0)
                throw new InvalidDataException("SNMPv3 Trap não deve marcar o bit reportable.");
            ValidarTimelinessTrap(perfil.Configuracao, boots, tempo);
        }
        else if (tipoPdu == SnmpType.InformRequestPdu)
        {
            if (!perfil.Configuracao.AceitarInform) throw new UnauthorizedAccessException("Inform não habilitado neste perfil.");
            if ((mensagem.Header.SecurityLevel & Levels.Reportable) == 0)
                throw new InvalidDataException("SNMPv3 Inform deve marcar o bit reportable.");
            if (boots != motorLocal.EngineBoots || Math.Abs((long)tempo - motorLocal.EngineTime) > JanelaDeTimelinessSegundos)
                throw new UnauthorizedAccessException("Inform SNMPv3 fora da janela de timeliness do Engine ID local.");
        }
        else throw new InvalidDataException("PDU não é Trap ou Inform SNMPv3.");

        var variaveis = mensagem.Scope.Pdu.Variables;
        if (variaveis.Count is < 2 or > QuantidadeMaximaDeVarbinds
            || variaveis[0].Id.ToString() != OidSysUpTime || variaveis[0].Data.TypeCode != SnmpType.TimeTicks
            || variaveis[1].Id.ToString() != OidTrap || variaveis[1].Data.TypeCode != SnmpType.ObjectIdentifier)
            throw new InvalidDataException("Notificação SNMPv3 não respeita os varbinds obrigatórios sysUpTime.0 e snmpTrapOID.0.");
        string oid = variaveis[1].Data.ToString();
        if (!NormalizadorDeNotificacoesSnmp.OidValido(oid)) throw new InvalidDataException("OID da notificação SNMPv3 inválido.");
    }

    private static void ValidarTimelinessTrap(PerfilDeRecepcaoSnmpV3 perfil, int boots, int tempo)
    {
        if (perfil.EngineBootsSincronizado is not { } bootsBase || perfil.EngineTimeSincronizado is not { } tempoBase
            || perfil.MarcaMonotonicaSincronizacao is not { } marca)
            throw new UnauthorizedAccessException("Perfil Trap SNMPv3 sem sincronização de engine time.");
        if (boots != bootsBase) throw new UnauthorizedAccessException("Engine boots mudou; refaça a descoberta autenticada SNMPv3.");
        double segundosDecorridos = Stopwatch.GetElapsedTime(marca).TotalSeconds;
        if (segundosDecorridos < 0 || segundosDecorridos > int.MaxValue)
            throw new UnauthorizedAccessException("Relógio local ou sincronização de Engine Time inválida.");
        long esperado = (long)tempoBase + (long)segundosDecorridos;
        if (esperado > int.MaxValue || Math.Abs(esperado - tempo) > JanelaDeTimelinessSegundos)
            throw new UnauthorizedAccessException("Trap SNMPv3 fora da janela de timeliness de 150 segundos.");
    }

    private static VariavelDeNotificacaoSnmp ConverterVariavel(Variable variavel)
    {
        string tipo = variavel.Data.TypeCode switch
        {
            SnmpType.Integer32 => nameof(TipoSnmp.Integer),
            SnmpType.Gauge32 or SnmpType.Unsigned32 => nameof(TipoSnmp.Gauge),
            SnmpType.TimeTicks => nameof(TipoSnmp.TimeTicks),
            SnmpType.Counter32 => nameof(TipoSnmp.Counter32),
            SnmpType.Counter64 => nameof(TipoSnmp.Counter64),
            SnmpType.OctetString => nameof(TipoSnmp.OctetString),
            SnmpType.ObjectIdentifier => nameof(TipoSnmp.ObjectId),
            SnmpType.IPAddress => nameof(TipoSnmp.IpAddress),
            SnmpType.Opaque => nameof(TipoSnmp.Opaque),
            SnmpType.NoSuchObject => nameof(TipoSnmp.NoSuchObject),
            SnmpType.NoSuchInstance => nameof(TipoSnmp.NoSuchInstance),
            SnmpType.EndOfMibView => nameof(TipoSnmp.EndOfMibView),
            _ => nameof(TipoSnmp.Other)
        };
        string valor = variavel.Data.TypeCode switch
        {
            SnmpType.OctetString => ConverterOctetos((OctetString)variavel.Data),
            SnmpType.Opaque => "0x" + Convert.ToHexString(variavel.Data.ToBytes()),
            _ => variavel.Data.ToString()
        };
        return new(variavel.Id.ToString(), tipo, valor);
    }

    private static string ConverterOctetos(OctetString octetos)
    {
        byte[] bytes = octetos.GetRaw();
        bool imprimivel = bytes.All(x => x is >= 32 and <= 126 or 9 or 10 or 13);
        return imprimivel ? Encoding.ASCII.GetString(bytes).Trim('\0') : "0x" + Convert.ToHexString(bytes);
    }

    private static IPAddress NormalizarEndereco(IPAddress endereco) => endereco.IsIPv4MappedToIPv6 ? endereco.MapToIPv4() : endereco;
    private sealed record PerfilPreparado(PerfilDeRecepcaoSnmpV3 Configuracao, Lextm.SharpSnmpLib.Security.UserRegistry Registro);
    private sealed record ConfirmacaoPendente(ISnmpMessage Mensagem, PerfilPreparado Perfil, Guid Token);
}
