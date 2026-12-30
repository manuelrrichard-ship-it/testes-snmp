using System.Security.Cryptography;
using System.Text;

namespace Netgatewaysaver.Services.Notificacoes;

public static class RespostaXoauth2
{
    public static bool Valida(string usuario,string token) =>
        usuario is {Length:>=1 and <=254} && usuario.All(c=>c>=33 && c<=126) &&
        token is {Length:>=1 and <=8192} && token.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~' or '+' or '/' or '=');

    public static async Task EnviarAsync(Stream fluxo,string usuario,string token,CancellationToken ct)
    {
        if(!Valida(usuario,token))throw new InvalidDataException("Credencial OAuth2 de e-mail inválida.");
        byte[] dados=Encoding.ASCII.GetBytes("user="+usuario+"\u0001auth=Bearer "+token+"\u0001\u0001");
        char[] codificado=new char[((dados.Length+2)/3)*4];
        byte[] linha=new byte[codificado.Length+2];
        try
        {
            if(!Convert.TryToBase64Chars(dados,codificado,out int n))throw new InvalidDataException();
            for(int i=0;i<n;i++)linha[i]=(byte)codificado[i];
            linha[n]=13;linha[n+1]=10;
            await fluxo.WriteAsync(linha.AsMemory(0,n+2),ct);
            await fluxo.FlushAsync(ct);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(dados);
            Array.Clear(codificado);
            CryptographicOperations.ZeroMemory(linha);
        }
    }
}
