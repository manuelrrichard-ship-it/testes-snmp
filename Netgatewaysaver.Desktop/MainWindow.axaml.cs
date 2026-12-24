using Avalonia.Controls;
using Netgatewaysaver.Desktop.ViewModels;

namespace Netgatewaysaver.Desktop;

public partial class JanelaPrincipal : Window
{
    public JanelaPrincipal()
    {
        InitializeComponent();
        DataContext = new PainelDeCapacidadesViewModel();
    }
}
