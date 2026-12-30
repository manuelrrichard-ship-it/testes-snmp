using System.Net;
using System.Text;
using System.Diagnostics;
using Lextm.SharpSnmpLib;
using Lextm.SharpSnmpLib.Messaging;
using Lextm.SharpSnmpLib.Security;

namespace Netgatewaysaver.Services;

public enum AlgoritmoDeAutenticacaoSnmpV3
{
    Sha256,
    Sha384,
    Sha512
}

public sealed record CredenciaisSnmpV3(
    string UserName,
    string AuthenticationPassword,
    string PrivacyPassword,
    string ContextName = "",
    AlgoritmoDeAutenticacaoSnmpV3 Authentication = AlgoritmoDeAutenticacaoSnmpV3.Sha256)
{
    public override string ToString() => "SNMPv3 [protegido]";
}

public sealed class ClienteSnmpV3
{
    private const int TimeoutMilliseconds = 2500;
    private const int MaxGetVariables = 64;
    private const int DefaultMaxWalkItems = 4000;

    public async Task<SincronizacaoDeEngineSnmpV3> ObterSincronizacaoDeEngineAsync(
        IPEndPoint endpoint,
        CredenciaisSnmpV3 credentials,
        CancellationToken cancellationToken = default)
    {
        Validar(credentials, TimeoutMilliseconds);
        ArgumentNullException.ThrowIfNull(endpoint);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeoutMilliseconds * 2);
        try
        {
            ISnmpMessage report = await DescobrirEngineAsync(endpoint, timeout.Token).ConfigureAwait(false);
            var request = new GetRequestMessage(
                VersionCode.V3,
                Messenger.NextMessageId,
                Messenger.NextRequestId,
                new OctetString(credentials.UserName, Encoding.ASCII),
                new OctetString(credentials.ContextName ?? string.Empty, Encoding.ASCII),
                [new Variable(new ObjectIdentifier("1.3.6.1.2.1.1.3.0"))],
                CriarProvedorDePrivacidade(credentials),
                Messenger.MaxMessageSize,
                report);
            ISnmpMessage response = await request.GetResponseAsync(endpoint, timeout.Token).ConfigureAwait(false);
            _ = LerVariaveisDaResposta(response);
            if (response.Parameters.IsInvalid || response.Parameters.EngineId is null)
                throw new ExcecaoSnmp("O agente não forneceu parâmetros USM válidos para sincronização de timeliness.");
            int boots = response.Parameters.EngineBoots?.ToInt32() ?? -1;
            int tempo = response.Parameters.EngineTime?.ToInt32() ?? -1;
            if (boots < 0 || boots == int.MaxValue || tempo < 0)
                throw new ExcecaoSnmp("O agente não forneceu parâmetros USM válidos para sincronização de timeliness.");
            return new SincronizacaoDeEngineSnmpV3(Convert.ToHexString(response.Parameters.EngineId.GetRaw()),
                boots, tempo, DateTimeOffset.UtcNow, Stopwatch.GetTimestamp());
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ExcecaoSnmp("Tempo esgotado durante a sincronização autenticada do Engine ID SNMPv3.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcecaoSnmp)
        {
            throw new ExcecaoSnmp($"Falha na sincronização do Engine ID SNMPv3: {ex.GetBaseException().Message}");
        }
    }

    public async Task<IReadOnlyList<VariavelSnmp>> ConsultarAsync(
        IPEndPoint endpoint,
        CredenciaisSnmpV3 credentials,
        IEnumerable<string> oids,
        CancellationToken cancellationToken,
        int timeoutMs = TimeoutMilliseconds)
    {
        Validar(credentials, timeoutMs);
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(oids);

        var requested = oids.Select(x => new Variable(new ObjectIdentifier(x))).ToList();
        if (requested.Count is < 1 or > MaxGetVariables)
            throw new ExcecaoSnmp($"GET SNMPv3 aceita de 1 a {MaxGetVariables} OIDs por requisição.");

        var privacy = CriarProvedorDePrivacidade(credentials);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Math.Max(timeoutMs * 2, 5000));
        try
        {
            ISnmpMessage report = await DescobrirEngineAsync(endpoint, timeout.Token).ConfigureAwait(false);
            var request = new GetRequestMessage(
                VersionCode.V3,
                Messenger.NextMessageId,
                Messenger.NextRequestId,
                new OctetString(credentials.UserName, Encoding.ASCII),
                new OctetString(credentials.ContextName ?? string.Empty, Encoding.ASCII),
                requested,
                privacy,
                Messenger.MaxMessageSize,
                report);

            ISnmpMessage response = await request.GetResponseAsync(endpoint, timeout.Token).ConfigureAwait(false);
            var variables = LerVariaveisDaResposta(response);
            return variables.Select(v => new VariavelSnmp(v.Id.ToString(), ConverterValor(v.Data))).ToArray();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ExcecaoSnmp($"Tempo esgotado durante GET SNMPv3 ({timeoutMs} ms por operação).");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcecaoSnmp)
        {
            throw new ExcecaoSnmp($"Falha no GET SNMPv3: {ex.GetBaseException().Message}");
        }
    }

    public async Task<List<VariavelSnmp>> PercorrerAsync(
        IPEndPoint endpoint,
        CredenciaisSnmpV3 credentials,
        string rootOid,
        CancellationToken cancellationToken,
        int maxItems = DefaultMaxWalkItems)
    {
        Validar(credentials, TimeoutMilliseconds);
        ArgumentNullException.ThrowIfNull(endpoint);
        if (string.IsNullOrWhiteSpace(rootOid)) throw new ExcecaoSnmp("OID raiz inválido.");
        if (maxItems is < 1 or > 10000) throw new ExcecaoSnmp("O limite de WALK deve estar entre 1 e 10.000 itens.");

        var privacy = CriarProvedorDePrivacidade(credentials);
        var result = new List<VariavelSnmp>(Math.Min(maxItems, 512));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Math.Clamp(TimeoutMilliseconds * Math.Min(maxItems, 24), 15000, 60000));

        try
        {
            ISnmpMessage report = await DescobrirEngineAsync(endpoint, timeout.Token).ConfigureAwait(false);
            string cursor = rootOid;

            while (result.Count < maxItems)
            {
                timeout.Token.ThrowIfCancellationRequested();
                int repetitions = Math.Min(10, maxItems - result.Count);
                var request = new GetBulkRequestMessage(
                    VersionCode.V3,
                    Messenger.NextMessageId,
                    Messenger.NextRequestId,
                    new OctetString(credentials.UserName, Encoding.ASCII),
                    new OctetString(credentials.ContextName ?? string.Empty, Encoding.ASCII),
                    0,
                    repetitions,
                    [new Variable(new ObjectIdentifier(cursor))],
                    privacy,
                    Messenger.MaxMessageSize,
                    report);

                ISnmpMessage response = await request.GetResponseAsync(endpoint, timeout.Token).ConfigureAwait(false);
                var variables = LerVariaveisDaResposta(response);
                if (variables.Count == 0) break;

                bool terminou = false;
                string ultimoOid = cursor;
                foreach (var variable in variables)
                {
                    string oid = variable.Id.ToString();
                    if (variable.Data.TypeCode == SnmpType.EndOfMibView || !PertenceAoSubtree(oid, rootOid))
                    {
                        terminou = true;
                        break;
                    }

                    if (ClienteSnmp.CompararOids(oid, ultimoOid) <= 0)
                        throw new ExcecaoSnmp("O agente SNMPv3 retornou OIDs fora de ordem ou repetidos.");

                    result.Add(new VariavelSnmp(oid, ConverterValor(variable.Data)));
                    ultimoOid = oid;
                    if (result.Count >= maxItems)
                    {
                        terminou = true;
                        break;
                    }
                }

                if (terminou || ultimoOid == cursor) break;
                cursor = ultimoOid;
                report = response;
            }

            return result;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ExcecaoSnmp("Tempo esgotado durante WALK SNMPv3.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not ExcecaoSnmp)
        {
            throw new ExcecaoSnmp($"Falha no WALK SNMPv3: {ex.GetBaseException().Message}");
        }
    }

    private static async Task<ISnmpMessage> DescobrirEngineAsync(IPEndPoint endpoint, CancellationToken ct)
    {
        var discovery = new Discovery(Messenger.NextMessageId, Messenger.NextRequestId, Messenger.MaxMessageSize);
        return await discovery.GetResponseAsync(endpoint, ct).ConfigureAwait(false);
    }

    private static IList<Variable> LerVariaveisDaResposta(ISnmpMessage response)
    {
        if (response is ReportMessage)
            throw new ExcecaoSnmp("O agente retornou uma mensagem REPORT SNMPv3. Verifique usuário USM, Engine ID, relógio e algoritmos.");

        if (response.Version != VersionCode.V3 || response.Parameters.IsInvalid ||
            (response.Header.SecurityLevel & (Levels.Authentication | Levels.Privacy)) != (Levels.Authentication | Levels.Privacy))
            throw new ExcecaoSnmp("Resposta sem autenticação e privacidade válidas.");
        var pdu = response.Pdu();
        int status = pdu.ErrorStatus.ToInt32();
        if (status != 0)
            throw new ExcecaoSnmp($"Erro SNMPv3 {status} no índice {pdu.ErrorIndex.ToInt32()}.");
        return pdu.Variables;
    }

    private static bool PertenceAoSubtree(string oid, string raiz) =>
        oid.Equals(raiz, StringComparison.Ordinal) || oid.StartsWith(raiz + ".", StringComparison.Ordinal);

    private static void Validar(CredenciaisSnmpV3 credentials, int timeoutMs)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (string.IsNullOrWhiteSpace(credentials.UserName) || credentials.UserName.Length > 32
            || credentials.UserName.Any(c => c is < '!' or > '~'))
            throw new ExcecaoSnmp("Usuário SNMPv3 deve conter de 1 a 32 caracteres ASCII imprimíveis, sem espaços.");
        if (string.IsNullOrEmpty(credentials.AuthenticationPassword) || credentials.AuthenticationPassword.Length < 8
            || credentials.AuthenticationPassword.Length > 128 || credentials.AuthenticationPassword.Any(c => c is < ' ' or > '~')
            || string.IsNullOrEmpty(credentials.PrivacyPassword) || credentials.PrivacyPassword.Length < 8
            || credentials.PrivacyPassword.Length > 128 || credentials.PrivacyPassword.Any(c => c is < ' ' or > '~'))
            throw new ExcecaoSnmp("As senhas de autenticação e privacidade SNMPv3 devem ter ao menos 8 caracteres.");
        if (string.Equals(credentials.AuthenticationPassword, credentials.PrivacyPassword, StringComparison.Ordinal))
            throw new ExcecaoSnmp("Use senhas diferentes para autenticação e privacidade SNMPv3.");
        if ((credentials.ContextName?.Length ?? 0) > 32 || credentials.ContextName?.Any(c => c is < ' ' or > '~') == true)
            throw new ExcecaoSnmp("Contexto SNMPv3 deve conter no máximo 32 caracteres ASCII imprimíveis.");
        if (timeoutMs is < 250 or > 30000) throw new ExcecaoSnmp("Timeout SNMPv3 fora do intervalo permitido.");
    }

    private static IAuthenticationProvider CriarProvedorDeAutenticacao(CredenciaisSnmpV3 credentials) =>
        credentials.Authentication switch
        {
            AlgoritmoDeAutenticacaoSnmpV3.Sha256 => new SHA256AuthenticationProvider(new OctetString(credentials.AuthenticationPassword, Encoding.ASCII)),
            AlgoritmoDeAutenticacaoSnmpV3.Sha384 => new SHA384AuthenticationProvider(new OctetString(credentials.AuthenticationPassword, Encoding.ASCII)),
            AlgoritmoDeAutenticacaoSnmpV3.Sha512 => new SHA512AuthenticationProvider(new OctetString(credentials.AuthenticationPassword, Encoding.ASCII)),
            _ => throw new ExcecaoSnmp("Algoritmo de autenticação SNMPv3 não suportado.")
        };

    private static IPrivacyProvider CriarProvedorDePrivacidade(CredenciaisSnmpV3 credentials)
    {
        if (!AESPrivacyProviderBase.IsSupported)
            throw new ExcecaoSnmp("AES não está disponível neste ambiente.");
        var authentication = CriarProvedorDeAutenticacao(credentials);
        return new AESPrivacyProvider(new OctetString(credentials.PrivacyPassword, Encoding.ASCII), authentication);
    }

    private static ValorSnmp ConverterValor(ISnmpData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.TypeCode == SnmpType.OctetString)
            return new ValorSnmp(TipoSnmp.OctetString, Bytes: ((OctetString)data).GetRaw());
        string texto = data.ToString();
        return data.TypeCode switch
        {
            SnmpType.Integer32 => new ValorSnmp(TipoSnmp.Integer, Signed: ((Integer32)data).ToInt32()),
            SnmpType.Counter32 => new ValorSnmp(TipoSnmp.Counter32, Unsigned: ((Counter32)data).ToUInt32()),
            SnmpType.Gauge32 or SnmpType.Unsigned32 => new ValorSnmp(TipoSnmp.Gauge, Unsigned: ((Gauge32)data).ToUInt32()),
            SnmpType.TimeTicks => new ValorSnmp(TipoSnmp.TimeTicks, Unsigned: ((TimeTicks)data).ToUInt32()),
            SnmpType.Counter64 => new ValorSnmp(TipoSnmp.Counter64, Unsigned: ((Counter64)data).ToUInt64()),
            SnmpType.Opaque => new ValorSnmp(TipoSnmp.Opaque, Bytes: data.ToBytes()),
            SnmpType.ObjectIdentifier => new ValorSnmp(TipoSnmp.ObjectId, Oid: texto),
            SnmpType.IPAddress => new ValorSnmp(TipoSnmp.IpAddress, Bytes: System.Net.IPAddress.Parse(texto).GetAddressBytes()),
            SnmpType.Null => new ValorSnmp(TipoSnmp.Null),
            SnmpType.NoSuchObject => new ValorSnmp(TipoSnmp.NoSuchObject),
            SnmpType.NoSuchInstance => new ValorSnmp(TipoSnmp.NoSuchInstance),
            SnmpType.EndOfMibView => new ValorSnmp(TipoSnmp.EndOfMibView),
            _ => new ValorSnmp(TipoSnmp.Other, Bytes: data.ToBytes())
        };
    }
}

public sealed record SincronizacaoDeEngineSnmpV3(string EngineIdHex, int EngineBoots, int EngineTime, DateTimeOffset SincronizadoEmUtc, long MarcaMonotonica);
