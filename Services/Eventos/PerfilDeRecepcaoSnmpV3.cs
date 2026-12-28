using System.Net;
using System.Text;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Security;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Services.Eventos;

public enum AlgoritmoDeAutenticacaoSnmpV3 { Sha256, Sha384, Sha512 }

public sealed record PerfilDeRecepcaoSnmpV3(IPAddress Origem, string Usuario, string SenhaDeAutenticacao,
    string SenhaDePrivacidade, string EngineIdEsperadoHex, AlgoritmoDeAutenticacaoSnmpV3 Algoritmo,
    bool AceitarTrap = true, bool AceitarInform = false, int? EngineBootsSincronizado = null,
    int? EngineTimeSincronizado = null, DateTimeOffset? SincronizadoEmUtc = null,
    string ContextoPermitido = "", long? MarcaMonotonicaSincronizacao = null,
    string? ContextEngineIdEsperadoHex = null)
{
    public static PerfilDeRecepcaoSnmpV3 CriarParaTrap(IPAddress origem, CredenciaisSnmpV3 credenciais,
        SincronizacaoDeEngineSnmpV3 sincronizacao, string? contextEngineIdEsperadoHex = null)
    {
        ArgumentNullException.ThrowIfNull(credenciais);
        ArgumentNullException.ThrowIfNull(sincronizacao);
        return new PerfilDeRecepcaoSnmpV3(origem, credenciais.UserName, credenciais.AuthenticationPassword,
            credenciais.PrivacyPassword, sincronizacao.EngineIdHex, ConverterAlgoritmo(credenciais.Authentication),
            true, false, sincronizacao.EngineBoots, sincronizacao.EngineTime, sincronizacao.SincronizadoEmUtc,
            credenciais.ContextName ?? string.Empty, sincronizacao.MarcaMonotonica, contextEngineIdEsperadoHex);
    }

    public static PerfilDeRecepcaoSnmpV3 CriarParaInform(IPAddress origem, CredenciaisSnmpV3 credenciais,
        MotorDeSegurancaSnmpV3 motorLocal, string? contextEngineIdEsperadoHex = null)
    {
        ArgumentNullException.ThrowIfNull(credenciais);
        ArgumentNullException.ThrowIfNull(motorLocal);
        return new PerfilDeRecepcaoSnmpV3(origem, credenciais.UserName, credenciais.AuthenticationPassword,
            credenciais.PrivacyPassword, motorLocal.EngineIdHex, ConverterAlgoritmo(credenciais.Authentication),
            false, true, ContextoPermitido: credenciais.ContextName ?? string.Empty,
            ContextEngineIdEsperadoHex: contextEngineIdEsperadoHex);
    }

    private static AlgoritmoDeAutenticacaoSnmpV3 ConverterAlgoritmo(Netgatewaysaver.Services.AlgoritmoDeAutenticacaoSnmpV3 algoritmo) => algoritmo switch
    {
        Netgatewaysaver.Services.AlgoritmoDeAutenticacaoSnmpV3.Sha256 => AlgoritmoDeAutenticacaoSnmpV3.Sha256,
        Netgatewaysaver.Services.AlgoritmoDeAutenticacaoSnmpV3.Sha384 => AlgoritmoDeAutenticacaoSnmpV3.Sha384,
        Netgatewaysaver.Services.AlgoritmoDeAutenticacaoSnmpV3.Sha512 => AlgoritmoDeAutenticacaoSnmpV3.Sha512,
        _ => throw new ArgumentOutOfRangeException(nameof(algoritmo))
    };

    public void Validar(MotorDeSegurancaSnmpV3 motorLocal)
    {
        ArgumentNullException.ThrowIfNull(motorLocal);
        ArgumentNullException.ThrowIfNull(Origem);
        IPAddress origemNormalizada = Origem.IsIPv4MappedToIPv6 ? Origem.MapToIPv4() : Origem;
        byte[] bytesOrigem = origemNormalizada.GetAddressBytes();
        bool multicast = origemNormalizada.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
            ? bytesOrigem[0] >= 224
            : origemNormalizada.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && bytesOrigem[0] == 0xFF;
        if (origemNormalizada.Equals(IPAddress.Any) || origemNormalizada.Equals(IPAddress.IPv6Any) || multicast
            || string.IsNullOrWhiteSpace(Usuario) || Encoding.ASCII.GetByteCount(Usuario) is < 1 or > 32
            || Usuario.Any(c => c is < '!' or > '~') || ContextoPermitido is null || ContextoPermitido.Length > 32
            || ContextoPermitido.Any(c => c is < ' ' or > '~') || string.IsNullOrWhiteSpace(SenhaDeAutenticacao) || SenhaDeAutenticacao.Length < 8 || SenhaDeAutenticacao.Length > 128 || SenhaDeAutenticacao.Any(c => c is < ' ' or > '~')
            || string.IsNullOrWhiteSpace(SenhaDePrivacidade) || SenhaDePrivacidade.Length < 8 || SenhaDePrivacidade.Length > 128 || SenhaDePrivacidade.Any(c => c is < ' ' or > '~')
            || string.Equals(SenhaDeAutenticacao, SenhaDePrivacidade, StringComparison.Ordinal)
            || !Enum.IsDefined(Algoritmo) || AceitarTrap == AceitarInform
            || !MotorDeSegurancaSnmpV3.TentarDecodificarEngineId(EngineIdEsperadoHex, out _))
            throw new ArgumentException("Perfil de recepção SNMPv3 inválido.");
        if (ContextEngineIdEsperadoHex is not null
            && !string.Equals(ContextEngineIdEsperadoHex, "8000000006", StringComparison.OrdinalIgnoreCase)
            && !MotorDeSegurancaSnmpV3.TentarDecodificarEngineId(ContextEngineIdEsperadoHex, out _))
            throw new ArgumentException("Context Engine ID esperado inválido.", nameof(ContextEngineIdEsperadoHex));
        if (AceitarInform && !motorLocal.EngineIdCorresponde(EngineIdEsperadoHex))
            throw new ArgumentException("Para Inform, Engine ID esperado deve ser o Engine ID local do receptor.");
        if (AceitarTrap && (EngineBootsSincronizado is null or < 0 or >= int.MaxValue
            || EngineTimeSincronizado is null or < 0 or >= int.MaxValue || SincronizadoEmUtc is null
            || SincronizadoEmUtc.Value.Offset != TimeSpan.Zero || MarcaMonotonicaSincronizacao is null or <= 0))
            throw new ArgumentException("Trap SNMPv3 exige sincronização inicial de engineBoots/engineTime obtida por descoberta autenticada.");
    }

    public override string ToString() => $"Perfil SNMPv3 {Origem} / usuário {Usuario} (segredos omitidos)";

    internal UserRegistry CriarRegistroDeUsuarios()
    {
        IAuthenticationProvider autenticador = Algoritmo switch
        {
            AlgoritmoDeAutenticacaoSnmpV3.Sha256 => new SHA256AuthenticationProvider(new OctetString(SenhaDeAutenticacao, Encoding.ASCII)),
            AlgoritmoDeAutenticacaoSnmpV3.Sha384 => new SHA384AuthenticationProvider(new OctetString(SenhaDeAutenticacao, Encoding.ASCII)),
            AlgoritmoDeAutenticacaoSnmpV3.Sha512 => new SHA512AuthenticationProvider(new OctetString(SenhaDeAutenticacao, Encoding.ASCII)),
            _ => throw new ArgumentOutOfRangeException(nameof(Algoritmo))
        };
        var privacidade = new AESPrivacyProvider(new OctetString(SenhaDePrivacidade, Encoding.ASCII), autenticador);
        var registro = new UserRegistry();
        registro.Add(new OctetString(Usuario, Encoding.ASCII), privacidade);
        return registro;
    }
}
