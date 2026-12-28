using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.NetworkInformation;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorDeServicos : IDisposable
{
    private readonly HttpClient http = new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false, UseProxy = false, UseCookies = false, MaxConnectionsPerServer = 4,
        PooledConnectionLifetime = TimeSpan.FromMinutes(3)
    }) { MaxResponseContentBufferSize = 1048576 };
    private readonly QualidadeUdp qualidade=new();
    private readonly ColetorDeSistema sistema = new();
    private readonly AgrupadorSnmp snmp = new();
    private readonly NuvemAutenticada nuvem = new();
    private readonly ColetorModbus modbus = new();
    private readonly QualidadeRtp rtp = new();
    private readonly QualidadeRtcp rtcp = new();

    internal static string ConexaoSegura(string texto,bool exclusiva = false)
    {
        var cfg = new NpgsqlConnectionStringBuilder(texto) { Timeout = 5, CommandTimeout = 12, Pooling = !exclusiva,
            Multiplexing = false, KeepAlive = 10, IncludeErrorDetail = false, PersistSecurityInfo = false };
        if (string.IsNullOrWhiteSpace(cfg.Host) || cfg.Host is not ("127.0.0.1" or "::1") && cfg.SslMode != SslMode.VerifyFull)
            throw new InvalidDataException("Para conexão remota, use SSL Mode=VerifyFull.");
        return cfg.ConnectionString;
    }

    internal async Task<(double Valor,string Unidade)> MedirAsync(Medicao m,CancellationToken ct)
    {
        long inicio = Stopwatch.GetTimestamp();
        switch (m.Tipo)
        {
            case "tcp.estabelecidas": case "processo.memoria": case "processo.threads": case "linux.arquivos": case "linux.processos": case "arquivo.json": case "arquivo.idade": case "arquivo.tamanho": case "backup.idade": case "pasta.quantidade":
                return RecursosDoHost.Medir(m);
            case "azure.metrica": case "google.metrica": case "aws.gateway": case "prometheus": case "kubernetes.pod": case "kubernetes.reinicios": case "web.status": case "web.bytes": case "web.expressao": case "nuvem.json":
                return await MetricasDeApi.MedirAsync(http,m,ct);
            case "windows.eventos": case "windows.paginacao": case "windows.disco.fila": case "hyperv.cpu": case "hyperv.memoria":
                return await sistema.MedirAsync(m,ct);
            case "storage.discos": return await sistema.MedirAsync(m,ct);
            case "storage.virtuais": return await sistema.MedirAsync(m,ct);
            case "storage.pools": return await sistema.MedirAsync(m,ct);
            case "storage.volumes": return await sistema.MedirAsync(m,ct);
            case "hyperv.ligadas": return await sistema.MedirAsync(m,ct);
            case "hyperv.pausadas": return await sistema.MedirAsync(m,ct);
            case "hyperv.replica": return await sistema.MedirAsync(m,ct);
            case "hyperv.checkpoints": return await sistema.MedirAsync(m,ct);
            case "windows.iops": return await sistema.MedirAsync(m,ct);
            case "windows.leitura": return await sistema.MedirAsync(m,ct);
            case "windows.escrita": return await sistema.MedirAsync(m,ct);
            case "windows.smb": return await sistema.MedirAsync(m,ct);
            case "sqlserver.sessoes": return await sistema.MedirAsync(m,ct);
            case "sqlserver.esperas": return await sistema.MedirAsync(m,ct);
            case "mysql.sessoes": return await sistema.MedirAsync(m,ct);
            case "mysql.ativas": return await sistema.MedirAsync(m,ct);
            case "oracle.sessoes": return await sistema.MedirAsync(m,ct);
            case "oracle.ativas": return await sistema.MedirAsync(m,ct);
            case "odbc.tempo": return await sistema.MedirAsync(m,ct);
            case "oracle.tempo": return await sistema.MedirAsync(m,ct);
            case "linux.raid": return await sistema.MedirAsync(m,ct);
            case "vmware.cpu": return await InfraestruturaVirtual.LerAsync(http,m,ct);
            case "vmware.memoria": return await InfraestruturaVirtual.LerAsync(http,m,ct);
            case "vmware.datastore": return await InfraestruturaVirtual.LerAsync(http,m,ct);
            case "qos.perda": return await qualidade.MedirAsync(m,ct);
            case "qos.rtt": return await qualidade.MedirAsync(m,ct);
            case "qos.pico": return await qualidade.MedirAsync(m,ct);
            case "qos.jitter": return await qualidade.MedirAsync(m,ct);
            case "smtps": return await ServicosTls.LerAsync(m,ct);
            case "imaps": return await ServicosTls.LerAsync(m,ct);
            case "pop3s": return await ServicosTls.LerAsync(m,ct);
            case "kubernetes.node": return await MetricasDeApi.MedirAsync(http,m,ct);
            case "kubernetes.pendentes": return await MetricasDeApi.MedirAsync(http,m,ct);
            case "kubernetes.falhos": return await MetricasDeApi.MedirAsync(http,m,ct);
            case "kubernetes.jobs": return await MetricasDeApi.MedirAsync(http,m,ct);
            case "ssh.banner": return await ColetorDeProtocolos.SshAsync(m,ct);
            case "ftps.tls": return await ColetorDeProtocolos.FtpAsync(m,ct);
            case "ftps.login": return await ColetorDeProtocolos.FtpAsync(m,ct);
            case "mqtt.tls": return await ColetorDeProtocolos.MqttAsync(m,ct);
            case "mqtt.ping": return await ColetorDeProtocolos.MqttAsync(m,ct);
            case "dns.tcp": return await ColetorDeProtocolos.DnsAsync(m,ct);
            case "dns.registros": return await ColetorDeProtocolos.DnsAsync(m,ct);
            case "dns.ttl": return await ColetorDeProtocolos.DnsAsync(m,ct);
            case "web.transacao": return await ColetorDeProtocolos.TransacaoAsync(m,ct);
            case "ssh.linux.uptime": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.memoria": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.swap": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.carga": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.fila": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.processos": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.disco": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.inodes": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.servico": return await ColetorRemoto.LinuxAsync(m,ct);
            case "ssh.linux.cpu": return await ColetorRemoto.LinuxAsync(m,ct);
            case "cim.cpu": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.memoria": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.uptime": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.processos": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.disco": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.servico": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.filacpu": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.filadisco": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.disco.leitura": return await ColetorRemoto.WindowsAsync(m,ct);
            case "cim.disco.escrita": return await ColetorRemoto.WindowsAsync(m,ct);
            case "imaps.login": return await ServicosAutenticados.EmailAsync(m,ct);
            case "imaps.mensagens": return await ServicosAutenticados.EmailAsync(m,ct);
            case "imaps.naolidas": return await ServicosAutenticados.EmailAsync(m,ct);
            case "pop3s.login": return await ServicosAutenticados.EmailAsync(m,ct);
            case "pop3s.mensagens": return await ServicosAutenticados.EmailAsync(m,ct);
            case "pop3s.bytes": return await ServicosAutenticados.EmailAsync(m,ct);
            case "redis.tls": return await ServicosAutenticados.RedisAsync(m,ct);
            case "redis.chaves": return await ServicosAutenticados.RedisAsync(m,ct);
            case "ldaps.bind": return await ServicosAutenticados.LdapAsync(m,ct);
            case "ldaps.root": return await ServicosAutenticados.LdapAsync(m,ct);
            case "rabbit.prontas": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "rabbit.pendentes": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "rabbit.consumidores": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "elastic.saude": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "elastic.nos": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "elastic.shards": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "nats.conexoes": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "nats.subscricoes": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "nats.memoria": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "docker.containers": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "docker.parados": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "docker.imagens": return await MetricasDeAplicacao.LerAsync(http,m,ct);
            case "redfish.saude": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.energia": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.memoria": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.cpu": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.sensor": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.disco.capacidade": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.disco.falha": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "redfish.disco.vida": return await MetricasDeHardware.RedfishAsync(http,m,ct);
            case "proxmox.no.cpu": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.no.memoria": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.no.swap": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.no.raiz": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.no.uptime": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.vm.cpu": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.vm.estado": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.vm.memoria": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.vm.uptime": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "proxmox.storage": return await MetricasDeHardware.ProxmoxAsync(http,m,ct);
            case "azure.oauth": return await nuvem.MedirAsync(http,m,ct);
            case "google.oauth": return await nuvem.MedirAsync(http,m,ct);
            case "aws.cloudwatch": return await nuvem.MedirAsync(http,m,ct);
            case "modbus.leitura": return await modbus.MedirAsync(m,ct);
            case "ups.bateria.estado": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.bateria.segundos": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.autonomia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.bateria.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.bateria.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.bateria.corrente": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.bateria.temperatura": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.entrada.frequencia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.entrada.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.entrada.corrente": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.entrada.potencia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.saida.fonte": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.saida.frequencia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.saida.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.saida.corrente": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.saida.potencia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.saida.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "ups.alarmes": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "host.cpu.snmp": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "host.storage.percentual": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "host.storage.bytes": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "entity.sensor": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "snmp.texto": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "cisco.cpu.5min": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "huawei.cpu": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "huawei.memoria": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "juniper.cpu": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "juniper.temperatura": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "juniper.buffer": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "gutor.bateria.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "gutor.bateria.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "gutor.bateria.corrente": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "gutor.retificador.estado": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "gutor.retificador.corrente": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "gutor.entrada.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "email.transacao": return await TransacaoDeEmail.MedirAsync(m,ct);
            case "rtp.pacotes": return await rtp.MedirAsync(m,ct);
            case "rtp.perda": return await rtp.MedirAsync(m,ct);
            case "rtp.jitter": return await rtp.MedirAsync(m,ct);
            case "rtp.duplicados": return await rtp.MedirAsync(m,ct);
            case "rtp.mos": return await rtp.MedirAsync(m,ct);
            case "rtcp.perda": return await rtcp.MedirAsync(m,ct);
            case "rtcp.perdidos": return await rtcp.MedirAsync(m,ct);
            case "rtcp.jitter": return await rtcp.MedirAsync(m,ct);
            case "rtcp.dlsr": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.perda": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.descarte": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.rajada": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.intervalo": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.rtt": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.atrasoterminal": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.r": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.moslq": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.moscq": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.buffer": return await rtcp.MedirAsync(m,ct);
            case "rtcp.xr.buffermax": return await rtcp.MedirAsync(m,ct);
            case "mikrotik.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "mikrotik.temperatura": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "mikrotik.cpu.temperatura": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "mikrotik.placa.temperatura": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "mikrotik.fan1": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "mikrotik.fan2": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "apc.bateria.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "apc.bateria.temperatura": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "apc.bateria.autonomia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "apc.bateria.substituicao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "apc.entrada.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "apc.saida.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "eaton.bateria.autonomia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "eaton.bateria.tensao": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "eaton.bateria.corrente": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "eaton.bateria.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "eaton.saida.carga": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "eaton.entrada.frequencia": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "cisco.entity.sensor": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "mikrotik.gauge": return await ColetorPadronizado.MedirAsync(snmp,m,ct);
            case "docker.estado": return await InfraLocal.DockerAsync(m.Alvo,ct);
            case "ntp": return await InfraLocal.NtpAsync(m,ct);
            case "windows.fila": case "windows.processos": case "linux.carga": case "linux.swap": case "linux.temperatura":
            case "cpu": case "memoria": case "disco": case "uptime": case "interface.rx":
            case "interface.tx": case "processo": case "servico.windows": case "hyperv":
                return await sistema.MedirAsync(m,ct);
            case "tcp":
                using (var tcp = new TcpClient()) await tcp.ConnectAsync(m.Alvo,m.Porta!.Value,ct);
                break;
            case "dns":
                if ((await Dns.GetHostAddressesAsync(m.Alvo,ct)).Length == 0) throw new IOException();
                break;
            case "ping": case "perda": case "jitter": return await IcmpAsync(m,ct);
            case "certificado":
                using (var tcp = new TcpClient())
                {
                    await tcp.ConnectAsync(m.Alvo,m.Porta ?? 443,ct);
                    using var ssl = new SslStream(tcp.GetStream());
                    await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = m.Alvo },ct);
                    if (ssl.RemoteCertificate is not X509Certificate2 cert) throw new IOException();
                    return ((cert.NotAfter.ToUniversalTime()-DateTime.UtcNow).TotalDays,"dias");
                }
            case "postgres.replicas":
            case "postgres.atraso":
            case "postgres.recuperacao":
            case "postgres.slots":
            case "postgres.ativas": case "postgres.ociosas": case "postgres.deadlocks": case "postgres.rollback": case "postgres.temporarios": case "postgres.transacao":
            case "postgres.conexoes": case "postgres.tamanho": case "postgres.bloqueios": case "postgresql":
                await using (var conexao = new NpgsqlConnection(ConexaoSegura(m.Credencial(),true)))
                {
                    await conexao.OpenAsync(ct);
                    string sql=m.Tipo switch {
                        "postgres.replicas"=>"SELECT count(*) FROM pg_stat_replication WHERE state='streaming'",
                        "postgres.atraso"=>"SELECT max(pg_wal_lsn_diff(pg_current_wal_lsn(),replay_lsn))::bigint FROM pg_stat_replication WHERE replay_lsn IS NOT NULL",
                        "postgres.recuperacao"=>"SELECT pg_is_in_recovery()::integer::bigint",
                        "postgres.slots"=>"SELECT count(*) FROM pg_replication_slots WHERE NOT active",
                        "postgres.ativas"=>"SELECT count(*) FROM pg_stat_activity WHERE datname=current_database() AND pid<>pg_backend_pid() AND state='active'",
                        "postgres.ociosas"=>"SELECT count(*) FROM pg_stat_activity WHERE datname=current_database() AND state LIKE 'idle in transaction%'",
                        "postgres.deadlocks"=>"SELECT deadlocks FROM pg_stat_database WHERE datname=current_database()",
                        "postgres.rollback"=>"SELECT xact_rollback FROM pg_stat_database WHERE datname=current_database()",
                        "postgres.temporarios"=>"SELECT temp_bytes FROM pg_stat_database WHERE datname=current_database()",
                        "postgres.transacao"=>"SELECT coalesce(extract(epoch from now()-min(xact_start))::bigint,0) FROM pg_stat_activity WHERE datname=current_database() AND pid<>pg_backend_pid()",
                        "postgres.conexoes"=>"SELECT count(*) FROM pg_stat_activity WHERE datname=current_database() AND backend_type='client backend' AND pid<>pg_backend_pid()",
                        "postgres.bloqueios"=>"SELECT count(*) FROM pg_locks l JOIN pg_stat_activity a USING(pid) WHERE NOT l.granted AND a.datname=current_database()",
                        "postgres.tamanho"=>"SELECT pg_database_size(current_database())",
                        _=>"SELECT 1"
                    };
                    await using var cmd = new NpgsqlCommand(sql,conexao);
                    if (m.Tipo!="postgresql")
                    {
                        long n=(long)(await cmd.ExecuteScalarAsync(ct) ?? throw new InvalidDataException());
                        return m.Tipo switch {
                            "postgres.tamanho"=>(n/1048576d,"MiB"),
                            "postgres.atraso" or "postgres.temporarios"=>((double)n,"bytes"),
                            "postgres.transacao"=>((double)n,"s"),
                            _=>((double)n,"itens")
                        };
                    }
                    if (await cmd.ExecuteScalarAsync(ct) is not 1) throw new IOException();
                }
                break;
            case "kubernetes.replicas": case "web.conteudo": case "https": case "vmware":
                var destino = m.Tipo == "vmware" ? new UriBuilder("https",m.Alvo,m.Porta ?? 443,"/api/vcenter/vm/"+m.Campo+"/power").Uri
                    : new Uri(m.Alvo,UriKind.Absolute);
                using (var req = new HttpRequestMessage(m.Tipo == "https" ? HttpMethod.Head : HttpMethod.Get,destino))
                {
                    if (m.Tipo == "vmware") req.Headers.Add("vmware-api-session-id",m.Credencial());
                    else if (m.Segredo.Length > 0) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer",m.Credencial());
                    using var res = await http.SendAsync(req,ct);
                    res.EnsureSuccessStatusCode();
                    if (m.Tipo == "https") break;
                    if (m.Tipo=="web.conteudo") return ((await res.Content.ReadAsStringAsync(ct)).Contains(m.Campo,StringComparison.Ordinal)?1:0,"presente");
                    using var doc = JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
                    var v = doc.RootElement;
                    if (m.Tipo=="kubernetes.replicas")
                    {
                        if (v.GetProperty("kind").GetString() is not ("Deployment" or "StatefulSet" or "ReplicaSet")) throw new InvalidDataException();
                        return (v.GetProperty("status").TryGetProperty("readyReplicas",out var prontas)?prontas.GetInt32():0,"réplicas");
                    }
                    if (m.Tipo == "vmware") return (v.GetProperty("state").GetString() switch
                    {
                        "POWERED_ON" => 1, "POWERED_OFF" or "SUSPENDED" => 0, _ => throw new InvalidDataException()
                    },"ativo");
                    throw new InvalidDataException();
                }
            case "sip": await ConsultarSipAsync(m,ct); break;
            case "snmp.v1": case "snmp.v2c": case "snmp.v3":
                var d = m.Tipo=="snmp.v3"?new DispositivoInventariado { SnmpVersion = 3, SnmpV3UserName = m.Credencial("_USUARIO"),
                    SnmpV3AuthenticationPassword = m.Credencial("_AUTH"), SnmpV3PrivacyPassword = m.Credencial("_PRIV") } :
                    new DispositivoInventariado{SnmpVersion=m.Tipo=="snmp.v1"?0:1,Community=m.Credencial()};
                var valor = await snmp.ConsultarAsync(new IPEndPoint(IPAddress.Parse(m.Alvo),m.Porta??161),d,m.Campo,ct)??throw new InvalidDataException();
                return (valor.Kind switch
                {
                    TipoSnmp.Integer => (double)valor.Signed,
                    TipoSnmp.Gauge or TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.TimeTicks => valor.Unsigned,
                    _ => throw new InvalidDataException()
                },m.Unidade);
            default: throw new InvalidDataException();
        }
        return (Stopwatch.GetElapsedTime(inicio).TotalMilliseconds,"ms");
    }
    private static async Task<(double,string)> IcmpAsync(Medicao m,CancellationToken ct)
    {
        var ip = (await Dns.GetHostAddressesAsync(m.Alvo,ct)).First();
        using var ping = new Ping();
        List<double> tempos = [];
        int n = m.Tipo == "ping" ? 1 : 5;
        for (int i = 0; i < n; i++)
        {
            if (i > 0) await Task.Delay(120,ct);
            var resposta = await ping.SendPingAsync(ip,TimeSpan.FromSeconds(1),cancellationToken:ct);
            if (resposta.Status == IPStatus.Success) tempos.Add(resposta.RoundtripTime);
        }
        if (m.Tipo == "perda") return (100d*(n-tempos.Count)/n,"%");
        if (m.Tipo == "jitter" && tempos.Count < 2) throw new InvalidDataException();
        if (tempos.Count == 0) throw new TimeoutException();
        return (m.Tipo == "ping" ? tempos[0] : tempos.Zip(tempos.Skip(1),(a,b) => Math.Abs(b-a)).Average(),"ms");
    }
    private static async Task ConsultarSipAsync(Medicao m,CancellationToken ct)
    {
        var ip = (await Dns.GetHostAddressesAsync(m.Alvo,ct)).First();
        using var udp = new UdpClient(ip.AddressFamily);
        var destino = new IPEndPoint(ip,m.Porta ?? 5060);
        udp.Connect(destino);
        var local = udp.Client.LocalEndPoint!;
        string id = Guid.NewGuid().ToString("N");
        string cabecalho = $"OPTIONS sip:{destino} SIP/2.0\r\nVia: SIP/2.0/UDP {local};branch=z9hG4bK{id};rport\r\n" +
            $"Max-Forwards: 0\r\nFrom: <sip:noc@{local}>;tag={id}\r\nTo: <sip:{destino}>\r\nCall-ID: {id}\r\nCSeq: 1 OPTIONS\r\nContent-Length: 0\r\n\r\n";
        await udp.SendAsync(Encoding.ASCII.GetBytes(cabecalho),ct);
        var resposta = Encoding.ASCII.GetString((await udp.ReceiveAsync(ct)).Buffer).Split("\r\n");
        if (!resposta[0].StartsWith("SIP/2.0 200 ",StringComparison.Ordinal) ||
            !resposta.Any(l => l.Equals("Call-ID: "+id,StringComparison.OrdinalIgnoreCase))) throw new IOException();
    }
    public void Dispose(){snmp.Dispose();http.Dispose();}
}
