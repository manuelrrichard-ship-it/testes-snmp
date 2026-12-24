using System.Net;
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
    AlgoritmoDeAutenticacaoSnmpV3 Authentication = AlgoritmoDeAutenticacaoSnmpV3.Sha256);

public sealed class ClienteSnmpV3
{
    private const int TimeoutMilliseconds = 2500;
    private const int MaxGetVariables = 64;
    private const int DefaultMaxWalkItems = 4000;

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
                new OctetString(credentials.UserName),
                new OctetString(credentials.ContextName ?? string.Empty),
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
                    new OctetString(credentials.UserName),
                    new OctetString(credentials.ContextName ?? string.Empty),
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
        if (string.IsNullOrWhiteSpace(credentials.UserName) || credentials.UserName.Length > 32)
            throw new ExcecaoSnmp("Usuário SNMPv3 inválido (1 a 32 caracteres).");
        if (string.IsNullOrEmpty(credentials.AuthenticationPassword) || credentials.AuthenticationPassword.Length < 8
            || string.IsNullOrEmpty(credentials.PrivacyPassword) || credentials.PrivacyPassword.Length < 8)
            throw new ExcecaoSnmp("As senhas de autenticação e privacidade SNMPv3 devem ter ao menos 8 caracteres.");
        if (string.Equals(credentials.AuthenticationPassword, credentials.PrivacyPassword, StringComparison.Ordinal))
            throw new ExcecaoSnmp("Use senhas diferentes para autenticação e privacidade SNMPv3.");
        if ((credentials.ContextName?.Length ?? 0) > 32) throw new ExcecaoSnmp("Contexto SNMPv3 excede 32 caracteres.");
        if (timeoutMs is < 250 or > 30000) throw new ExcecaoSnmp("Timeout SNMPv3 fora do intervalo permitido.");
    }

    private static IAuthenticationProvider CriarProvedorDeAutenticacao(CredenciaisSnmpV3 credentials) =>
        credentials.Authentication switch
        {
            AlgoritmoDeAutenticacaoSnmpV3.Sha256 => new SHA256AuthenticationProvider(new OctetString(credentials.AuthenticationPassword)),
            AlgoritmoDeAutenticacaoSnmpV3.Sha384 => new SHA384AuthenticationProvider(new OctetString(credentials.AuthenticationPassword)),
            AlgoritmoDeAutenticacaoSnmpV3.Sha512 => new SHA512AuthenticationProvider(new OctetString(credentials.AuthenticationPassword)),
            _ => throw new ExcecaoSnmp("Algoritmo de autenticação SNMPv3 não suportado.")
        };

    private static IPrivacyProvider CriarProvedorDePrivacidade(CredenciaisSnmpV3 credentials)
    {
        if (!AESPrivacyProviderBase.IsSupported)
            throw new ExcecaoSnmp("AES não está disponível neste ambiente.");
        var authentication = CriarProvedorDeAutenticacao(credentials);
        return new AESPrivacyProvider(new OctetString(credentials.PrivacyPassword), authentication);
    }

    private static ValorSnmp ConverterValor(ISnmpData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string texto = data.ToString();
        return data.TypeCode switch
        {
            SnmpType.Integer32 => new ValorSnmp(TipoSnmp.Integer,
                Signed: long.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long inteiro) ? inteiro : 0),
            SnmpType.Counter32 => new ValorSnmp(TipoSnmp.Counter32,
                Unsigned: ulong.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ulong contador32) ? contador32 : 0),
            SnmpType.Gauge32 => new ValorSnmp(TipoSnmp.Gauge,
                Unsigned: ulong.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ulong gauge) ? gauge : 0),
            SnmpType.TimeTicks => new ValorSnmp(TipoSnmp.TimeTicks,
                Unsigned: ulong.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ulong ticks) ? ticks : 0),
            SnmpType.Counter64 => new ValorSnmp(TipoSnmp.Counter64,
                Unsigned: ulong.TryParse(texto, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out ulong contador64) ? contador64 : 0),
            SnmpType.OctetString => new ValorSnmp(TipoSnmp.OctetString, Bytes: ((OctetString)data).GetRaw()),
            SnmpType.ObjectIdentifier => new ValorSnmp(TipoSnmp.ObjectId, Oid: texto),
            SnmpType.IPAddress => new ValorSnmp(TipoSnmp.IpAddress, Bytes: System.Net.IPAddress.Parse(texto).GetAddressBytes()),
            SnmpType.Null => new ValorSnmp(TipoSnmp.Null),
            SnmpType.NoSuchObject => new ValorSnmp(TipoSnmp.NoSuchObject),
            SnmpType.NoSuchInstance => new ValorSnmp(TipoSnmp.NoSuchInstance),
            SnmpType.EndOfMibView => new ValorSnmp(TipoSnmp.EndOfMibView),
            _ => new ValorSnmp(TipoSnmp.Other, Bytes: System.Text.Encoding.UTF8.GetBytes(texto))
        };
    }
}
