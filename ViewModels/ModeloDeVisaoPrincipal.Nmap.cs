using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Services;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private static readonly string[] NmapProfileHints =
    [
        "Descoberta (-sn): só lista quem está ativo, com MAC e fabricante na rede local. Rápida.",
        "Portas comuns (-F): as 100 portas mais usadas, apenas as abertas.",
        "Equipamentos de rede: SSH, Telnet, HTTP(S), BGP, SNMP, Smart Install e outras portas de gerência.",
        "SNMP (UDP 161): acha equipamentos com SNMP ativo. Precisa de administrador e do Npcap.",
        "Serviços e versões (-sV): identifica o programa e a versão em cada porta aberta.",
        "Sistema operacional (-O): tenta adivinhar o sistema do equipamento. Precisa de administrador e do Npcap."
    ];

    private readonly ExecutorNmap _nmapRunner = new();

    public ObservableCollection<ResultadoHostNmap> NmapHosts { get; } = [];

    [ObservableProperty] private string _nmapTarget = "";
    [ObservableProperty] private string _nmapPorts = "";
    [ObservableProperty] private string _nmapPath = "";
    [ObservableProperty] private string _nmapStatus = "";
    [ObservableProperty] private double _nmapFraction;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NmapProfileHint))]
    private int _nmapProfileIndex = 2;

    [ObservableProperty, NotifyPropertyChangedFor(nameof(NmapHostPorts))]
    private ResultadoHostNmap? _selectedNmapHost;

    public string NmapProfileHint => NmapProfileHints[Math.Clamp(NmapProfileIndex, 0, NmapProfileHints.Length - 1)];

    public IReadOnlyList<InformacaoPortaNmap> NmapHostPorts => SelectedNmapHost?.Ports ?? [];

    private void DetectarNmap()
    {
        string? found = LocalizadorNmap.Localizar(NmapPath);
        if (found is not null)
        {
            NmapPath = found;
            NmapStatus = "Nmap encontrado. Informe um alvo e escolha o perfil.";
        }
        else
        {
            NmapStatus = "Nmap não encontrado. Instale em nmap.org ou informe o caminho do executável do Nmap ao lado.";
        }
    }

    [RelayCommand]
    private void UsarMinhaRedeNoNmap()
    {
        if (_lastAdapter?.Info is not { LocalIp: { } ip } info)
        {
            NmapStatus = "Sem adaptador ativo com IPv4.";
            return;
        }

        int prefix = info.PrefixLength is >= 20 and <= 30 ? info.PrefixLength : 24;
        uint mask = uint.MaxValue << (32 - prefix);
        NmapTarget = $"{UtilitarioIp.ConverterDeInteiro(UtilitarioIp.ConverterParaInteiro(ip) & mask)}/{prefix}";
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task ExecutarNmapAsync(CancellationToken ct)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarDiagnostico, $"nmap:{NmapTarget.Trim()}");
        var path = LocalizadorNmap.Localizar(NmapPath);
        if (path is null)
        {
            NmapStatus = "Nmap não encontrado. Instale em nmap.org ou informe o caminho do executável do Nmap.";
            return;
        }
        NmapPath = path;

        string target;
        List<string> args;
        try
        {
            target = await AlvosNmap.ResolverAlvoAsync(NmapTarget, ct);
            args = PerfisNmap.MontarArgumentos(NmapProfileIndex, NmapPorts, target);
        }
        catch (OperationCanceledException)
        {
            NmapStatus = "Cancelado.";
            return;
        }
        catch (Exception ex) when (ex is InvalidOperationException or FormatException)
        {
            NmapStatus = ex.Message;
            return;
        }

        NmapHosts.Clear();
        SelectedNmapHost = null;
        NmapFraction = 0;
        NmapStatus = (NmapProfileIndex is 3 or 5) && !IsAdmin
            ? $"Executando em {target}. Este perfil funciona melhor como administrador."
            : $"Executando em {target}…";

        var progress = new Progress<double>(f => NmapFraction = f);
        var found = new Progress<ResultadoHostNmap>(host => NmapHosts.Add(host));

        try
        {
            var summary = await _nmapRunner.ExecutarAsync(path, args, progress, found, $"nmap:{target}", ct);
            NmapStatus = $"Concluído em {summary.Elapsed.TotalSeconds:0.0} s: {summary.HostsUp} equipamento(s) ativo(s)."
                         + (summary.Warnings is null ? "" : $" Aviso do nmap: {summary.Warnings}");
        }
        catch (OperationCanceledException)
        {
            NmapStatus = $"Cancelado. {NmapHosts.Count} equipamento(s) encontrado(s) até aqui.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            NmapStatus = $"Falha ao executar o nmap: {ex.Message}";
        }
    }

    [RelayCommand]
    private void AdicionarNmapAoInventario()
    {
        if (SelectedNmapHost is not { } host) return;

        LimparFormularioDeDispositivo();
        FormAddress = host.Ip;
        FormName = host.Hostname.Length > 0 ? host.Hostname : host.Ip;
        FormVendor = host.Vendor;
        FormStatus = $"Dados do nmap carregados para {host.Ip}. Escolha o tipo, informe a comunidade SNMP e salve.";
        SelectedPage = InventoryPageIndex;
    }
}
