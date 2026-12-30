using System;
using Lextm.SharpSnmpLib;

namespace Netgatewaysaver.Services.Routing;

internal static class SnmpVariableExtensions
{
    public static string ComoTexto(this Variable v) => v.Data switch
    {
        OctetString os      => os.ToString(),
        Integer32 i32       => i32.ToInt32().ToString(),
        Gauge32 g           => g.ToUInt32().ToString(),
        Counter32 c         => c.ToUInt32().ToString(),
        TimeTicks t         => t.ToUInt32().ToString(),
        ObjectIdentifier o  => o.ToString(),
        null                => string.Empty,
        _                   => v.Data.ToString()
    };

    public static uint ComoInteiroSemSinal32(this Variable v) => v.Data switch
    {
        Integer32 i32 => (uint)i32.ToInt32(),
        Gauge32 g     => g.ToUInt32(),
        Counter32 c   => c.ToUInt32(),
        TimeTicks t   => t.ToUInt32(),
        OctetString os => uint.TryParse(os.ToString(), out var n) ? n : 0u,
        _ => 0u
    };

    public static int ComoInteiro32(this Variable v) => v.Data switch
    {
        Integer32 i32 => i32.ToInt32(),
        Gauge32 g     => (int)g.ToUInt32(),
        Counter32 c   => (int)c.ToUInt32(),
        _ => 0
    };

    public static byte[] ComoBytes(this Variable v) => v.Data switch
    {
        OctetString os => os.GetRaw(),
        _ => Array.Empty<byte>()
    };

    public static string IndiceApos(this Variable v, string baseOid)
    {
        var full = v.Id.ToString();
        if (!full.StartsWith(baseOid + ".", StringComparison.Ordinal))
            return string.Empty;
        return full.Substring(baseOid.Length + 1);
    }
}
