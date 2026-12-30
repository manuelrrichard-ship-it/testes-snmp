using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace Netgatewaysaver.Sonda;

[SupportedOSPlatform("windows")]
internal static class EstadoDaInstalacaoWindows
{
    internal static async Task<object> ConsultarAsync(CancellationToken ct)
    {
        string raiz=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NetgatewaysaverSonda");
        var plano=PlanoDeColeta.Abrir(Path.Combine(raiz,"plano.json"));
        if(plano.Central||plano.Pop=="local")throw new InvalidDataException("Atualização assistida apenas para sondas de POP.");
        string cofre=Path.Combine(raiz,"segredos.dpapi");
        if(new FileInfo(cofre).Length>1048576)throw new InvalidDataException();
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(cofre),null,DataProtectionScope.LocalMachine);
        Dictionary<string,string> segredos;
        try{segredos=JsonSerializer.Deserialize<Dictionary<string,string>>(bytes)??throw new InvalidDataException();}
        finally{CryptographicOperations.ZeroMemory(bytes);}
        string conexao=segredos.TryGetValue("NGS_SONDA_BANCO",out var c)?c:throw new InvalidDataException();
        segredos.Clear();
        return await EstadoDaInstalacao.ConsultarAsync(plano,conexao,ct);
    }
}
