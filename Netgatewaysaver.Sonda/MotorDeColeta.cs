using System.Collections.Concurrent;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Sonda;

internal sealed class MotorDeColeta(PlanoDeColeta plano,Func<Medicao,CancellationToken,Task<(double Valor,string Unidade)>> medir,IReadOnlySet<string>? pausados=null)
{
    public async Task<LeituraDePop[]> ColetarAsync(CancellationToken ct)
    {
        var leituras = new ConcurrentDictionary<string,LeituraDePop>(StringComparer.Ordinal);
        var restantes = plano.Sensores.ToList();
        using var encerramento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        encerramento.CancelAfter(TimeSpan.FromSeconds(plano.Intervalo-2));
        while (restantes.Count > 0)
        {
            var lote = restantes.Where(m => (m.Depende == null || leituras.ContainsKey(m.Depende)) &&
                (m.Tipo!="servico.composto" || m.Campo.Split(',',StringSplitOptions.TrimEntries).All(leituras.ContainsKey))).ToArray();
            if (lote.Length == 0) throw new InvalidDataException("Dependências circulares.");
            await Parallel.ForEachAsync(lote,new ParallelOptions { MaxDegreeOfParallelism = plano.Paralelismo, CancellationToken = ct },
                async (m,_) =>
                {
                    if (pausados?.Contains(m.Id)==true)
                    {
                        leituras[m.Id]=new(m.Id,m.Tipo,null,m.Unidade,"Pausado","Manutenção");
                        return;
                    }
                    if (m.Depende != null && leituras[m.Depende].Estado != "OK")
                    {
                        var pai = leituras[m.Depende];
                        leituras[m.Id] = new(m.Id,m.Tipo,null,m.Unidade,"Dependente",pai.Estado == "Dependente" ? pai.Causa : pai.Id);
                        return;
                    }
                    using var prazo = CancellationTokenSource.CreateLinkedTokenSource(encerramento.Token);
                    prazo.CancelAfter(TimeSpan.FromSeconds(m.Tipo=="email.transacao"?100:8));
                    try
                    {
                        prazo.Token.ThrowIfCancellationRequested();
                        double v;
                        string unidade;
                        if (m.Tipo=="servico.composto")
                        {
                            var partes=m.Campo.Split(',',StringSplitOptions.TrimEntries).Select(id=>leituras[id]).ToArray();
                            if (partes.Any(x=>x.Estado is "Dependente" or "Sem dados" or "Pausado"))
                            {
                                leituras[m.Id]=new(m.Id,m.Tipo,null,"%","Sem dados","Medição incompleta");
                                return;
                            }
                            v=100d*partes.Count(x=>x.Estado=="OK")/partes.Length;
                            unidade="%";
                        }
                        else (v,unidade)=await medir(m,prazo.Token);
                        v *= m.Fator;
                        if (!double.IsFinite(v)) throw new InvalidDataException();
                        bool falha = v < m.Min || v > m.Max ||
                            m.Min == null && m.Tipo is ("processo" or "servico.windows" or "hyperv" or "vmware" or "web.conteudo" or "docker.estado" or "redfish.saude" or "redfish.energia" or "proxmox.vm.estado" or "elastic.saude" or "ssh.linux.servico" or "cim.servico" or "kubernetes.node" or "kubernetes.pod" or "web.expressao") && v < 1 ||
                            m.Min==null && m.Max==null && m.Tipo=="web.status" && (v<200 || v>=400) ||
                            m.Max==null && m.Tipo=="redfish.disco.falha" && v>=1 ||
                            m.Max == null && m.Tipo is ("perda" or "qos.perda") && v == 100;
                        leituras[m.Id] = new(m.Id,m.Tipo,v,m.Unidade == "" ? unidade : m.Unidade,falha ? "Crítico" : "OK",Maximo:m.Max);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested && ex is not OutOfMemoryException)
                    {
                        bool indisponivel = !encerramento.IsCancellationRequested &&
                            m.Tipo is ("email.transacao" or "imaps.login" or "pop3s.login" or "redis.tls" or "ldaps.bind" or "ldaps.root" or "ssh.banner" or "ftps.tls" or "ftps.login" or "mqtt.tls" or "mqtt.ping" or "dns.tcp" or "dns.registros" or "dns.ttl" or "web.transacao" or "tcp" or "ping" or "dns" or "https" or "sip" or "certificado" or "postgresql" or "web.status" or "web.bytes" or "web.conteudo" or "web.expressao") &&
                            ex is not (InvalidDataException or ArgumentException or PlatformNotSupportedException);
                        leituras[m.Id] = new(m.Id,m.Tipo,null,m.Unidade,indisponivel ? "Crítico" : "Sem dados",ex.GetType().Name);
                    }
                });
            restantes.RemoveAll(m => leituras.ContainsKey(m.Id));
        }
        return plano.Sensores.Select(m => leituras[m.Id]).ToArray();
    }
}
