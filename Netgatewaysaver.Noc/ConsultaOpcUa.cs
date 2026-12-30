using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal static class ConsultaOpcUa
{
    internal static bool Tipo(string tipo)=>tipo is "opcua.valor" or "opcua.estado" or "opcua.uptime" or
        "opcua.sessoes" or "opcua.inscricoes" or "opcua.sessoes.rejeitadas" or "opcua.sessoes.seguranca" or
        "opcua.sessoes.timeout" or "opcua.sessoes.abortadas" or "opcua.pedidos.rejeitados" or
        "opcua.pedidos.seguranca" or "opcua.certificado.dias" or "opcua.certificado.bits" or "opcua.certificado.autoassinado";

    internal static bool NomeCredencial(string nome)=>nome.Equals("NGS_CRED_OPCUA",StringComparison.OrdinalIgnoreCase) ||
        nome.StartsWith("NGS_CRED_OPCUA_",StringComparison.OrdinalIgnoreCase);

    private static bool NoValido(string campo)=>campo.Length<=256 &&
        Regex.IsMatch(campo,@"\A(?:ns=[0-9]{1,5};)?(?:i=[0-9]{1,10}|s=[^\p{C}]{1,220}|g=[0-9a-fA-F-]{36})\z",RegexOptions.CultureInvariant);

    internal static bool Validar(Medicao m)=>Tipo(m.Tipo) && NomeCredencial(m.Segredo) &&
        Uri.CheckHostName(m.Alvo)!=UriHostNameType.Unknown && m.Porta!=null &&
        (m.Tipo=="opcua.valor"?NoValido(m.Campo):m.Campo.Length==0);
}
