using System.Collections.ObjectModel;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Desktop.ViewModels;

public sealed class PainelDeCapacidadesViewModel
{
    public ObservableCollection<DisponibilidadeDaFuncionalidade> Capacidades { get; } =
        new(CatalogoDeCapacidadesDaPlataforma.Consultar(RegistroDeProvedoresDaPlataforma.Atual.CapacidadesConfiguradas));

    public string Plataforma => $"{Environment.OSVersion.Platform} · {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}";
    public string Runtime => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;
    public string Versao => "4.1.0-preview.6";
}
