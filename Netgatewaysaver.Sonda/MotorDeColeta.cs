using System.Collections.Concurrent;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Sonda;

internal sealed class MotorDeColeta(PlanoDeColeta plano,Func<Medicao,CancellationToken,Task<(double Valor,string Unidade)>> medir,IReadOnlySet<string>? pausados=null)
{
    public async Task<LeituraDePop[]> ColetarAsync(CancellationToken ct)
    {
        var leituras = new ConcurrentDictionary<string,LeituraDePop>(StringComparer.Ordinal);
        var restantes = plano.Sensores.ToList();
        var formulas=plano.Sensores.Where(m=>FormulaDeSensor.Tipo(m.Tipo))
            .ToDictionary(m=>m.Id,m=>FormulaDeSensor.Analisar(m.Campo),StringComparer.Ordinal);
        double LerOrigem(string id,bool estado)
        {
            if(!leituras.TryGetValue(id,out var origem) || origem.Estado is not ("OK" or "Crítico"))
                throw new InvalidDataException("Fonte sem dados atuais: "+id);
            if(estado)return origem.Estado=="OK"?1:0;
            if(origem.Valor is not double valor || !double.IsFinite(valor))
                throw new InvalidDataException("Fonte sem valor numérico: "+id);
            return valor;
        }
        using var encerramento = CancellationTokenSource.CreateLinkedTokenSource(ct);
        encerramento.CancelAfter(TimeSpan.FromSeconds(plano.Intervalo-2));
        while (restantes.Count > 0)
        {
            var lote = restantes.Where(m => (m.Depende == null || leituras.ContainsKey(m.Depende)) &&
                (m.Tipo!="servico.composto" || m.Campo.Split(',',StringSplitOptions.TrimEntries).All(leituras.ContainsKey)) &&
                (!formulas.TryGetValue(m.Id,out var formula) || formula.Referencias.All(leituras.ContainsKey))).ToArray();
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
                    prazo.CancelAfter(TimeSpan.FromSeconds(m.Tipo=="email.transacao.oauth"?135:m.Tipo=="email.transacao"?100:Medicao.TipoEmailOAuth(m.Tipo)?25:ConsultaMqtt.Tipo(m.Tipo)?18:ConsultaOpcUa.Tipo(m.Tipo)?30:ConsultaScript.Tipo(m.Tipo)?30:ConsultaHpe.Tipo(m.Tipo)?18:CatalogoAws.UsaAws(m.Tipo)?35:CatalogoNuvem.Tipo(m.Tipo)||CatalogoCorporativo.Tipo(m.Tipo)?20:8));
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
                        else if(formulas.TryGetValue(m.Id,out var formula))
                        {
                            v=formula.Avaliar(LerOrigem);
                            if(m.Tipo=="formula.estado" && v is not (0 or 1))
                                throw new InvalidDataException("Fórmula de estado exige resultado 0 ou 1.");
                            unidade=m.Tipo=="formula.estado"?"estado":m.Unidade;
                        }
                        else (v,unidade)=await medir(m,prazo.Token);
                        v *= m.Fator;
                        if (!double.IsFinite(v)) throw new InvalidDataException();
                        bool falha = v < m.Min || v > m.Max || m.Tipo is ("formula.estado" or "script.estado") && v!=1 ||
                            m.Tipo=="aws.alarm" && v!=0 ||
                            CatalogoNuvem.Estado(m.Tipo) && v!=1 ||
                            m.Min==null && m.Max==null && (m.Tipo is ("meraki.online" or "m365.operacional" or "netapp.volume.online") && v!=1 ||
                                m.Tipo is ("meraki.estado" or "m365.estado" or "veeam.job.resultado") && v!=0) ||
                            m.Min==null && m.Max==null && m.Tipo is ("aws.ec2.estado" or "aws.ec2.estado.instancia" or "aws.ec2.estado.sistema") && v>0 ||
                            m.Min == null && m.Tipo is ("processo" or "servico.windows" or "hyperv" or "vmware" or "web.conteudo" or "docker.estado" or "redfish.saude" or "redfish.energia" or "proxmox.vm.estado" or "elastic.saude" or "ssh.linux.servico" or "cim.servico" or "kubernetes.node" or "kubernetes.pod" or "web.expressao") && v < 1 ||
                            m.Min==null && m.Max==null && m.Tipo=="web.status" && (v<200 || v>=400) ||
                            m.Max==null && m.Tipo=="redfish.disco.falha" && v>=1 ||
                            m.Max == null && m.Tipo is ("perda" or "qos.perda") && v == 100 ||
                            m.Min==null && m.Max==null && m.Tipo is ("hpe.ventiladores.falhas" or "hpe.ventiladores.degradados") && v>0 ||
                            m.Min==null && m.Max==null && ConsultaQnap.Estado(m.Tipo) && v!=1 ||
                            m.Min==null && m.Max==null && m.Tipo=="opcua.estado" && v!=0 ||
                            m.Min==null && m.Max==null && SensoresPadronizados.Tipos.TryGetValue(m.Tipo,out var padronizado) &&
                            padronizado.NormalBruto is double normal && v!=normal ||
                            m.Min==null && m.Max==null && m.Tipo=="ipsla.operacao" && v!=6 ||
                            m.Min==null && m.Max==null && m.Tipo is ("ipsla.estado" or "ipsla.frescor" or "ipsla.ntp") && v!=1;
                        leituras[m.Id] = new(m.Id,m.Tipo,v,m.Unidade == "" ? unidade : m.Unidade,falha ? "Crítico" : "OK",Maximo:m.Max);
                    }
                    catch (Exception ex) when (!ct.IsCancellationRequested && ex is not OutOfMemoryException)
                    {
                        bool indisponivel = !encerramento.IsCancellationRequested &&
                            m.Tipo is ("email.transacao" or "email.transacao.oauth" or "imaps.login" or "imaps.login.oauth" or "pop3s.login" or "pop3s.login.oauth" or "redis.tls" or "ldaps.bind" or "ldaps.root" or "ssh.banner" or "ftps.tls" or "ftps.login" or "mqtt.tls" or "mqtt.ping" or "mqtt.roundtrip" or "opcua.estado" or "ipsla.operacao" or "ipsla.estado" or "ipsla.frescor" or "dns.tcp" or "dns.registros" or "dns.ttl" or "web.transacao" or "tcp" or "ping" or "dns" or "https" or "sip" or "certificado" or "postgresql" or "web.status" or "web.bytes" or "web.conteudo" or "web.expressao") &&
                            ex is not (InvalidDataException or ArgumentException or PlatformNotSupportedException);
                        string causa=FormulaDeSensor.Tipo(m.Tipo) && ex is InvalidDataException?ex.Message:ex.GetType().Name;
                        leituras[m.Id] = new(m.Id,m.Tipo,null,m.Unidade,indisponivel ? "Crítico" : "Sem dados",causa);
                    }
                });
            restantes.RemoveAll(m => leituras.ContainsKey(m.Id));
        }
        return plano.Sensores.Select(m => leituras[m.Id]).ToArray();
    }
}
