using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public static class NormalizadorDeNotificacoesSnmp
{
    public const int QuantidadeMaximaDeVariaveis = 256;
    public const int TamanhoMaximoDeCampo = 4096;

    public static ResultadoDeNotificacaoSnmp Validar(NotificacaoSnmp notificacao)
    {
        ArgumentNullException.ThrowIfNull(notificacao);
        if (notificacao.Id == Guid.Empty || notificacao.RecebidaEmUtc.Offset != TimeSpan.Zero)
            return Rejeitar("Identidade ou timestamp inválido.");
        if (!IPAddress.TryParse(notificacao.EnderecoDeOrigem, out _))
            return Rejeitar("Endereço de origem inválido.");
        if (!Enum.IsDefined(notificacao.Versao) || notificacao.Versao == VersaoNotificacaoSnmp.Desconhecida)
            return Rejeitar("Versão SNMP não suportada.");
        if (!OidValido(notificacao.OidDaNotificacao))
            return Rejeitar("OID da notificação inválido.");
        if (notificacao.NomeDoEquipamento?.Length > 255 || notificacao.Variaveis is null
            || notificacao.Variaveis.Count > QuantidadeMaximaDeVariaveis)
            return Rejeitar("Metadados ou quantidade de varbinds excedem os limites.");
        foreach (var variavel in notificacao.Variaveis)
        {
            if (variavel is null || !OidValido(variavel.Oid)
                || string.IsNullOrWhiteSpace(variavel.Tipo) || variavel.Tipo.Length > 64
                || variavel.Valor is null || variavel.Valor.Length > TamanhoMaximoDeCampo)
                return Rejeitar("Varbind inválido ou acima do limite.");
        }
        return new(true, null, notificacao.OidDaNotificacao, MapearEstado(notificacao.OidDaNotificacao));
    }

    public static EventoSyslog ConverterParaEvento(NotificacaoSnmp notificacao)
    {
        var validacao = Validar(notificacao);
        if (!validacao.Aceita) throw new ArgumentException(validacao.Motivo, nameof(notificacao));
        var dados = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["snmp.version"] = notificacao.Versao.ToString(),
            ["snmp.notification_oid"] = notificacao.OidDaNotificacao,
            ["snmp.confirmed"] = notificacao.Confirmada ? "true" : "false"
        };
        for (int i = 0; i < notificacao.Variaveis.Count; i++)
        {
            var v = notificacao.Variaveis[i];
            dados[$"snmp.varbind.{i}.oid"] = v.Oid;
            dados[$"snmp.varbind.{i}.type"] = v.Tipo;
            dados[$"snmp.varbind.{i}.value"] = v.Valor;
        }
        string host = notificacao.NomeDoEquipamento ?? notificacao.EnderecoDeOrigem;
        string mensagem = $"SNMP notification {notificacao.OidDaNotificacao} recebida de {host}";
        return new EventoSyslog(notificacao.Id, notificacao.RecebidaEmUtc, null,
            notificacao.EnderecoDeOrigem, notificacao.NomeDoEquipamento, "snmp-notification",
            null, notificacao.OidDaNotificacao, 4, SeveridadePara(validacao.EstadoSugerido),
            mensagem, dados, "SNMP-Notification", notificacao.DadosSimulados);
    }

    public static bool OidValido(string? oid)
    {
        if (string.IsNullOrWhiteSpace(oid) || oid.Length > 512) return false;
        string valor = oid[0] == '.' ? oid[1..] : oid;
        var partes = valor.Split('.');
        if (partes.Length < 2 || partes.Length > 64) return false;
        ulong[] numeros = new ulong[partes.Length];
        for (int i = 0; i < partes.Length; i++)
        {
            if (partes[i].Length == 0 || (partes[i].Length > 1 && partes[i][0] == '0')
                || !ulong.TryParse(partes[i], System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out numeros[i])) return false;
        }
        return numeros[0] <= 2 && (numeros[0] == 2 || numeros[1] <= 39);
    }

    private static ResultadoDeNotificacaoSnmp Rejeitar(string motivo) => new(false, motivo, null, EstadoDeSensor.Desconhecido);

    private static EstadoDeSensor MapearEstado(string oid) => oid switch
    {
        "1.3.6.1.6.3.1.1.5.1" or "1.3.6.1.6.3.1.1.5.4" => EstadoDeSensor.Saudavel,
        "1.3.6.1.6.3.1.1.5.2" => EstadoDeSensor.Aviso,
        "1.3.6.1.6.3.1.1.5.3" => EstadoDeSensor.Critico,
        "1.3.6.1.6.3.1.1.5.5" => EstadoDeSensor.Aviso,
        _ => EstadoDeSensor.Aviso
    };

    private static SeveridadeSyslog SeveridadePara(EstadoDeSensor estado) => estado switch
    {
        EstadoDeSensor.Critico => SeveridadeSyslog.Critico,
        EstadoDeSensor.Saudavel => SeveridadeSyslog.Informativo,
        EstadoDeSensor.Aviso => SeveridadeSyslog.Aviso,
        _ => SeveridadeSyslog.Notificacao
    };
}
