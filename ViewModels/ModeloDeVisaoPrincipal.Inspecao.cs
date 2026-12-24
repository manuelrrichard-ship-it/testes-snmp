using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.ViewModels;

public partial class ModeloDeVisaoPrincipal
{
    private const int InspectorPageIndex = 8;

    private const string NoPacketText =
        "Nenhum pacote selecionado. Na página Protocolos, selecione um quadro e dê dois cliques (ou use \"Abrir pacote\").";

    [ObservableProperty] private EventoDeQuadro? _selectedFrame;

    [ObservableProperty] private string _packetTitle = NoPacketText;
    [ObservableProperty] private IReadOnlyList<CampoDePacote> _packetFields = [];
    [ObservableProperty] private string _packetHex = "";

    [ObservableProperty, NotifyPropertyChangedFor(nameof(PauseButtonText))]
    private bool _isFramesPaused;

    public string PauseButtonText => IsFramesPaused ? "Retomar lista" : "Pausar lista";

    partial void OnSelectedFrameChanged(EventoDeQuadro? value)
    {
        if (value is not null) InspecionarQuadro(value);
    }

    private void InspecionarQuadro(EventoDeQuadro frame)
    {
        if (frame.Data is not { } data)
        {
            PacketTitle = NoPacketText;
            PacketFields = [];
            PacketHex = "";
            return;
        }

        PacketTitle = $"{frame.TimeText} em {frame.Interface}: {frame.Protocol}, {frame.Length} bytes. "
                      + $"{frame.Source} → {frame.Destination}";
        PacketFields = DecodificadorDePacotes.Decodificar(data);
        PacketHex = DecodificadorDePacotes.GerarDumpHexadecimal(data);
    }

    public void AbrirPacoteDoVizinho(LinhaDeVizinho row)
    {
        var frame = _capture.ObterQuadroDoVizinho(row.Key);
        if (frame is null) return;

        InspecionarQuadro(frame);
        SelectedPage = InspectorPageIndex;
    }

    [RelayCommand]
    private void AlternarPausaDosQuadros() => IsFramesPaused = !IsFramesPaused;

    [RelayCommand]
    private void AbrirQuadroSelecionado()
    {
        if (SelectedFrame is not null) InspecionarQuadro(SelectedFrame);
        SelectedPage = InspectorPageIndex;
    }
}
