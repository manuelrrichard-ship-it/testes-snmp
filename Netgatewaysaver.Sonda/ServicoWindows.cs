using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.ServiceProcess;
using System.Text.Json;

namespace Netgatewaysaver.Sonda;

[SupportedOSPlatform("windows")]
internal sealed class ServicoWindows : ServiceBase
{
    private readonly CancellationTokenSource fim=new();
    private Task? trabalho;
    public ServicoWindows()
    {
        ServiceName="NetgatewaysaverSonda";
        CanShutdown=true;
        AutoLog=false;
    }
    protected override void OnStart(string[] args)
    {
        string raiz=AppContext.BaseDirectory;
        var plano=PlanoDeColeta.Abrir(Path.Combine(raiz,"plano.json"));
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(raiz,"segredos.dpapi")),null,DataProtectionScope.LocalMachine);
        Dictionary<string,string> cofre;
        try { cofre=JsonSerializer.Deserialize<Dictionary<string,string>>(bytes) ?? throw new InvalidDataException(); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
        var pasta=Path.Combine(raiz,"Dados",plano.Pop);
        Directory.CreateDirectory(pasta);
        foreach (var par in cofre)
            if (par.Key.StartsWith("NGS_CRED_",StringComparison.Ordinal) ||
                par.Key.StartsWith("NGS_API_",StringComparison.Ordinal) || par.Key.StartsWith("NGS_SMTP_",StringComparison.Ordinal) || par.Key.StartsWith("NGS_RELATORIOS_SMTP_",StringComparison.Ordinal) || par.Key.StartsWith("NGS_FLOW_",StringComparison.Ordinal) ||
                par.Key.StartsWith("NGS_SYSLOG_",StringComparison.Ordinal) || par.Key.StartsWith("NGS_TRAP_",StringComparison.Ordinal) ||
                par.Key is "NGS_PUSH_CONFIG" or "NGS_SAML_REQUISICAO_SENHA" or "NGS_SAML_CRIPTOGRAFIA_SENHA" or "NGS_EMAIL_TRANSACAO" or "NGS_RTP_BIND" or "NGS_RTP_ORIGENS" or "NGS_RTCP_BIND" or "NGS_RTCP_ORIGENS" or "NGS_MODBUS_ALVOS" or "NGS_OPCUA_PYTHON" or "NGS_SCRIPTS_MANIFESTO" or "NGS_AWS_CLI" or "NGS_DESCOBERTA_REDES" or "NGS_ROTAS_ALERTAS" or "NGS_COFRE_NOMES" or "NGS_PLANOS_REMOTOS" or "NGS_PLANO_ALVOS" or "NGS_NTFY_URL" or "NGS_NTFY_TOKEN" or "NGS_DIRETORIO_MONITORADO" or "NGS_TELEGRAM_TOKEN" or "NGS_TELEGRAM_CHAT" or "NGS_WEBHOOK_URL" or "NGS_WEBHOOK_CHAVE")
                Environment.SetEnvironmentVariable(par.Key,par.Value);
        string conexao=cofre["NGS_SONDA_BANCO"];
        trabalho=Task.Run(async ()=>{
            try { await Hospedagem.RodarAsync(plano,conexao,pasta,false,fim.Token); }
            catch (OperationCanceledException) when (fim.IsCancellationRequested) { }
            catch (Exception e)
            {
                try { File.AppendAllText(Path.Combine(pasta,"falhas.log"),$"{DateTimeOffset.UtcNow:O} {e.GetType().Name}\r\n"); }
                finally { Environment.Exit(1); }
            }
        });
    }
    protected override void OnStop()
    {
        fim.Cancel();
        trabalho?.Wait(TimeSpan.FromSeconds(20));
    }
    protected override void OnShutdown() => OnStop();
}
