using System.Collections.ObjectModel;
using System.IO;
using System.Media;
using System.Net.Sockets;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;
using Netgatewaysaver.Security;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private const int InventoryPageIndex = 10;

    private static readonly string[] DeviceTypes = ["Switch", "Roteador", "OLT", "Transporte óptico", "Servidor", "Outro", "Firewall", "DWDM", "ONU", "ONT", "Câmera", "NVR", "CLP", "Retificadora", "UPS", "PDU", "Sensor ambiental", "NMS"];

    public MonitorSnmp MonitorDaRede => _snmp;
    private Noc.DadosNoc? _dadosNoc;
    private bool _gravandoInventario;
    private readonly MonitorSnmp _snmp = new();
    private Guid? _editingId;
    private int? _selectedInterfaceIndex;
    private long _alarmVersion = -1;

    public ObservableCollection<LinhaDeDispositivo> Devices { get; } = [];

    [ObservableProperty] private LinhaDeDispositivo? _selectedDevice;

    [ObservableProperty] private string _formTitle = "Novo equipamento";
    [ObservableProperty] private string _formName = "";
    [ObservableProperty] private string _formAddress = "";
    [ObservableProperty] private string _formVendor = "";
    [ObservableProperty] private string _formLocation = "";
    [ObservableProperty] private string _formSerialNumber = "";
    [ObservableProperty] private string _formPort = "161";
    [ObservableProperty] private string _formPoll = "30";
    [ObservableProperty] private int _formTypeIndex;
    [ObservableProperty] private int _formVersionIndex = 2;
    [ObservableProperty] private string _formSnmpV3UserName = "";

    [ObservableProperty] private int _formMonitorIndex;

    [ObservableProperty] private string _formStatus = "";

    [ObservableProperty] private IReadOnlyList<EstatisticaDeInterface> _selectedInterfaces = [];
    [ObservableProperty] private EstatisticaDeInterface? _selectedInterface;
    [ObservableProperty] private IReadOnlyList<SerieDoGrafico> _deviceChart = [];
    [ObservableProperty] private IReadOnlyList<SerieDoGrafico> _interfaceChart = [];
    [ObservableProperty] private string _deviceChartTitle = "Selecione um equipamento para ver o tráfego.";
    [ObservableProperty] private string _interfaceChartTitle = "Selecione uma interface.";
    [ObservableProperty] private IReadOnlyList<LinhaDeAlarme> _alarmRows = [];
    [ObservableProperty] private string _summaryText = "Nenhum equipamento cadastrado.";
    [ObservableProperty] private int _alarmsCritical;
    [ObservableProperty] private int _alarmsWarning;
    [ObservableProperty] private string _lastAlarmText = "";

    partial void OnSelectedDeviceChanged(LinhaDeDispositivo? value)
    {
        _selectedInterfaceIndex = null;
        SelectedInterface = null;
        AtualizarDispositivoSelecionado();
    }

    partial void OnSelectedInterfaceChanged(EstatisticaDeInterface? value)
    {
        if (value is not null) _selectedInterfaceIndex = value.Index;
        AtualizarGraficos();
    }

    private void IniciarMonitoramento(CancellationToken ct)
    {
        var dados = _dadosNoc ?? throw new InvalidOperationException();
        foreach (var device in dados.Equipamentos) Devices.Add(new LinhaDeDispositivo(device));
        AtualizarResumo();
        if (dados.Aviso is not null) FormStatus = dados.Aviso;

        _snmp.Polled += snapshot => Application.Current.Dispatcher.InvokeAsync(() => AplicarLeitura(snapshot));
        _snmp.Alarms.Raised += alarm => Application.Current.Dispatcher.InvokeAsync(() => AoDispararAlarme(alarm));
        _ = _snmp.ExecutarMonitoramentoAsync(() => dados.Equipamentos, ct);

        DetectarNmap();
    }


    private void AplicarLeitura(EstadoDoDispositivo snapshot)
    {
        var row = Devices.FirstOrDefault(d => d.Id == snapshot.Id);
        if (row is null) return;

        row.AplicarEstado(snapshot, _snmp.Alarms.ContarAtivos(snapshot.Id));
        if (ReferenceEquals(row, SelectedDevice)) AtualizarDispositivoSelecionado();
        AtualizarResumo();
    }

    private void AoDispararAlarme(LinhaDeAlarme alarm)
    {
        string level = alarm.Severidade == Severidade.Critical ? "CRÍTICO" : alarm.Severidade == Severidade.Warning ? "AVISO" : "INFO";
        LastAlarmText = $"{level}: {alarm.Device}, {alarm.Title}";
        AdicionarEventoDeEnlace(new EventoDeEnlace(DateTime.Now, alarm.Device, TipoDeEventoDeEnlace.Info, $"Alarme {level.ToLowerInvariant()}: {alarm.Device}, {alarm.Title}. {alarm.Detail}", true, false));

        if (alarm.Severidade == Severidade.Critical) SystemSounds.Hand.Play();
    }

    private void AtualizarCicloDeMonitoramento()
    {
        long version = _snmp.Alarms.Version;
        if (version == _alarmVersion) return;
        _alarmVersion = version;

        AlarmRows = _snmp.Alarms.ObterInstantaneo();
        (AlarmsCritical, AlarmsWarning) = _snmp.Alarms.ObterTotais();
        foreach (var row in Devices) row.AlarmCount = _snmp.Alarms.ContarAtivos(row.Id);
    }

    private void AtualizarResumo()
    {
        if (Devices.Count == 0)
        {
            SummaryText = "Nenhum equipamento cadastrado.";
            return;
        }

        int monitored = Devices.Count(d => d.Device.SnmpEnabled);
        int online = Devices.Count(d => d.Status == Alcancabilidade.Online);
        int offline = Devices.Count(d => d.Status == Alcancabilidade.Offline);
        SummaryText = $"{Devices.Count} equipamentos, {monitored} monitorados: {online} online, {offline} offline, {monitored - online - offline} aguardando.";
    }

    private void AtualizarDispositivoSelecionado()
    {
        var snapshot = SelectedDevice?.LastSnapshot;
        SelectedInterfaces = snapshot?.Interfaces.OrderBy(i => i.Index).ToList() ?? [];
        AtualizarGraficos();
    }

    private void AtualizarGraficos()
    {
        if (SelectedDevice is not { } row)
        {
            DeviceChart = [];
            InterfaceChart = [];
            DeviceChartTitle = "Selecione um equipamento para ver o tráfego.";
            InterfaceChartTitle = "Selecione uma interface.";
            return;
        }

        DeviceChart =
        [
            new SerieDoGrafico("Entrada", _snmp.ObterSeriesTotais(row.Id, true), "GoodBrush"),
            new SerieDoGrafico("Saída", _snmp.ObterSeriesTotais(row.Id, false), "AccentBrush")
        ];
        DeviceChartTitle = $"Tráfego total de {row.Name} (interfaces físicas ativas, uma amostra por consulta)";

        if (_selectedInterfaceIndex is { } index)
        {
            var (inbound, outbound) = _snmp.ObterSeriesDeInterfaces(row.Id, index);
            string name = SelectedInterfaces.FirstOrDefault(i => i.Index == index)?.Name ?? $"if{index}";
            InterfaceChart =
            [
                new SerieDoGrafico("Entrada", inbound, "GoodBrush"),
                new SerieDoGrafico("Saída", outbound, "AccentBrush")
            ];
            InterfaceChartTitle = $"Interface {name}";
        }
        else
        {
            InterfaceChart = [];
            InterfaceChartTitle = "Selecione uma interface na tabela.";
        }
    }

    public async Task<bool> SaveDeviceAsync(string community, string v3UserName, string authenticationPassword, string privacyPassword)
    {
        string name = FormName.Trim(), address = FormAddress.Trim();
        if (name.Length == 0 || address.Length == 0)
        {
            FormStatus = "Informe o nome e o endereço do equipamento.";
            return false;
        }
        if (!int.TryParse(FormPort, out int port) || port is < 1 or > 65535)
        {
            FormStatus = "Porta SNMP inválida: use um número de 1 a 65535.";
            return false;
        }
        if (!int.TryParse(FormPoll, out int poll) || poll is < 10 or > 3600)
        {
            FormStatus = "Intervalo inválido: use de 10 a 3600 segundos.";
            return false;
        }

        bool snmp = FormMonitorIndex == 0;
        var existing = _editingId is { } id ? Devices.FirstOrDefault(d => d.Id == id) : null;
        int snmpVersion = FormVersionIndex == 2 ? 3 : FormVersionIndex;
        string effectiveCommunity = community.Length > 0 ? community : existing?.Device.Community ?? "";
        string effectiveUser = snmpVersion == 3 ? (v3UserName.Length > 0 ? v3UserName.Trim() : existing?.Device.SnmpV3UserName ?? "") : "";
        string effectiveAuth = snmpVersion == 3 ? (authenticationPassword.Length > 0 ? authenticationPassword : existing?.Device.SnmpV3AuthenticationPassword ?? "") : "";
        string effectivePrivacy = snmpVersion == 3 ? (privacyPassword.Length > 0 ? privacyPassword : existing?.Device.SnmpV3PrivacyPassword ?? "") : "";

        if (snmp && (snmpVersion is 0 or 1) && effectiveCommunity.Length == 0)
        {
            FormStatus = "Informe a comunidade SNMP, ou escolha \"Só inventário\".";
            return false;
        }
        if (snmp && snmpVersion == 3 && (effectiveUser.Length == 0
            || System.Text.Encoding.UTF8.GetByteCount(effectiveAuth) < 8
            || System.Text.Encoding.UTF8.GetByteCount(effectivePrivacy) < 8
            || effectiveAuth == effectivePrivacy))
        {
            FormStatus = "SNMPv3 exige usuário, senhas diferentes de autenticação/privacidade e no mínimo 8 bytes em cada senha. Ao editar, deixe os campos de senha vazios para manter as atuais.";
            return false;
        }

        var device = new DispositivoInventariado
        {
            Id = existing?.Id ?? Guid.NewGuid(),
            Name = name,
            Address = address,
            Type = DeviceTypes[Math.Clamp(FormTypeIndex, 0, DeviceTypes.Length - 1)],
            Vendor = FormVendor.Trim(),
            Location = FormLocation.Trim(),
            SerialNumber = FormSerialNumber.Trim(),
            SnmpEnabled = snmp,
            SnmpPort = port,
            SnmpVersion = snmpVersion,
            PollSeconds = poll,
            Community = snmpVersion == 3 ? "" : effectiveCommunity,
            SnmpV3UserName = effectiveUser,
            SnmpV3AuthenticationPassword = effectiveAuth,
            SnmpV3PrivacyPassword = effectivePrivacy
        };

        string escopoInventario = $"inventario:{address}";
        SessaoAplicacao.Exigir(existing is null ? PermissaoAplicacao.CadastrarEquipamento : PermissaoAplicacao.AlterarConfiguracao, escopoInventario);
        bool alterouCredenciais = community.Length > 0 || v3UserName.Length > 0
            || authenticationPassword.Length > 0 || privacyPassword.Length > 0;
        if (alterouCredenciais) SessaoAplicacao.Exigir(PermissaoAplicacao.GerenciarCredenciais, escopoInventario);
        var novos = Devices.Select(d => d == existing ? device : d.Device).ToList();
        if (existing is null) novos.Add(device);
        if (!await PersistirInventarioAsync(novos)) return false;
        if (existing is null) Devices.Add(new LinhaDeDispositivo(device));
        else existing.Replace(device);

        LimparFormularioDeDispositivo();
        AtualizarResumo();
        _snmp.ConsultarAgora(device.Id);
        FormStatus = snmp ? $"\"{name}\" salvo. A primeira consulta SNMP já foi agendada." : $"\"{name}\" salvo no inventário.";

        return true;
    }

    public async Task TestarSnmpAsync(string community, string v3UserName, string authenticationPassword, string privacyPassword)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, $"snmp:{FormAddress.Trim()}");
        if (!int.TryParse(FormPort, out int port) || port is < 1 or > 65535)
        {
            FormStatus = "Porta SNMP inválida.";
            return;
        }

        var existing = _editingId is { } id ? Devices.FirstOrDefault(d => d.Id == id) : null;
        int snmpVersion = FormVersionIndex == 2 ? 3 : FormVersionIndex;
        string effective = community.Length > 0 ? community : existing?.Device.Community ?? "";
        string effectiveUser = v3UserName.Length > 0 ? v3UserName.Trim() : existing?.Device.SnmpV3UserName ?? "";
        string effectiveAuth = authenticationPassword.Length > 0 ? authenticationPassword : existing?.Device.SnmpV3AuthenticationPassword ?? "";
        string effectivePrivacy = privacyPassword.Length > 0 ? privacyPassword : existing?.Device.SnmpV3PrivacyPassword ?? "";
        if (FormAddress.Trim().Length == 0 || (snmpVersion != 3 && effective.Length == 0))
        {
            FormStatus = "Para testar, informe o endereço e a comunidade SNMP.";
            return;
        }
        if (snmpVersion == 3 && (effectiveUser.Length == 0 || System.Text.Encoding.UTF8.GetByteCount(effectiveAuth) < 8
            || System.Text.Encoding.UTF8.GetByteCount(effectivePrivacy) < 8 || effectiveAuth == effectivePrivacy))
        {
            FormStatus = "Para testar SNMPv3, informe usuário e duas senhas diferentes, com no mínimo 8 bytes cada.";
            return;
        }

        var probe = new DispositivoInventariado
        {
            Address = FormAddress.Trim(), SnmpPort = port, SnmpVersion = snmpVersion, Community = effective,
            SnmpV3UserName = effectiveUser, SnmpV3AuthenticationPassword = effectiveAuth,
            SnmpV3PrivacyPassword = effectivePrivacy
        };

        FormStatus = "Testando SNMP…";
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
            FormStatus = await MonitorSnmp.TestarAsync(probe, cts.Token);
        }
        catch (OperationCanceledException)
        {
            FormStatus = "O teste demorou demais e foi interrompido.";
        }
        catch (Exception ex) when (ex is ExcecaoSnmp or SocketException or FormatException)
        {
            FormStatus = ex.Message;
        }
    }

    [RelayCommand]
    private void EditarDispositivoSelecionado()
    {
        if (SelectedDevice is not { } row) return;

        var d = row.Device;
        _editingId = d.Id;
        FormTitle = $"Editar: {d.Name}";
        FormName = d.Name;
        FormAddress = d.Address;
        FormVendor = d.Vendor;
        FormLocation = d.Location;
        FormSerialNumber = d.SerialNumber;
        FormPort = d.SnmpPort.ToString();
        FormPoll = d.PollSeconds.ToString();
        FormTypeIndex = Math.Max(0, Array.IndexOf(DeviceTypes, d.Type));
        FormVersionIndex = d.SnmpVersion == 3 ? 2 : d.SnmpVersion;
        FormSnmpV3UserName = d.SnmpV3UserName;
        FormMonitorIndex = d.SnmpEnabled ? 0 : 1;
        FormStatus = "Deixe as credenciais em branco para manter as atuais.";
    }

    [RelayCommand]
    private async Task RemoverDispositivoSelecionadoAsync()
    {
        if (SelectedDevice is not { } row) return;
        SessaoAplicacao.Exigir(PermissaoAplicacao.AlterarConfiguracao, $"inventario:{row.Address}");

        if (!await PersistirInventarioAsync(Devices.Where(d => d != row).Select(d => d.Device).ToArray())) return;
        Devices.Remove(row);
        _snmp.Alarms.LimparDispositivo(row.Id);
        if (_editingId == row.Id) LimparFormularioDeDispositivo();
        SelectedDevice = null;
        AtualizarResumo();
        FormStatus = $"\"{row.Name}\" removido.";
    }

    [RelayCommand]
    private void LimparFormularioDeDispositivo()
    {
        _editingId = null;
        FormTitle = "Novo equipamento";
        FormName = FormAddress = FormVendor = FormLocation = FormSerialNumber = "";
        FormPort = "161";
        FormPoll = "30";
        FormTypeIndex = 0;
        FormVersionIndex = 2;
        FormSnmpV3UserName = "";
        FormMonitorIndex = 0;
    }

    private async Task<bool> PersistirInventarioAsync(IReadOnlyList<DispositivoInventariado> novos)
    {
        if (_dadosNoc is null || _gravandoInventario)
        {
            FormStatus = "Aguarde a abertura ou a gravação do inventário.";
            return false;
        }
        _gravandoInventario = true;
        try
        {
            await _dadosNoc.SalvarInventarioAsync(_dadosNoc.Equipamentos, novos, _cts?.Token ?? default);
            return true;
        }
        catch (Exception ex)
        {
            FormStatus = Noc.DadosNoc.ExplicarFalha(ex);
            return false;
        }
        finally { _gravandoInventario = false; }
    }
}
