using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Netgatewaysaver.Core.Contratos;
using Netgatewaysaver.Services.Eventos;
using Netgatewaysaver.Services.Painel;
using System.Data.Common;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Desktop.ViewModels;

public sealed class PainelDeCapacidadesViewModel : INotifyPropertyChanged
{
    private readonly ServicoDeResumoNoc? resumoNoc;
    private string estadoResumo = "Aguardando leitura dos incidentes.";
    private string incidentesAbertos = "—";
    private string incidentesCriticos = "—";
    private string incidentesEmAtendimento = "—";
    private string incidentesSimulados = "—";

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<DisponibilidadeDaFuncionalidade> Capacidades { get; } =
        new(CatalogoDeCapacidadesDaPlataforma.Consultar(RegistroDeProvedoresDaPlataforma.Atual.CapacidadesConfiguradas));
    public ObservableCollection<IncidenteDeRede> IncidentesRecentes { get; } = [];
    public string Plataforma => $"{Environment.OSVersion.Platform} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}";
    public string Runtime => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
    public string Versao => "4.1.0-preview.127";
    public string OrigemIncidentes { get; }
    public string EstadoResumo { get => estadoResumo; private set => Definir(ref estadoResumo, value); }
    public string IncidentesAbertos { get => incidentesAbertos; private set => Definir(ref incidentesAbertos, value); }
    public string IncidentesCriticos { get => incidentesCriticos; private set => Definir(ref incidentesCriticos, value); }
    public string IncidentesEmAtendimento { get => incidentesEmAtendimento; private set => Definir(ref incidentesEmAtendimento, value); }
    public string IncidentesSimulados { get => incidentesSimulados; private set => Definir(ref incidentesSimulados, value); }

    public PainelDeCapacidadesViewModel(IRepositorioDeIncidentes? incidentes)
    {
        OrigemIncidentes = incidentes is null ? "INDISPONÍVEL" : incidentes is RepositorioJsonDeIncidentes ? "JSON LOCAL" : "POSTGRESQL";
        if (incidentes is null) estadoResumo = "Resumo indisponível nesta sessão.";
        else resumoNoc = new ServicoDeResumoNoc(incidentes);
    }

    public async Task AtualizarResumoAsync(CancellationToken cancellationToken = default)
    {
        if (resumoNoc is null) return;
        try
        {
            var resumo = await resumoNoc.ObterAsync(cancellationToken);
            IncidentesAbertos = resumo.IncidentesAbertos.ToString();
            IncidentesCriticos = resumo.IncidentesCriticos.ToString();
            IncidentesEmAtendimento = resumo.IncidentesEmAtendimento.ToString();
            IncidentesSimulados = resumo.IncidentesSimulados.ToString();
            IncidentesRecentes.Clear();
            foreach (var incidente in resumo.IncidentesRecentes) IncidentesRecentes.Add(incidente);
            EstadoResumo = $"Resumo atualizado em {resumo.GeradoEmUtc.ToLocalTime():dd/MM/yyyy HH:mm:ss}.";
        }
        catch (Exception ex) when (ex is DbException or TimeoutException or IOException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            IncidentesAbertos = IncidentesCriticos = IncidentesEmAtendimento = IncidentesSimulados = "—";
            IncidentesRecentes.Clear();
            EstadoResumo = "Leitura dos incidentes indisponível. Nova tentativa em 10 segundos.";
        }
    }

    public async Task ExecutarAtualizacaoContinuaAsync(CancellationToken cancellationToken)
    {
        using var temporizador = new PeriodicTimer(TimeSpan.FromSeconds(10));
        do
        {
            await AtualizarResumoAsync(cancellationToken);
        } while (await temporizador.WaitForNextTickAsync(cancellationToken));
    }

    private void Definir<T>(ref T campo, T valor, [CallerMemberName] string? propriedade = null)
    {
        if (EqualityComparer<T>.Default.Equals(campo, valor)) return;
        campo = valor;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propriedade));
    }
}
