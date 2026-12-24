using System.Buffers.Binary;
using System.Net;

namespace Netgatewaysaver.Services;

public static class UtilitarioIp
{
    public static uint ConverterParaInteiro(IPAddress ip) =>
        BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());

    public static IPAddress ConverterDeInteiro(uint value)
    {
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return new IPAddress(bytes);
    }
}

public static class FormatadorDeBytes
{
    private static readonly string[] Units = ["B", "KB", "MB", "GB", "TB"];

    public static string FormatarTamanho(long bytes)
    {
        double value = bytes;
        int unit = 0;
        while (value >= 1024 && unit < Units.Length - 1)
        {
            value /= 1024;
            unit++;
        }
        return unit == 0 ? $"{value:0} {Units[unit]}" : $"{value:0.0} {Units[unit]}";
    }

    public static string FormatarTaxa(double bitsPerSecond) => bitsPerSecond switch
    {
        >= 1e9 => $"{bitsPerSecond / 1e9:0.00} Gbps",
        >= 1e6 => $"{bitsPerSecond / 1e6:0.0} Mbps",
        >= 1e3 => $"{bitsPerSecond / 1e3:0} kbps",
        _ => $"{bitsPerSecond:0} bps"
    };
}
