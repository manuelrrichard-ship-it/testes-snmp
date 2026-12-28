using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Netgatewaysaver.Services.Armazenamento;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Desktop;

public partial class App : Application
{
    private CancellationTokenSource? canceladorRetencao;
    private Task? tarefaRetencao;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            CaminhosDeDadosDaPlataforma.GarantirDiretorios();
            var fila = new FilaPersistenteDeNotificacoes(CaminhosDeDadosDaPlataforma.ArquivoDaFilaDeNotificacoes);
            var retencao = new ServicoDeRetencaoDaFila(fila, CaminhosDeDadosDaPlataforma.DiretorioDeArquivosDeNotificacoes);
            var cancelador = new CancellationTokenSource();
            canceladorRetencao = cancelador;
            tarefaRetencao = Task.Run(() => retencao.ExecutarAsync(cancelador.Token), cancelador.Token);
            desktop.Exit += AoEncerrarAplicacao;
            desktop.MainWindow = new JanelaPrincipal();
        }
        base.OnFrameworkInitializationCompleted();
    }

    private void AoEncerrarAplicacao(object? sender, ControlledApplicationLifetimeExitEventArgs args)
    {
        canceladorRetencao?.Cancel();
        try { tarefaRetencao?.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Trace.TraceError("Falha ao encerrar o serviço de retenção: {0}", ex.GetBaseException().Message); }
        finally
        {
            canceladorRetencao?.Dispose();
            canceladorRetencao = null;
        }
    }
}
