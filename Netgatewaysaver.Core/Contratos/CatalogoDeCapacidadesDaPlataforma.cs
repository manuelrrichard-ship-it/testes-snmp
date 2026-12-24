namespace Netgatewaysaver.Core.Contratos;

public static class CatalogoDeCapacidadesDaPlataforma
{
    public static IReadOnlyList<DisponibilidadeDaFuncionalidade> Consultar(
        IReadOnlySet<string>? provedoresConfigurados = null)
    {
        provedoresConfigurados ??= new HashSet<string>(StringComparer.Ordinal);
        bool windows = OperatingSystem.IsWindows();
        bool linux = OperatingSystem.IsLinux();
        bool macos = OperatingSystem.IsMacOS();
        bool suportado = windows || linux || macos;

        EstadoDeDisponibilidadeDaFuncionalidade Estado(string identificador, bool exigeDependencia = false) =>
            !suportado ? EstadoDeDisponibilidadeDaFuncionalidade.NaoImplementadaNestaPlataforma
            : !provedoresConfigurados.Contains(identificador) ? EstadoDeDisponibilidadeDaFuncionalidade.ProvedorNaoConfigurado
            : exigeDependencia ? EstadoDeDisponibilidadeDaFuncionalidade.RequerVerificacaoEmTempoDeExecucao
            : EstadoDeDisponibilidadeDaFuncionalidade.Disponivel;

        string detalhesWifi = windows
            ? "Windows Native Wi-Fi API por ManagedNativeWifi."
            : linux
                ? "NetworkManager por nmcli; exige NetworkManager ativo e adaptador Wi-Fi gerenciado por ele."
                : macos
                    ? "Subsistema AirPort do macOS consultado por system_profiler; disponibilidade de redes próximas depende das permissões e da versão do macOS."
                    : "Sem provedor para este sistema operacional.";
        string detalhesPortas = windows
            ? "IP Helper API, com tabelas TCP/UDP e PID."
            : linux
                ? "Tabelas de sockets /proc/net e associação de inode a PID por /proc; processos de outros usuários podem exigir privilégios."
                : macos
                    ? "Sockets TCP/UDP e processos consultados por lsof; visibilidade de processos pode depender das permissões."
                    : "Sem provedor para este sistema operacional.";
        string detalhesSegredos = windows
            ? "DPAPI CurrentUser."
            : linux
                ? "Secret Service por libsecret/secret-tool; requer chaveiro de sessão desbloqueado."
                : macos
                    ? "Keychain do macOS por Security.framework e CoreFoundation."
                    : "Sem provedor para este sistema operacional.";

        return
        [
            new("protecao-segredos", Estado("protecao-segredos", true), detalhesSegredos),
            new("redes-wifi", Estado("redes-wifi", true), detalhesWifi),
            new("portas-locais-e-pid", Estado("portas-locais-e-pid", true), detalhesPortas),
            new("vizinhos-ipv4-ipv6", Estado("vizinhos-ipv4-ipv6", true),
                "Consulta a tabela de vizinhos do sistema por arp/ip/ndp; a descoberta ativa e as permissões variam por plataforma."),
            new("captura-de-pacotes", Estado("captura-de-pacotes", true),
                "SharpPcap com Npcap no Windows, libpcap no Linux e BPF no macOS; exige backend instalado e permissões de captura."),
            new("nmap", Estado("nmap", true), "Exige executável Nmap instalado; o caminho e a versão são verificados em execução."),
            new("serial", Estado("serial", true), "System.IO.Ports; nomes de dispositivos, drivers e permissões variam por sistema."),
            new("terminal-ssh-telnet", Estado("terminal-ssh-telnet"), "SSH.NET e sockets .NET; validar host keys, algoritmos e shell dos equipamentos."),
            new("snmp", Estado("snmp"), "SharpSnmpLib e sockets .NET; validar agentes, timeouts, Engine ID e algoritmos homologados.")
        ];
    }
}
