namespace Netgatewaysaver.Services.Armazenamento;

public static class CaminhosDeDadosDaPlataforma
{
    public static string DiretorioDeDados => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Netgatewaysaver", "Dados");

    public static string ArquivoDeIncidentes => Path.Combine(DiretorioDeDados, "incidentes.json");
    public static string ArquivoDaFilaDeNotificacoes => Path.Combine(DiretorioDeDados, "fila-notificacoes.json");
    public static string ArquivoDoMotorSnmpV3 => Path.Combine(DiretorioDeDados, "motor-snmpv3.json");
    public static string ArquivoDeEventosSyslog => Path.Combine(DiretorioDeDados, "eventos-syslog.json");
    public static string DiretorioDeArquivosDeNotificacoes => Path.Combine(DiretorioDeDados, "arquivo-notificacoes");

    public static void GarantirDiretorios() => Directory.CreateDirectory(DiretorioDeDados);
}
