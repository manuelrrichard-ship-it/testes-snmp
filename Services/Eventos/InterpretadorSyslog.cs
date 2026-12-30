using System.Globalization;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public static class InterpretadorSyslog
{
    public const int TamanhoMaximoMensagem = 8192;
    private static readonly UTF8Encoding Utf8Estrito = new(false, true);

    public static EventoSyslog Interpretar(ReadOnlySpan<byte> dados, string origem,
        DateTimeOffset recebidoEmUtc, bool simulado = false)
    {
        if (dados.IsEmpty || dados.Length > TamanhoMaximoMensagem)
            throw new ArgumentOutOfRangeException(nameof(dados), "Datagrama vazio ou acima do limite permitido.");
        if (recebidoEmUtc.Offset != TimeSpan.Zero)
            throw new ArgumentException("O horário de recebimento deve estar em UTC.", nameof(recebidoEmUtc));
        if (string.IsNullOrWhiteSpace(origem) || origem.Length > 255)
            throw new ArgumentException("Origem inválida.", nameof(origem));

        string texto;
        try { texto = Utf8Estrito.GetString(dados).TrimEnd('\0', '\r', '\n'); }
        catch (DecoderFallbackException ex) { throw new FormatException("Mensagem Syslog não contém UTF-8 válido.", ex); }
        if (texto.Length == 0 || texto.Any(c => char.IsControl(c) && c is not '\t'))
            throw new FormatException("Mensagem Syslog vazia ou contém caracteres de controle inválidos.");

        int fimPri = texto.IndexOf('>');
        if (!texto.StartsWith('<') || fimPri is < 2 or > 4
            || !int.TryParse(texto.AsSpan(1, fimPri - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int pri)
            || pri is < 0 or > 191)
            throw new FormatException("Campo PRI Syslog inválido.");

        int facilidade = pri / 8;
        var severidade = (SeveridadeSyslog)(pri % 8);
        string restante = texto[(fimPri + 1)..];
        return restante.StartsWith("1 ", StringComparison.Ordinal)
            ? InterpretarRfc5424(restante, origem, recebidoEmUtc, facilidade, severidade, simulado)
            : InterpretarRfc3164(restante, origem, recebidoEmUtc, facilidade, severidade, simulado);
    }

    private static EventoSyslog InterpretarRfc5424(string texto, string origem, DateTimeOffset recebido,
        int facilidade, SeveridadeSyslog severidade, bool simulado)
    {
        int posicao = 2;
        string timestamp = LerCampo(texto, ref posicao);
        string hostname = LerCampo(texto, ref posicao);
        string aplicacao = LerCampo(texto, ref posicao);
        string procId = LerCampo(texto, ref posicao);
        string msgId = LerCampo(texto, ref posicao);
        DateTimeOffset? gerado = null;
        if (timestamp != "-")
        {
            bool possuiFuso = timestamp.EndsWith('Z') ||
                timestamp.Length >= 6 && (timestamp[^6] is '+' or '-') && timestamp[^3] == ':';
            if (!possuiFuso || !DateTimeOffset.TryParse(timestamp, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var data))
                throw new FormatException("Timestamp RFC 5424 inválido ou sem fuso horário explícito.");
            gerado = data.ToUniversalTime();
        }

        while (posicao < texto.Length && texto[posicao] == ' ') posicao++;
        var estruturados = new Dictionary<string, string>(StringComparer.Ordinal);
        if (posicao < texto.Length && texto[posicao] == '[')
        {
            int inicio = posicao;
            while (posicao < texto.Length && texto[posicao] == '[')
            {
                int fim = EncontrarFimDoBloco(texto, posicao);
                if (fim < 0) throw new FormatException("Structured data RFC 5424 malformado.");
                string bloco = texto[(posicao + 1)..fim];
                AdicionarDadosEstruturados(bloco, estruturados);
                posicao = fim + 1;
            }
            if (posicao == inicio) throw new FormatException("Structured data inválido.");
        }
        else if (posicao < texto.Length && texto[posicao] == '-') posicao++;

        if (posicao < texto.Length && texto[posicao] == ' ') posicao++;
        string mensagem = posicao < texto.Length ? texto[posicao..] : string.Empty;
        return Criar(recebido, gerado, origem, Nulo(hostname), Nulo(aplicacao), Nulo(procId), Nulo(msgId),
            facilidade, severidade, mensagem, estruturados, "RFC5424", simulado);
    }

    private static EventoSyslog InterpretarRfc3164(string texto, string origem, DateTimeOffset recebido,
        int facilidade, SeveridadeSyslog severidade, bool simulado)
    {
        string[] campos = texto.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries);
        if (campos.Length < 4 || !DateTime.TryParseExact(
            string.Join(' ', campos.Take(3)), ["MMM d HH:mm:ss", "MMM dd HH:mm:ss"],
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            throw new FormatException("Cabeçalho RFC 3164 inválido.");

        DateTimeOffset? gerado = null;
        string hostname = campos[3];
        string mensagem = campos.Length == 5 ? campos[4] : string.Empty;
        return Criar(recebido, gerado, origem, hostname, null, null, null, facilidade, severidade,
            mensagem, new Dictionary<string, string>(), "RFC3164", simulado);
    }

    private static EventoSyslog Criar(DateTimeOffset recebido, DateTimeOffset? gerado, string origem,
        string? hostname, string? aplicacao, string? procId, string? msgId, int facilidade,
        SeveridadeSyslog severidade, string mensagem, IReadOnlyDictionary<string, string> sd,
        string formato, bool simulado) => new(Guid.NewGuid(), recebido, gerado, origem, hostname,
            aplicacao, procId, msgId, facilidade, severidade, mensagem, sd, formato, simulado);

    private static string LerCampo(string texto, ref int posicao)
    {
        int fim = texto.IndexOf(' ', posicao);
        if (fim < 0) throw new FormatException("Cabeçalho RFC 5424 incompleto.");
        string campo = texto[posicao..fim];
        posicao = fim + 1;
        return campo;
    }

    private static int EncontrarFimDoBloco(string texto, int inicio)
    {
        bool escapado = false;
        for (int i = inicio + 1; i < texto.Length; i++)
        {
            if (escapado) { escapado = false; continue; }
            if (texto[i] == '\\') { escapado = true; continue; }
            if (texto[i] == ']') return i;
        }
        return -1;
    }

    private static void AdicionarDadosEstruturados(string bloco, IDictionary<string, string> destino)
    {
        int separador = bloco.IndexOf(' ');
        string id = separador < 0 ? bloco : bloco[..separador];
        if (id.Length == 0 || id.Length > 32) throw new FormatException("Identificador de structured data inválido.");
        if (separador < 0) return;
        string parametros = bloco[(separador + 1)..];
        int pos = 0;
        while (pos < parametros.Length)
        {
            while (pos < parametros.Length && parametros[pos] == ' ') pos++;
            int igual = parametros.IndexOf('=', pos);
            if (igual <= pos) throw new FormatException("Parâmetro de structured data inválido.");
            string nome = parametros[pos..igual];
            pos = igual + 1;
            if (pos >= parametros.Length || parametros[pos++] != '"') throw new FormatException("Valor de structured data inválido.");
            var valor = new StringBuilder();
            bool fechado = false;
            while (pos < parametros.Length)
            {
                char c = parametros[pos++];
                if (c == '"') { fechado = true; break; }
                if (c == '\\' && pos < parametros.Length && parametros[pos] is '"' or '\\' or ']') c = parametros[pos++];
                valor.Append(c);
            }
            if (!fechado) throw new FormatException("Valor de structured data não terminado.");
            string chave = id + "." + nome;
            if (!destino.TryAdd(chave, valor.ToString())) throw new FormatException("Parâmetro structured data duplicado.");
        }
    }

    private static string? Nulo(string valor) => valor == "-" ? null : valor;
}
