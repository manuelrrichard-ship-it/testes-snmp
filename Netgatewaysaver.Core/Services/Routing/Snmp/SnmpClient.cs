using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;

namespace Netgatewaysaver.Services.Routing.Snmp;

internal sealed class SnmpClient : ISnmpClient
{
    private readonly IPEndPoint _endpoint;
    private readonly SnmpCredentials _creds;
    private readonly VersionCode _versionCode;

    public SnmpClient(string host, SnmpCredentials creds)
    {
        if (string.IsNullOrWhiteSpace(host))
            throw new ArgumentException("Host invalido", nameof(host));

        var ip = Dns.GetHostAddresses(host).FirstOrDefault()
            ?? throw new InvalidOperationException($"Nao foi possivel resolver '{host}'");

        _endpoint = new IPEndPoint(ip, creds.Port);
        _creds = creds;
        _versionCode = creds.Version switch
        {
            SnmpVersion.V1 => VersionCode.V1,
            SnmpVersion.V2c => VersionCode.V2,
            SnmpVersion.V3 => VersionCode.V3,
            _ => VersionCode.V2
        };
    }

    public async Task<IReadOnlyList<Variable>> WalkAsync(string oid)
    {
        if (_creds.Version == SnmpVersion.V3)
            throw new NotSupportedException(
                "v3 nao implementado nesta wrapper. Adapte ISnmpClient para sua infra v3 existente.");

        using var cts = new CancellationTokenSource(_creds.TimeoutMs);
        var list = new List<Variable>();

        await Messenger.WalkAsync(
            _versionCode,
            _endpoint,
            new OctetString(_creds.Community),
            new ObjectIdentifier(oid),
            list,
            WalkMode.WithinSubtree).ConfigureAwait(false);

        return list;
    }

    public async Task<Variable?> GetAsync(string oid)
    {
        if (_creds.Version == SnmpVersion.V3)
            throw new NotSupportedException(
                "v3 nao implementado nesta wrapper. Adapte ISnmpClient para sua infra v3 existente.");

        using var cts = new CancellationTokenSource(_creds.TimeoutMs);
        var vars = new List<Variable> { new Variable(new ObjectIdentifier(oid)) };

        var result = await Messenger.GetAsync(
            _versionCode,
            _endpoint,
            new OctetString(_creds.Community),
            vars,
            cts.Token).ConfigureAwait(false);

        return result?.FirstOrDefault();
    }

    public void Dispose() { }
}
