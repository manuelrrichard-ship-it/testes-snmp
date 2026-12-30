using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Desktop;

public sealed record ServicosDaPlataforma(
    ILeitorDeRedesWifi LeitorWifi,
    ILeitorDePortasLocais LeitorDePortas,
    IProtecaoSegredos ProtecaoDeSegredos,
    IVerificadorDePermissoesElevadas VerificadorDePermissoes,
    ILeitorDeVizinhosDeRede LeitorDeVizinhos,
    IControladorDeCaptura Captura,
    ILocalizadorDeNmap LocalizadorDeNmap,
    IReadOnlySet<string> CapacidadesConfiguradas);

public static class RegistroDeProvedoresDaPlataforma
{
    private static readonly Lazy<ServicosDaPlataforma> Instancia = new(Criar, LazyThreadSafetyMode.ExecutionAndPublication);

    public static ServicosDaPlataforma Atual => Instancia.Value;

    private static ServicosDaPlataforma Criar()
    {
        ILeitorDeRedesWifi wifi;
        ILeitorDePortasLocais portas;
        IProtecaoSegredos segredos;
        IVerificadorDePermissoesElevadas permissoes;

        if (OperatingSystem.IsWindows())
        {
            wifi = Netgatewaysaver.Plataformas.Windows.ProvedorDePlataformaWindows.CriarLeitorWifi();
            portas = Netgatewaysaver.Plataformas.Windows.ProvedorDePlataformaWindows.CriarLeitorDePortas();
            segredos = Netgatewaysaver.Plataformas.Windows.ProvedorDePlataformaWindows.CriarProtecaoDeSegredos();
            permissoes = Netgatewaysaver.Plataformas.Windows.ProvedorDePlataformaWindows.CriarVerificadorDePermissoes();
        }
        else if (OperatingSystem.IsLinux())
        {
            wifi = Netgatewaysaver.Plataformas.Linux.ProvedorDePlataformaLinux.CriarLeitorWifi();
            portas = Netgatewaysaver.Plataformas.Linux.ProvedorDePlataformaLinux.CriarLeitorDePortas();
            segredos = Netgatewaysaver.Plataformas.Linux.ProvedorDePlataformaLinux.CriarProtecaoDeSegredos();
            permissoes = Netgatewaysaver.Plataformas.Linux.ProvedorDePlataformaLinux.CriarVerificadorDePermissoes();
        }
        else if (OperatingSystem.IsMacOS())
        {
            wifi = Netgatewaysaver.Plataformas.MacOS.ProvedorDePlataformaMacOS.CriarLeitorWifi();
            portas = Netgatewaysaver.Plataformas.MacOS.ProvedorDePlataformaMacOS.CriarLeitorDePortas();
            segredos = Netgatewaysaver.Plataformas.MacOS.ProvedorDePlataformaMacOS.CriarProtecaoDeSegredos();
            permissoes = Netgatewaysaver.Plataformas.MacOS.ProvedorDePlataformaMacOS.CriarVerificadorDePermissoes();
        }
        else
        {
            throw new PlatformNotSupportedException("O Netgatewaysaver ainda não possui provedores para este sistema operacional.");
        }

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            ProtecaoSegredosAplicacao.Configurar(segredos);

        var capacidades = new HashSet<string>(StringComparer.Ordinal)
        {
            "redes-wifi", "portas-locais-e-pid", "protecao-segredos", "vizinhos-ipv4-ipv6",
            "captura-de-pacotes", "nmap", "serial", "terminal-ssh-telnet", "snmp",
            "snmpv3-trap-inform-authpriv", "snmpv3-inventario-ifmib-lldp", "taxa-de-interface-por-delta",
            "fila-json-notificacoes", "webhook-https-hmac", "smtp-starttls", "retencao-restauracao-json",
            "resumo-operacional-noc"
        };
        return new ServicosDaPlataforma(wifi, portas, segredos, permissoes,
            new LeitorDeVizinhosDaPlataforma(), new GerenciadorDeCaptura(),
            new LocalizadorDeNmapDaPlataforma(), capacidades);
    }
}
