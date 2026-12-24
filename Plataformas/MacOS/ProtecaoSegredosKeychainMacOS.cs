using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Core.Contratos;

namespace Netgatewaysaver.Plataformas.MacOS;

public sealed class ProtecaoSegredosKeychainMacOS : IProtecaoSegredos
{
    private const uint Utf8 = 0x08000100;
    private static readonly IntPtr CoreFoundation = NativeLibrary.Load(
        "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation");

    public byte[] Proteger(ReadOnlySpan<byte> dados, ReadOnlySpan<byte> contexto = default)
    {
        ExigirMacOS();
        string id = Guid.NewGuid().ToString("N");
        string hashContexto = HashContexto(contexto);
        string servico = $"Netgatewaysaver.{id}.{hashContexto}";
        IntPtr dicionario = CriarDicionario();
        IntPtr classe = CriarTexto("genp");
        IntPtr chaveClasse = CriarTexto("class");
        IntPtr chaveServico = CriarTexto("svce");
        IntPtr valorServico = CriarTexto(servico);
        IntPtr chaveConta = CriarTexto("acct");
        IntPtr valorConta = CriarTexto(Environment.UserName);
        IntPtr chaveDados = CriarTexto("v_Data");
        byte[] copiaDosDados = dados.ToArray();
        IntPtr valorDados = CFDataCreate(IntPtr.Zero, copiaDosDados, copiaDosDados.Length);
        CryptographicOperations.ZeroMemory(copiaDosDados);
        try
        {
            Definir(dicionario, chaveClasse, classe);
            Definir(dicionario, chaveServico, valorServico);
            Definir(dicionario, chaveConta, valorConta);
            Definir(dicionario, chaveDados, valorDados);
            int status = SecItemAdd(dicionario, out _);
            if (status != 0) throw new CryptographicException($"Keychain não conseguiu armazenar o segredo (OSStatus {status}).");
            return Encoding.UTF8.GetBytes($"keychain:v1:{id}:{hashContexto}");
        }
        finally
        {
            Liberar(dicionario, classe, chaveClasse, chaveServico, valorServico, chaveConta, valorConta, chaveDados, valorDados);
        }
    }

    public byte[] Desproteger(ReadOnlySpan<byte> dadosProtegidos, ReadOnlySpan<byte> contexto = default)
    {
        ExigirMacOS();
        string[] partes = Encoding.UTF8.GetString(dadosProtegidos).Split(':');
        if (partes.Length != 4 || partes[0] != "keychain" || partes[1] != "v1")
            throw new CryptographicException("Referência Keychain inválida.");
        string hashContexto = HashContexto(contexto);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(hashContexto), Encoding.ASCII.GetBytes(partes[3])))
            throw new CryptographicException("O contexto não corresponde ao segredo protegido.");

        IntPtr consulta = CriarDicionario();
        IntPtr classe = CriarTexto("genp");
        IntPtr chaveClasse = CriarTexto("class");
        IntPtr chaveServico = CriarTexto("svce");
        IntPtr valorServico = CriarTexto($"Netgatewaysaver.{partes[2]}.{hashContexto}");
        IntPtr chaveConta = CriarTexto("acct");
        IntPtr valorConta = CriarTexto(Environment.UserName);
        IntPtr chaveRetorno = CriarTexto("r_Data");
        IntPtr chaveLimite = CriarTexto("m_Limit");
        IntPtr limite = CriarTexto("m_LimitOne");
        IntPtr booleano = ObterBooleanoVerdadeiro();
        try
        {
            Definir(consulta, chaveClasse, classe);
            Definir(consulta, chaveServico, valorServico);
            Definir(consulta, chaveConta, valorConta);
            Definir(consulta, chaveRetorno, booleano);
            Definir(consulta, chaveLimite, limite);
            int status = SecItemCopyMatching(consulta, out IntPtr dados);
            if (status != 0 || dados == IntPtr.Zero)
                throw new CryptographicException($"Segredo não encontrado no Keychain (OSStatus {status}).");
            try
            {
                nint tamanho = CFDataGetLength(dados);
                if (tamanho < 0 || tamanho > int.MaxValue) throw new CryptographicException("Tamanho inválido no Keychain.");
                byte[] resultado = new byte[(int)tamanho];
                Marshal.Copy(CFDataGetBytePtr(dados), resultado, 0, resultado.Length);
                return resultado;
            }
            finally { CFRelease(dados); }
        }
        finally
        {
            Liberar(consulta, classe, chaveClasse, chaveServico, valorServico, chaveConta, valorConta,
                chaveRetorno, chaveLimite, limite);
        }
    }

    private static IntPtr CriarDicionario()
    {
        IntPtr chaves = NativeLibrary.GetExport(CoreFoundation, "kCFTypeDictionaryKeyCallBacks");
        IntPtr valores = NativeLibrary.GetExport(CoreFoundation, "kCFTypeDictionaryValueCallBacks");
        return CFDictionaryCreateMutable(IntPtr.Zero, 0, chaves, valores);
    }

    private static IntPtr CriarTexto(string valor) => CFStringCreateWithCString(IntPtr.Zero, valor, Utf8);

    private static void Definir(IntPtr dicionario, IntPtr chave, IntPtr valor) =>
        CFDictionarySetValue(dicionario, chave, valor);

    private static IntPtr ObterBooleanoVerdadeiro()
    {
        IntPtr simbolo = NativeLibrary.GetExport(CoreFoundation, "kCFBooleanTrue");
        return Marshal.ReadIntPtr(simbolo);
    }

    private static void Liberar(params IntPtr[] valores)
    {
        foreach (IntPtr valor in valores) if (valor != IntPtr.Zero) CFRelease(valor);
    }

    private static string HashContexto(ReadOnlySpan<byte> contexto) => Convert.ToHexString(SHA256.HashData(contexto));
    private static void ExigirMacOS()
    {
        if (!OperatingSystem.IsMacOS()) throw new PlatformNotSupportedException("Keychain está disponível neste provedor macOS.");
    }

    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFStringCreateWithCString(IntPtr allocator, [MarshalAs(UnmanagedType.LPUTF8Str)] string texto, uint encoding);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFDataCreate(IntPtr allocator, byte[] bytes, nint length);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern nint CFDataGetLength(IntPtr data);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFDataGetBytePtr(IntPtr data);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern IntPtr CFDictionaryCreateMutable(IntPtr allocator, nint capacity, IntPtr keyCallbacks, IntPtr valueCallbacks);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFDictionarySetValue(IntPtr dictionary, IntPtr key, IntPtr value);
    [DllImport("/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation")]
    private static extern void CFRelease(IntPtr value);
    [DllImport("/System/Library/Frameworks/Security.framework/Security")]
    private static extern int SecItemAdd(IntPtr attributes, out IntPtr result);
    [DllImport("/System/Library/Frameworks/Security.framework/Security")]
    private static extern int SecItemCopyMatching(IntPtr query, out IntPtr result);
}
