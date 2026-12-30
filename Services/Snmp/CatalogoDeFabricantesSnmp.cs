namespace Netgatewaysaver.Services.Snmp;

public sealed record FabricanteSnmp(string Nome, string RaizEnterprise, string Evidencia,
    IReadOnlyList<string> PerfisMibCandidatos);

public sealed record PerfilMibDocumentadoPorModelo(string Fabricante, string Modelo,
    IReadOnlyList<string> ModulosMib, string Evidencia, string Escopo);

public static class CatalogoDeFabricantesSnmp
{
    public static IReadOnlyList<PerfilMibDocumentadoPorModelo> PerfisDocumentadosPorModelo { get; } =
    [
        new("Datacom", "DM706C", ["MIB-II (RFC 1213)", "DATACOM-SMI", "DATACOM-REG", "DATACOM-AGENT-MIB", "DATACOM-STMUX-MIB", "DATACOM-MULTIINTERFACE-MIB", "DATCOM-MUX-TRAPS-MIB"],
            "Manual oficial DATACOM DM706C, documento 204.0026.07, seção 5.2, revisão publicada no portal do fabricante.",
            "Lista de módulos documentada para o agente do DM706C; validar revisão de hardware/firmware e os arquivos MIB distribuídos com o equipamento antes de habilitar coleta proprietária.")
    ];

    public static IReadOnlyList<FabricanteSnmp> Fabricantes { get; } =
    [
        new("Synology", "1.3.6.1.4.1.6574", "IANA Private Enterprise Number 6574; Synology SNMP MIB Guide", ["SNMPv2-MIB", "SYNOLOGY-SYSTEM-MIB", "SYNOLOGY-DISK-MIB", "SYNOLOGY-RAID-MIB", "SYNOLOGY-SHA-MIB"]),
        new("Cisco", "1.3.6.1.4.1.9", "IANA Private Enterprise Number 9", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Huawei", "1.3.6.1.4.1.2011", "IANA Private Enterprise Number 2011", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("ZTE", "1.3.6.1.4.1.3902", "IANA Private Enterprise Number 3902", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Datacom", "1.3.6.1.4.1.3709", "PEN 3709; a IANA registra Teracom Telematica Ltda.; manuais do fabricante identificam a subárvore de produtos Datacom. Módulos proprietários dependem do modelo/firmware.", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB", "DATACOM-SMI", "DATACOM-REG", "DATACOM-AGENT-MIB", "DATACOM-STMUX-MIB", "DATACOM-MULTIINTERFACE-MIB", "DATCOM-MUX-TRAPS-MIB", "DATACOM-MUX-MIB"]),
        new("Juniper", "1.3.6.1.4.1.2636", "IANA Private Enterprise Number 2636", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("MikroTik", "1.3.6.1.4.1.14988", "IANA Private Enterprise Number 14988", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Nokia", "1.3.6.1.4.1.94", "IANA Private Enterprise Number 94", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Nokia (legado Alcatel-Lucent)", "1.3.6.1.4.1.637", "IANA Private Enterprise Number 637", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Nokia (legado Alcatel-Lucent)", "1.3.6.1.4.1.3729", "IANA Private Enterprise Number 3729", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Nokia (legado Alcatel-Lucent)", "1.3.6.1.4.1.6527", "IANA Private Enterprise Number 6527", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Nokia (legado Alcatel-Lucent)", "1.3.6.1.4.1.7483", "IANA Private Enterprise Number 7483", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"]),
        new("Alcatel-Lucent Enterprise", "1.3.6.1.4.1.6486", "IANA Private Enterprise Number 6486", ["SNMPv2-MIB", "IF-MIB", "LLDP-MIB"])
    ];

    public static FabricanteSnmp? Identificar(string sysObjectId)
    {
        if (string.IsNullOrWhiteSpace(sysObjectId) || sysObjectId.Length > 256) return null;
        string normalizado = sysObjectId.Trim().TrimStart('.');
        return Fabricantes.FirstOrDefault(x => normalizado.Equals(x.RaizEnterprise, StringComparison.Ordinal)
            || normalizado.StartsWith(x.RaizEnterprise + ".", StringComparison.Ordinal));
    }
}

public static class OidsDeGerenciamentoPadrao
{
    public const string SysDescr = "1.3.6.1.2.1.1.1.0";
    public const string SysObjectId = "1.3.6.1.2.1.1.2.0";
    public const string SysName = "1.3.6.1.2.1.1.5.0";
    public const string IfTable = "1.3.6.1.2.1.2.2.1";
    public const string IfXTable = "1.3.6.1.2.1.31.1.1.1";
    public const string LldpRemTable = "1.0.8802.1.1.2.1.4.1.1";
}
