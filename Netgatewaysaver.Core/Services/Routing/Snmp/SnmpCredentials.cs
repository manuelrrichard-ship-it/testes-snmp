namespace Netgatewaysaver.Services.Routing;

public enum SnmpVersion { V1, V2c, V3 }

public sealed record SnmpCredentials
{
    public SnmpVersion Version { get; init; } = SnmpVersion.V2c;
    public string Community { get; init; } = "public";
    public int TimeoutMs { get; init; } = 3000;
    public int Retries { get; init; } = 1;
    public int Port { get; init; } = 161;
}
