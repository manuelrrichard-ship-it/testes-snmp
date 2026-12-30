using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Sensores;

public static class CatalogoDeSensores
{
    private static readonly IReadOnlyList<DefinicaoDeSensor> Sensores = CriarCatalogo();

    public static IReadOnlyList<DefinicaoDeSensor> Consultar() => Sensores;

    public static DefinicaoDeSensor? Obter(string identificador) =>
        Sensores.FirstOrDefault(x => string.Equals(x.Identificador, identificador, StringComparison.OrdinalIgnoreCase));

    private static IReadOnlyList<DefinicaoDeSensor> CriarCatalogo()
    {
        var sensores = new List<DefinicaoDeSensor>();
        void Adicionar(string id, string nome, CategoriaDeSensor categoria, string descricao,
            UnidadeDeMedida unidade, int intervalo, string[] protocolos, string template = "Geral") =>
            sensores.Add(new(id, nome, categoria, descricao, unidade, TimeSpan.FromSeconds(intervalo), true, protocolos, [], template));

        Adicionar("icmp.ping", "Ping", CategoriaDeSensor.Disponibilidade, "Disponibilidade, latência e perda de pacotes.", UnidadeDeMedida.Milissegundos, 30, ["ICMP"]);
        Adicionar("icmp.jitter", "Ping e jitter", CategoriaDeSensor.Qualidade, "Variação da latência entre sondagens.", UnidadeDeMedida.SemUnidade, 60, ["ICMP"]);
        Adicionar("path.traceroute", "Traceroute", CategoriaDeSensor.Disponibilidade, "Saltos e alterações no caminho IP.", UnidadeDeMedida.SemUnidade, 300, ["ICMP", "UDP", "TCP"]);
        Adicionar("tcp.port", "Porta TCP", CategoriaDeSensor.Servicos, "Conectividade TCP em porta configurada.", UnidadeDeMedida.Milissegundos, 60, ["TCP"]);
        Adicionar("udp.port", "Porta UDP", CategoriaDeSensor.Servicos, "Verificação UDP por protocolo ou resposta esperada.", UnidadeDeMedida.SemUnidade, 60, ["UDP"]);
        Adicionar("dns.query", "Consulta DNS", CategoriaDeSensor.Servicos, "Resolução DNS, tipo de registro e tempo de resposta.", UnidadeDeMedida.Milissegundos, 60, ["DNS"]);
        Adicionar("http.response", "HTTP/HTTPS", CategoriaDeSensor.Servicos, "Código HTTP, latência, certificado e disponibilidade.", UnidadeDeMedida.Milissegundos, 60, ["HTTP", "HTTPS"]);
        Adicionar("snmp.system", "Sistema SNMP", CategoriaDeSensor.Sistema, "SysName, SysDescr, uptime e identificação.", UnidadeDeMedida.SemUnidade, 300, ["SNMPv1", "SNMPv2c", "SNMPv3"]);
        Adicionar("snmp.cpu", "CPU", CategoriaDeSensor.Hardware, "Utilização de processador.", UnidadeDeMedida.Percentual, 60, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("snmp.memory", "Memória", CategoriaDeSensor.Hardware, "Memória usada, livre e percentual.", UnidadeDeMedida.Percentual, 60, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("snmp.temperature", "Temperatura", CategoriaDeSensor.Ambiente, "Temperatura de componentes e ambiente.", UnidadeDeMedida.GrausCelsius, 120, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("snmp.interface.rx","Entrada de interface",CategoriaDeSensor.Interfaces,"Taxa de recepção em bits por segundo.",UnidadeDeMedida.BitsPorSegundo,60,["SNMP"]);
        Adicionar("snmp.interface.tx","Saída de interface",CategoriaDeSensor.Interfaces,"Taxa de transmissão em bits por segundo.",UnidadeDeMedida.BitsPorSegundo,60,["SNMP"]);
        Adicionar("snmp.interface.traffic", "Tráfego de interface", CategoriaDeSensor.Interfaces, "Taxas RX/TX calculadas com contadores de 64 bits.", UnidadeDeMedida.BitsPorSegundo, 60, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("snmp.interface.errors", "Erros e descartes", CategoriaDeSensor.Interfaces, "Erros e descartes de entrada e saída.", UnidadeDeMedida.PacotesPorSegundo, 60, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("snmp.interface.status", "Estado da interface", CategoriaDeSensor.Interfaces, "Estado administrativo e operacional.", UnidadeDeMedida.SemUnidade, 30, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("snmp.disk", "Disco e armazenamento", CategoriaDeSensor.Sistema, "Espaço usado, livre e capacidade.", UnidadeDeMedida.Percentual, 300, ["SNMP", "WMI", "SSH", "REST"]);
        Adicionar("bgp.peer", "Sessão BGP", CategoriaDeSensor.Roteamento, "Estado, uptime e transições de sessão BGP.", UnidadeDeMedida.SemUnidade, 30, ["SNMP", "NETCONF", "RESTCONF", "gNMI", "API"]);
        Adicionar("ospf.neighbor", "Vizinho OSPF", CategoriaDeSensor.Roteamento, "Estado das adjacências OSPF.", UnidadeDeMedida.SemUnidade, 30, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("netflow.traffic", "NetFlow", CategoriaDeSensor.Fluxos, "Volume e classificação de fluxos NetFlow v5/v9.", UnidadeDeMedida.BitsPorSegundo, 60, ["NetFlow v5", "NetFlow v9"]);
        Adicionar("ipfix.traffic", "IPFIX", CategoriaDeSensor.Fluxos, "Ingestão e análise de registros IPFIX.", UnidadeDeMedida.BitsPorSegundo, 60, ["IPFIX"]);
        Adicionar("sflow.traffic", "sFlow", CategoriaDeSensor.Fluxos, "Amostragem de tráfego e estatísticas sFlow.", UnidadeDeMedida.BitsPorSegundo, 60, ["sFlow"]);
        Adicionar("jflow.traffic", "jFlow", CategoriaDeSensor.Fluxos, "Análise de exportações jFlow.", UnidadeDeMedida.BitsPorSegundo, 60, ["jFlow"]);
        Adicionar("qos.roundtrip", "QoS Round Trip", CategoriaDeSensor.Qualidade, "Latência, jitter e perda entre sondas.", UnidadeDeMedida.SemUnidade, 60, ["UDP"]);
        Adicionar("optical.rx", "Potência óptica RX", CategoriaDeSensor.Optica, "Potência recebida em dBm com perfil de limites.", UnidadeDeMedida.DecibeisMiliwatt, 60, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("optical.tx", "Potência óptica TX", CategoriaDeSensor.Optica, "Potência transmitida em dBm.", UnidadeDeMedida.DecibeisMiliwatt, 60, ["SNMP", "NETCONF", "RESTCONF", "gNMI"]);
        Adicionar("optical.osnr", "OSNR", CategoriaDeSensor.Optica, "Relação sinal-ruído óptica por canal.", UnidadeDeMedida.Decibeis, 60, ["API", "NETCONF", "gNMI"]);
        Adicionar("optical.ber", "BER", CategoriaDeSensor.Optica, "Taxas de erro pré-FEC e pós-FEC.", UnidadeDeMedida.SemUnidade, 60, ["API", "NETCONF", "gNMI"]);
        Adicionar("gpon.onu.rx", "Potência ONU RX", CategoriaDeSensor.GPON, "Potência recebida pela ONU/ONT.", UnidadeDeMedida.DecibeisMiliwatt, 120, ["SNMP", "API", "NETCONF"]);
        Adicionar("gpon.olt.pon", "Estado PON", CategoriaDeSensor.GPON, "Estado e ocupação de portas PON.", UnidadeDeMedida.SemUnidade, 60, ["SNMP", "API", "NETCONF"]);
        Adicionar("windows.service", "Serviço Windows", CategoriaDeSensor.Sistema, "Estado de serviço do Windows.", UnidadeDeMedida.SemUnidade, 60, ["WMI", "WinRM"]);
        Adicionar("linux.process", "Processo Linux", CategoriaDeSensor.Sistema, "Estado e consumo de processos Linux.", UnidadeDeMedida.SemUnidade, 60, ["SSH", "Agent"]);
        Adicionar("database.connection", "Conectividade de banco", CategoriaDeSensor.BancoDeDados, "Conexão e tempo de resposta do banco.", UnidadeDeMedida.SemUnidade, 60, ["TCP", "SQL"]);
        Adicionar("certificate.expiry", "Validade de certificado", CategoriaDeSensor.Servicos, "Dias até expiração de certificado TLS.", UnidadeDeMedida.SemUnidade, 3600, ["TLS", "HTTPS"]);
        Adicionar("snmp.uptime", "Tempo ligado do agente", CategoriaDeSensor.Sistema, "Tempo ligado do agente via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("optical.q", "Fator Q", CategoriaDeSensor.Optica, "Fator Q via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("optical.fec", "Erros corrigidos por FEC", CategoriaDeSensor.Optica, "Erros corrigidos por FEC via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("optical.postber", "BER após FEC", CategoriaDeSensor.Optica, "BER após FEC via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("optical.bias", "Corrente do laser", CategoriaDeSensor.Optica, "Corrente do laser via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("optical.temperature", "Temperatura do transceptor", CategoriaDeSensor.Optica, "Temperatura do transceptor via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("optical.voltage", "Tensão do transceptor", CategoriaDeSensor.Optica, "Tensão do transceptor via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("gpon.olt.rx", "Potência recebida na OLT", CategoriaDeSensor.GPON, "Potência recebida na OLT via OID de instância.", UnidadeDeMedida.DecibeisMiliwatt, 60, ["SNMP"]);
        Adicionar("gpon.onu.tx", "Potência transmitida pela ONU", CategoriaDeSensor.GPON, "Potência transmitida pela ONU via OID de instância.", UnidadeDeMedida.DecibeisMiliwatt, 60, ["SNMP"]);
        Adicionar("gpon.pon.online", "ONUs conectadas", CategoriaDeSensor.GPON, "ONUs conectadas via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("gpon.pon.offline", "ONUs desconectadas", CategoriaDeSensor.GPON, "ONUs desconectadas via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("power.battery", "Carga da bateria", CategoriaDeSensor.Energia, "Carga da bateria via OID de instância.", UnidadeDeMedida.Percentual, 60, ["SNMP"]);
        Adicionar("power.runtime", "Autonomia estimada", CategoriaDeSensor.Energia, "Autonomia estimada via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("power.voltage", "Tensão de alimentação", CategoriaDeSensor.Energia, "Tensão de alimentação via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("power.current", "Corrente de alimentação", CategoriaDeSensor.Energia, "Corrente de alimentação via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("ambient.humidity", "Umidade relativa", CategoriaDeSensor.Hardware, "Umidade relativa via OID de instância.", UnidadeDeMedida.Percentual, 60, ["SNMP"]);
        Adicionar("ambient.door", "Estado da porta do rack", CategoriaDeSensor.Hardware, "Estado da porta do rack via OID de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        Adicionar("power.supply", "Fonte de alimentação", CategoriaDeSensor.Energia, "Estado e telemetria de fontes redundantes.", UnidadeDeMedida.SemUnidade, 120, ["SNMP", "API"]);
        Adicionar("fan.status", "Ventiladores", CategoriaDeSensor.Hardware, "Estado e velocidade de ventiladores.", UnidadeDeMedida.SemUnidade, 120, ["SNMP", "API"]);
        Adicionar("https.response", "HTTPS", CategoriaDeSensor.Servicos, "Tempo de resposta com TLS.", UnidadeDeMedida.Milissegundos, 60, ["HTTPS"]);
        Adicionar("snmp.numeric", "OID numérico", CategoriaDeSensor.Sistema, "Leitura de instância.", UnidadeDeMedida.SemUnidade, 60, ["SNMP"]);
        return sensores.AsReadOnly();
    }
}
