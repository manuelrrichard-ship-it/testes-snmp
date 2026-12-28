using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Netgatewaysaver.PostgreSql;

namespace Netgatewaysaver.Sonda;

internal sealed record Medicao(string Id,string Tipo,string Alvo = "",int? Porta = null,string Campo = "",
    string Segredo = "",string? Depende = null,double? Min = null,double? Max = null,double Fator = 1,string Unidade = "")
{
    public string Credencial(string sufixo = "") => Environment.GetEnvironmentVariable(Segredo+sufixo) is { Length: > 0 } v ?
        v : throw new InvalidDataException("Falta a credencial da medição.");

    private static bool IpPrivado(IPAddress ip)=>!ip.IsIPv4MappedToIPv6 && (IPAddress.IsLoopback(ip) ||
        ip.IsIPv6UniqueLocal || ip.GetAddressBytes() is [10,_,_,_] or [192,168,_,_] or [172,>=16 and <=31,_,_]);
    public void Validar()
    {
        if (Id is null || !Regex.IsMatch(Id,@"\A[a-zA-Z0-9._-]{1,96}\z") || Alvo is null || Campo is null || Segredo is null ||
            Unidade is null || Unidade.Length > 24 || Campo.Length > 256 || Alvo.Length > 1024 || Alvo.Any(char.IsControl) ||
            Campo.Any(char.IsControl) || Porta is < 1 or > 65535 || Min > Max || !double.IsFinite(Fator) || Fator == 0 ||
            Math.Abs(Fator) > 1e12 || Segredo.Length > 0 && !Regex.IsMatch(Segredo,@"\ANGS_CRED_[A-Z0-9_]{1,64}\z"))
            throw new InvalidDataException("Medição inválida.");
        bool host = Uri.CheckHostName(Alvo) != UriHostNameType.Unknown && !Alvo.Any(char.IsWhiteSpace);
        bool ok = Tipo switch
        {
            "processo" or "servico.windows" or "hyperv" or "disco" or "interface.rx" or "interface.tx" => Alvo.Length > 0,
            "cpu" or "memoria" or "uptime" => true,
            "tcp" => host && Porta != null,
            "dns" or "ping" or "jitter" or "perda" or "certificado" or "sip" => host,
            "linux.arquivos" or "linux.processos" or "tcp.estabelecidas" or "windows.paginacao" or "windows.disco.fila" => true,
            "windows.eventos" => Alvo is "System" or "Application",
            "hyperv.cpu" or "hyperv.memoria" or "processo.threads" or "processo.memoria" => Alvo.Length>0,
            "arquivo.json" or "arquivo.idade" or "arquivo.tamanho" or "backup.idade" or "pasta.quantidade" =>
                Alvo.Length>0 && !Alvo.Contains('\\') && !Alvo.Contains(':') && Alvo.Split('/').All(x=>x is not ("" or "." or "..") && x==x.Trim() && !x.EndsWith('.'))
                && (Tipo is not ("backup.idade" or "arquivo.json") || Campo.Length>0),
            "externo.push" => int.TryParse(Campo,out var idade) && idade is >=15 and <=86400,
            "storage.discos" => true,
            "storage.virtuais" => true,
            "storage.pools" => true,
            "storage.volumes" => true,
            "hyperv.ligadas" => true,
            "hyperv.pausadas" => true,
            "hyperv.replica" => true,
            "hyperv.checkpoints" => Alvo.Length>0,
            "windows.iops" => true,
            "windows.leitura" => true,
            "windows.escrita" => true,
            "windows.smb" => true,
            "sqlserver.sessoes" => Segredo.Length>0,
            "sqlserver.esperas" => Segredo.Length>0,
            "mysql.sessoes" => Segredo.Length>0,
            "mysql.ativas" => Segredo.Length>0,
            "oracle.sessoes" => Segredo.Length>0,
            "oracle.ativas" => Segredo.Length>0,
            "odbc.tempo" => Segredo.Length>0,
            "oracle.tempo" => Segredo.Length>0,
            "linux.raid" => Regex.IsMatch(Alvo,@"\Amd[0-9]{1,6}\z"),
            "vmware.cpu" => host && Regex.IsMatch(Campo,@"\Avm-[0-9]{1,12}\z") && Segredo.Length>0,
            "vmware.memoria" => host && Regex.IsMatch(Campo,@"\Avm-[0-9]{1,12}\z") && Segredo.Length>0,
            "vmware.datastore" => host && Regex.IsMatch(Campo,@"\Adatastore-[0-9]{1,12}\z") && Segredo.Length>0,
            "qos.perda" => Porta is >=1024 && Segredo.Length>0 && IPAddress.TryParse(Alvo,out var ipperda) && IpPrivado(ipperda),
            "qos.rtt" => Porta is >=1024 && Segredo.Length>0 && IPAddress.TryParse(Alvo,out var iprtt) && IpPrivado(iprtt),
            "qos.pico" => Porta is >=1024 && Segredo.Length>0 && IPAddress.TryParse(Alvo,out var ippico) && IpPrivado(ippico),
            "qos.jitter" => Porta is >=1024 && Segredo.Length>0 && IPAddress.TryParse(Alvo,out var ipjitter) && IpPrivado(ipjitter),
            "smtps" => host && Porta!=null,
            "imaps" => host && Porta!=null,
            "pop3s" => host && Porta!=null,
            "kubernetes.node" => Uri.TryCreate(Alvo,UriKind.Absolute,out var urinode) && urinode.Scheme=="https" && urinode.UserInfo.Length==0 && urinode.Fragment.Length==0,
            "kubernetes.pendentes" => Uri.TryCreate(Alvo,UriKind.Absolute,out var uripendentes) && uripendentes.Scheme=="https" && uripendentes.UserInfo.Length==0 && uripendentes.Fragment.Length==0,
            "kubernetes.falhos" => Uri.TryCreate(Alvo,UriKind.Absolute,out var urifalhos) && urifalhos.Scheme=="https" && urifalhos.UserInfo.Length==0 && urifalhos.Fragment.Length==0,
            "kubernetes.jobs" => Uri.TryCreate(Alvo,UriKind.Absolute,out var urijobs) && urijobs.Scheme=="https" && urijobs.UserInfo.Length==0 && urijobs.Fragment.Length==0,
            "ssh.banner" => host && Porta!=null,
            "ftps.tls" => host && Porta!=null,
            "ftps.login" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "mqtt.tls" => host && Porta!=null && (Segredo.Length==0 && Campo.Length==0 || Segredo.Length>0 && Campo.Length>0),
            "mqtt.ping" => host && Porta!=null && (Segredo.Length==0 && Campo.Length==0 || Segredo.Length>0 && Campo.Length>0),
            "dns.tcp" => host && Porta!=null && Campo.Split('|').Length==2,
            "dns.registros" => host && Porta!=null && Campo.Split('|').Length==2,
            "dns.ttl" => host && Porta!=null && Campo.Split('|').Length==2,
            "web.transacao" => Uri.TryCreate(Alvo,UriKind.Absolute,out var transacao) && transacao.Scheme=="https" && transacao.UserInfo=="" && transacao.Fragment=="" && Campo.Split('|').Length is >=2 and <=5,
            "ssh.linux.uptime" => host && Porta!=null && Segredo.Length>0,
            "ssh.linux.memoria" => host && Porta!=null && Segredo.Length>0,
            "ssh.linux.swap" => host && Porta!=null && Segredo.Length>0,
            "ssh.linux.carga" => host && Porta!=null && Segredo.Length>0,
            "ssh.linux.fila" => host && Porta!=null && Segredo.Length>0,
            "ssh.linux.processos" => host && Porta!=null && Segredo.Length>0,
            "ssh.linux.disco" => host && Porta!=null && Segredo.Length>0 && Regex.IsMatch(Campo,@"\A/[a-zA-Z0-9._/-]{0,128}\z"),
            "ssh.linux.inodes" => host && Porta!=null && Segredo.Length>0 && Regex.IsMatch(Campo,@"\A/[a-zA-Z0-9._/-]{0,128}\z"),
            "ssh.linux.servico" => host && Porta!=null && Segredo.Length>0 && Regex.IsMatch(Campo,@"\A[a-zA-Z0-9_][a-zA-Z0-9_.@-]{0,94}\.service\z"),
            "ssh.linux.cpu" => host && Porta!=null && Segredo.Length>0,
            "cim.cpu" => host && Porta!=null,
            "cim.memoria" => host && Porta!=null,
            "cim.uptime" => host && Porta!=null,
            "cim.processos" => host && Porta!=null,
            "cim.disco" => host && Porta!=null && Regex.IsMatch(Campo,@"\A[A-Z]:\z",RegexOptions.IgnoreCase),
            "cim.servico" => host && Porta!=null && Campo.Length>0,
            "cim.filacpu" => host && Porta!=null,
            "cim.filadisco" => host && Porta!=null,
            "cim.disco.leitura" => host && Porta!=null,
            "cim.disco.escrita" => host && Porta!=null,
            "imaps.login" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "imaps.mensagens" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "imaps.naolidas" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "pop3s.login" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "pop3s.mensagens" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "pop3s.bytes" => host && Porta!=null && Campo.Length>0 && Segredo.Length>0,
            "redis.tls" => host && Porta!=null && (Campo.Length==0 || Segredo.Length>0),
            "redis.chaves" => host && Porta!=null && (Campo.Length==0 || Segredo.Length>0),
            "ldaps.bind" => host && Porta!=null && (Segredo.Length==0 && Campo.Length==0 || Segredo.Length>0 && Campo.Length>0),
            "ldaps.root" => host && Porta!=null && (Segredo.Length==0 && Campo.Length==0 || Segredo.Length>0 && Campo.Length>0),
            "rabbit.prontas" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apirabbit_prontas) && apirabbit_prontas.Scheme=="https" && apirabbit_prontas.UserInfo=="" && apirabbit_prontas.Fragment=="" && Segredo.Length>0,
            "rabbit.pendentes" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apirabbit_pendentes) && apirabbit_pendentes.Scheme=="https" && apirabbit_pendentes.UserInfo=="" && apirabbit_pendentes.Fragment=="" && Segredo.Length>0,
            "rabbit.consumidores" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apirabbit_consumidores) && apirabbit_consumidores.Scheme=="https" && apirabbit_consumidores.UserInfo=="" && apirabbit_consumidores.Fragment=="" && Segredo.Length>0,
            "elastic.saude" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apielastic_saude) && apielastic_saude.Scheme=="https" && apielastic_saude.UserInfo=="" && apielastic_saude.Fragment=="",
            "elastic.nos" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apielastic_nos) && apielastic_nos.Scheme=="https" && apielastic_nos.UserInfo=="" && apielastic_nos.Fragment=="",
            "elastic.shards" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apielastic_shards) && apielastic_shards.Scheme=="https" && apielastic_shards.UserInfo=="" && apielastic_shards.Fragment=="",
            "nats.conexoes" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apinats_conexoes) && apinats_conexoes.Scheme=="https" && apinats_conexoes.UserInfo=="" && apinats_conexoes.Fragment=="",
            "nats.subscricoes" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apinats_subscricoes) && apinats_subscricoes.Scheme=="https" && apinats_subscricoes.UserInfo=="" && apinats_subscricoes.Fragment=="",
            "nats.memoria" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apinats_memoria) && apinats_memoria.Scheme=="https" && apinats_memoria.UserInfo=="" && apinats_memoria.Fragment=="",
            "docker.containers" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apidocker_containers) && apidocker_containers.Scheme=="https" && apidocker_containers.UserInfo=="" && apidocker_containers.Fragment=="",
            "docker.parados" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apidocker_parados) && apidocker_parados.Scheme=="https" && apidocker_parados.UserInfo=="" && apidocker_parados.Fragment=="",
            "docker.imagens" => Uri.TryCreate(Alvo,UriKind.Absolute,out var apidocker_imagens) && apidocker_imagens.Scheme=="https" && apidocker_imagens.UserInfo=="" && apidocker_imagens.Fragment=="",
            "redfish.saude" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfsaude) && rfsaude.Scheme=="https" && rfsaude.UserInfo=="" && rfsaude.Fragment=="" && rfsaude.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.energia" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfenergia) && rfenergia.Scheme=="https" && rfenergia.UserInfo=="" && rfenergia.Fragment=="" && rfenergia.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.memoria" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfmemoria) && rfmemoria.Scheme=="https" && rfmemoria.UserInfo=="" && rfmemoria.Fragment=="" && rfmemoria.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.cpu" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfcpu) && rfcpu.Scheme=="https" && rfcpu.UserInfo=="" && rfcpu.Fragment=="" && rfcpu.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.sensor" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfsensor) && rfsensor.Scheme=="https" && rfsensor.UserInfo=="" && rfsensor.Fragment=="" && rfsensor.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.disco.capacidade" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfdisco_capacidade) && rfdisco_capacidade.Scheme=="https" && rfdisco_capacidade.UserInfo=="" && rfdisco_capacidade.Fragment=="" && rfdisco_capacidade.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.disco.falha" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfdisco_falha) && rfdisco_falha.Scheme=="https" && rfdisco_falha.UserInfo=="" && rfdisco_falha.Fragment=="" && rfdisco_falha.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "redfish.disco.vida" => Uri.TryCreate(Alvo,UriKind.Absolute,out var rfdisco_vida) && rfdisco_vida.Scheme=="https" && rfdisco_vida.UserInfo=="" && rfdisco_vida.Fragment=="" && rfdisco_vida.AbsolutePath.StartsWith("/redfish/v1/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.no.cpu" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxno_cpu) && pxno_cpu.Scheme=="https" && pxno_cpu.UserInfo=="" && pxno_cpu.Fragment=="" && pxno_cpu.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.no.memoria" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxno_memoria) && pxno_memoria.Scheme=="https" && pxno_memoria.UserInfo=="" && pxno_memoria.Fragment=="" && pxno_memoria.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.no.swap" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxno_swap) && pxno_swap.Scheme=="https" && pxno_swap.UserInfo=="" && pxno_swap.Fragment=="" && pxno_swap.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.no.raiz" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxno_raiz) && pxno_raiz.Scheme=="https" && pxno_raiz.UserInfo=="" && pxno_raiz.Fragment=="" && pxno_raiz.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.no.uptime" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxno_uptime) && pxno_uptime.Scheme=="https" && pxno_uptime.UserInfo=="" && pxno_uptime.Fragment=="" && pxno_uptime.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.vm.cpu" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxvm_cpu) && pxvm_cpu.Scheme=="https" && pxvm_cpu.UserInfo=="" && pxvm_cpu.Fragment=="" && pxvm_cpu.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.vm.estado" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxvm_estado) && pxvm_estado.Scheme=="https" && pxvm_estado.UserInfo=="" && pxvm_estado.Fragment=="" && pxvm_estado.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.vm.memoria" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxvm_memoria) && pxvm_memoria.Scheme=="https" && pxvm_memoria.UserInfo=="" && pxvm_memoria.Fragment=="" && pxvm_memoria.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.vm.uptime" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxvm_uptime) && pxvm_uptime.Scheme=="https" && pxvm_uptime.UserInfo=="" && pxvm_uptime.Fragment=="" && pxvm_uptime.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "proxmox.storage" => Uri.TryCreate(Alvo,UriKind.Absolute,out var pxstorage) && pxstorage.Scheme=="https" && pxstorage.UserInfo=="" && pxstorage.Fragment=="" && pxstorage.AbsolutePath.StartsWith("/api2/json/",StringComparison.Ordinal) && Segredo.Length>0,
            "azure.oauth" => Segredo.Length>0 && ConsultasDeNuvem.Azure(Alvo,Campo),
            "google.oauth" => Segredo.Length>0 && ConsultasDeNuvem.Google(Alvo,Campo),
            "aws.cloudwatch" => Segredo.Length>0 && ConsultasDeNuvem.Aws(Alvo,Campo)!=null,
            "modbus.leitura" => ConsultaModbus.Validar(this),
            "ups.bateria.estado" => SensoresPadronizados.Validar(this),
            "ups.bateria.segundos" => SensoresPadronizados.Validar(this),
            "ups.autonomia" => SensoresPadronizados.Validar(this),
            "ups.bateria.carga" => SensoresPadronizados.Validar(this),
            "ups.bateria.tensao" => SensoresPadronizados.Validar(this),
            "ups.bateria.corrente" => SensoresPadronizados.Validar(this),
            "ups.bateria.temperatura" => SensoresPadronizados.Validar(this),
            "ups.entrada.frequencia" => SensoresPadronizados.Validar(this),
            "ups.entrada.tensao" => SensoresPadronizados.Validar(this),
            "ups.entrada.corrente" => SensoresPadronizados.Validar(this),
            "ups.entrada.potencia" => SensoresPadronizados.Validar(this),
            "ups.saida.fonte" => SensoresPadronizados.Validar(this),
            "ups.saida.frequencia" => SensoresPadronizados.Validar(this),
            "ups.saida.tensao" => SensoresPadronizados.Validar(this),
            "ups.saida.corrente" => SensoresPadronizados.Validar(this),
            "ups.saida.potencia" => SensoresPadronizados.Validar(this),
            "ups.saida.carga" => SensoresPadronizados.Validar(this),
            "ups.alarmes" => SensoresPadronizados.Validar(this),
            "host.cpu.snmp" => SensoresPadronizados.Validar(this),
            "host.storage.percentual" => SensoresPadronizados.Validar(this),
            "host.storage.bytes" => SensoresPadronizados.Validar(this),
            "entity.sensor" => SensoresPadronizados.Validar(this),
            "snmp.texto" => SensoresPadronizados.Validar(this),
            "cisco.cpu.5min" => SensoresPadronizados.Validar(this),
            "huawei.cpu" => SensoresPadronizados.Validar(this),
            "huawei.memoria" => SensoresPadronizados.Validar(this),
            "juniper.cpu" => SensoresPadronizados.Validar(this),
            "juniper.temperatura" => SensoresPadronizados.Validar(this),
            "juniper.buffer" => SensoresPadronizados.Validar(this),
            "gutor.bateria.carga" => SensoresPadronizados.Validar(this),
            "gutor.bateria.tensao" => SensoresPadronizados.Validar(this),
            "gutor.bateria.corrente" => SensoresPadronizados.Validar(this),
            "gutor.retificador.estado" => SensoresPadronizados.Validar(this),
            "gutor.retificador.corrente" => SensoresPadronizados.Validar(this),
            "gutor.entrada.tensao" => SensoresPadronizados.Validar(this),
            "email.transacao" => host && Segredo.Length>0 && Uri.CheckHostName(Campo)!=UriHostNameType.Unknown && !Campo.Any(char.IsWhiteSpace),
            "rtp.pacotes" => ConsultaRtp.Validar(this),
            "rtp.perda" => ConsultaRtp.Validar(this),
            "rtp.jitter" => ConsultaRtp.Validar(this),
            "rtp.duplicados" => ConsultaRtp.Validar(this),
            "rtp.mos" => ConsultaRtp.Validar(this),
            "rtcp.perda" => ConsultaRtcp.Validar(this),
            "rtcp.perdidos" => ConsultaRtcp.Validar(this),
            "rtcp.jitter" => ConsultaRtcp.Validar(this),
            "rtcp.dlsr" => ConsultaRtcp.Validar(this),
            "rtcp.xr.perda" => ConsultaRtcp.Validar(this),
            "rtcp.xr.descarte" => ConsultaRtcp.Validar(this),
            "rtcp.xr.rajada" => ConsultaRtcp.Validar(this),
            "rtcp.xr.intervalo" => ConsultaRtcp.Validar(this),
            "rtcp.xr.rtt" => ConsultaRtcp.Validar(this),
            "rtcp.xr.atrasoterminal" => ConsultaRtcp.Validar(this),
            "rtcp.xr.r" => ConsultaRtcp.Validar(this),
            "rtcp.xr.moslq" => ConsultaRtcp.Validar(this),
            "rtcp.xr.moscq" => ConsultaRtcp.Validar(this),
            "rtcp.xr.buffer" => ConsultaRtcp.Validar(this),
            "rtcp.xr.buffermax" => ConsultaRtcp.Validar(this),
            "mikrotik.tensao" => SensoresPadronizados.Validar(this),
            "mikrotik.temperatura" => SensoresPadronizados.Validar(this),
            "mikrotik.cpu.temperatura" => SensoresPadronizados.Validar(this),
            "mikrotik.placa.temperatura" => SensoresPadronizados.Validar(this),
            "mikrotik.fan1" => SensoresPadronizados.Validar(this),
            "mikrotik.fan2" => SensoresPadronizados.Validar(this),
            "apc.bateria.carga" => SensoresPadronizados.Validar(this),
            "apc.bateria.temperatura" => SensoresPadronizados.Validar(this),
            "apc.bateria.autonomia" => SensoresPadronizados.Validar(this),
            "apc.bateria.substituicao" => SensoresPadronizados.Validar(this),
            "apc.entrada.tensao" => SensoresPadronizados.Validar(this),
            "apc.saida.carga" => SensoresPadronizados.Validar(this),
            "eaton.bateria.autonomia" => SensoresPadronizados.Validar(this),
            "eaton.bateria.tensao" => SensoresPadronizados.Validar(this),
            "eaton.bateria.corrente" => SensoresPadronizados.Validar(this),
            "eaton.bateria.carga" => SensoresPadronizados.Validar(this),
            "eaton.saida.carga" => SensoresPadronizados.Validar(this),
            "eaton.entrada.frequencia" => SensoresPadronizados.Validar(this),
            "cisco.entity.sensor" => SensoresPadronizados.Validar(this),
            "mikrotik.gauge" => SensoresPadronizados.Validar(this),
            "ntp" => host,
            "linux.carga" => Campo is "1" or "5" or "15" or "",
            "linux.temperatura" => Campo.Length is >0 and <5 && Campo.All(char.IsAsciiDigit),
            "windows.fila" or "windows.processos" or "linux.swap" => true,
            "docker.estado" => Alvo.Trim('/').Length>0,
            "servico.composto" => Min is >=0 and <=100 && Fator==1 && Campo.Length>0,
            "postgres.replicas" => Segredo.Length>0,
            "postgres.atraso" => Segredo.Length>0,
            "postgres.recuperacao" => Segredo.Length>0,
            "postgres.slots" => Segredo.Length>0,
            "postgres.ativas" or "postgres.ociosas" or "postgres.deadlocks" or "postgres.rollback" or "postgres.temporarios" or "postgres.transacao" or
            "postgresql" or "postgres.conexoes" or "postgres.tamanho" or "postgres.bloqueios" => Segredo.Length > 0,
            "snmp.v1" or "snmp.v2c" or "snmp.v3" => IPAddress.TryParse(Alvo,out _) && Segredo.Length > 0 && Regex.IsMatch(Campo,@"\A1\.3(?:\.[0-9]{1,10}){2,126}\z"),
            "vmware" => host && Regex.IsMatch(Campo,@"\Avm-[0-9]{1,12}\z") && Segredo.Length > 0,
            "azure.metrica" or "google.metrica" or "aws.gateway" or "prometheus" or "kubernetes.pod" or "kubernetes.reinicios" or "web.status" or "web.bytes" or "web.expressao" or
            "https" or "nuvem.json" or "kubernetes.replicas" or "web.conteudo" =>
                (Tipo is not ("web.conteudo" or "web.expressao" or "aws.gateway") || Campo.Length>0) &&
                (Tipo!="azure.metrica" || Campo is "average" or "minimum" or "maximum" or "total" or "count") && Uri.TryCreate(Alvo,UriKind.Absolute,out var uri) && uri.Scheme == "https" &&
                uri.UserInfo.Length == 0 && uri.Fragment.Length == 0,
            _ => false
        };
        if (!ok) throw new InvalidDataException("Tipo ou parâmetros inválidos em " + Id);
    }
}

internal sealed record PlanoDeColeta(string Pop,string No,Medicao[] Sensores,int Intervalo = 60,int Paralelismo = 6,
    bool DescobrirLocal = false,string[]? Equipamentos = null,bool Central=false,Dictionary<string,string>? CredenciaisSnmp=null,
    string[]? Relatorios=null,int HoraRelatorioUtc=6,string PrefixoRelatorio="",double? MetaSla=null,double CoberturaMinima=0)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false
    };
    public static PlanoDeColeta Abrir(string caminho)
    {
        if (new FileInfo(caminho).Length > 1048576) throw new InvalidDataException();
        var plano = JsonSerializer.Deserialize<PlanoDeColeta>(File.ReadAllBytes(caminho),Json) ?? throw new InvalidDataException();
        return plano.Expandir();
    }
    internal PlanoDeColeta Expandir(bool enumerar = true)
    {
        var plano = this;
        if (plano.Sensores == null || plano.Sensores.Any(x => x == null)) throw new InvalidDataException();
        List<Medicao> lista = [.. plano.Sensores];
        if (plano.DescobrirLocal)
        {
            lista.Add(new("local.uptime","uptime"));
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
            {
                lista.Add(new("local.cpu","cpu",Max:90));
                lista.Add(new("local.ram","memoria",Max:90));
            }
            if (enumerar) try
            {
                foreach (var d in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady).Take(24))
                    lista.Add(new(Chave("disco",d.Name),"disco",d.Name,Max:90));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NetworkInformationException or PlatformNotSupportedException)
            {
                Console.Error.WriteLine("Descoberta de discos indisponível · "+e.GetType().Name);
            }
            if (enumerar) try
            {
                foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback &&
                    n.OperationalStatus == OperationalStatus.Up).Take(32))
                    foreach (string sentido in new[] { "rx","tx" }) lista.Add(new(Chave(sentido,n.Id),"interface."+sentido,n.Id));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NetworkInformationException or PlatformNotSupportedException)
            {
                Console.Error.WriteLine("Descoberta de interfaces indisponível · "+e.GetType().Name);
            }
        }
        if (plano.Equipamentos?.Length > 256 || plano.Sensores.Length > 256) throw new InvalidDataException("Limite de 256 sensores por plano.");
        foreach (var alvo in plano.Equipamentos ?? [])
        {
            if (string.IsNullOrEmpty(alvo) || Uri.CheckHostName(alvo) == UriHostNameType.Unknown) throw new InvalidDataException("Equipamento inválido.");
            lista.Add(new(Chave("ping",alvo),"ping",alvo));
            if (!IPAddress.TryParse(alvo,out _)) lista.Add(new(Chave("dns",alvo),"dns",alvo));
        }
        var resultado = plano with { Sensores = lista.ToArray() };
        resultado.Validar();
        return resultado;
    }
    private static string Chave(string tipo,string nome)
    {
        var resumo = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(nome));
        var texto = Regex.Replace(nome,"[^a-zA-Z0-9.-]","_");
        return tipo+"."+texto[..Math.Min(52,texto.Length)]+"."+Convert.ToHexString(resumo[..5]);
    }
    public void Validar()
    {
        if (!RepositorioDeSondas.Valido(Pop) || string.IsNullOrWhiteSpace(No) || No.Length > 64 || No.Any(char.IsControl) ||
            Intervalo is < 15 or > 3600 || Paralelismo is < 1 or > 16 || Sensores.Length is < 1 or > 256 ||
            Sensores.Length * (86400/Intervalo+1) > 390000) throw new InvalidDataException("Confira POP, nó, período e sensores.");
        if (PrefixoRelatorio==null || !Regex.IsMatch(PrefixoRelatorio,@"\A[a-zA-Z0-9._-]{0,96}\z") ||
            MetaSla is <0 or >100 || CoberturaMinima is <0 or >100 || HoraRelatorioUtc is <0 or >23 || Relatorios?.Length>3 ||
            Relatorios?.Any(x=>x is not ("dia" or "semana" or "mes"))==true)
            throw new InvalidDataException("Confira a agenda de relatórios.");
        if (Central && Pop!="local" || CredenciaisSnmp?.Count>2000 ||
            CredenciaisSnmp?.Any(par=>Uri.CheckHostName(par.Key)==UriHostNameType.Unknown || string.IsNullOrEmpty(par.Value) ||
                !Regex.IsMatch(par.Value,@"\ANGS_CRED_[A-Z0-9_]{1,64}\z"))==true)
            throw new InvalidDataException("Confira o POP local da central e as variáveis SNMP por endereço.");
        var industrial=Sensores.Where(m=>m.Tipo=="modbus.leitura").ToArray();
        if(industrial.Length>0 && (Intervalo<30 || industrial.GroupBy(m=>m.Alvo).Any(g=>g.Count()>8)))
            throw new InvalidDataException("Modbus: intervalo mínimo de 30 s e até 8 sensores por IP.");
        int transacoes=Sensores.Count(m=>m.Tipo=="email.transacao");
        if(transacoes>1 || transacoes>0 && Intervalo<300)throw new InvalidDataException("E-mail: uma transação por plano e período mínimo de 300 s.");
        var streams=Sensores.Where(m=>(m.Tipo.StartsWith("rtp.",StringComparison.Ordinal)||m.Tipo.StartsWith("rtcp.",StringComparison.Ordinal))).GroupBy(m=>m.Porta).ToArray();
        if(streams.Any(g=>g.Any(m=>m.Tipo.StartsWith("rtcp.",StringComparison.Ordinal))) && Intervalo<30 || streams.Length>8 || streams.Any(g=>g.Select(m=>(m.Alvo,m.Campo,Protocolo:m.Tipo.Split('.')[0])).Distinct().Count()!=1))
            throw new InvalidDataException("RTP/RTCP: uma sessão por porta, até oito sessões e mínimo de 30 s para RTCP.");
        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (var m in Sensores)
        {
            m.Validar();
            if (m.Tipo=="servico.composto")
            {
                var alvos=m.Campo.Split(',',StringSplitOptions.TrimEntries);
                if (alvos.Length<2 || alvos.Distinct().Count()!=alvos.Length || alvos.Any(id=>!ids.Contains(id)))
                    throw new InvalidDataException("Informe ao menos dois sensores anteriores, sem repetição.");
            }
            if (m.Depende != null && !ids.Contains(m.Depende) || !ids.Add(m.Id))
                throw new InvalidDataException("ID repetido ou dependência fora de ordem em "+m.Id);
        }
    }
}
