using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Security;
using Netgatewaysaver.Services.Armazenamento;
using Renci.SshNet;

namespace Netgatewaysaver;

internal sealed record ResultadoNetconf(Guid Id,string Situacao);
internal static class TransacaoNetconf
{
    private static readonly XNamespace Nc="urn:ietf:params:xml:ns:netconf:base:1.0";
    private static readonly SemaphoreSlim Exclusiva=new(1,1);
    private static void Autorizar(Guid alvo,Guid operador)
    {
        SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario,$"netconf:{alvo}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.ExecutarComandoRemoto,$"netconf:{alvo}");
        SessaoAplicacao.Exigir(PermissaoAplicacao.AlterarConfiguracaoDeRede,$"netconf:{alvo}");
        if(SessaoAplicacao.UsuarioAtual.Id!=operador)throw new UnauthorizedAccessException();
    }
    internal static XElement LerConfiguracao(string xml)
    {
        if(xml.Length is <1 or >524288)throw new InvalidDataException("Tamanho de XML inválido.");
        using var entrada=new StringReader(xml);
        using var leitor=XmlReader.Create(entrada,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=524288});
        var doc=XDocument.Load(leitor);
        var raiz=doc.Root;
        if(raiz?.Name!=Nc+"config"||!raiz.Elements().Any()||raiz.Descendants().Count()>12000||
            raiz.Descendants().Any(e=>e.Name.Namespace==Nc||e.Name.Namespace==XNamespace.None||e.Ancestors().Count()>40)||
            raiz.DescendantsAndSelf().Attributes().Any(a=>!a.IsNamespaceDeclaration))
            throw new InvalidDataException("Informe apenas config de merge YANG com namespaces, sem atributos de operação ou RPC.");
        return raiz;
    }
    private static string Hash(string s)
    {
        byte[] b=Encoding.UTF8.GetBytes(s);
        try{return Convert.ToHexString(SHA256.HashData(b));}
        finally{CryptographicOperations.ZeroMemory(b);}
    }
    private static void Guardar(Guid alvo,Guid id,string etapa,object dados)
    {
        string pasta=Path.Combine(CaminhosDeDadosDaPlataforma.DiretorioDeDados,"ncm-netconf",alvo.ToString("N"));
        Directory.CreateDirectory(pasta);
        string destino=Path.Combine(pasta,id.ToString("N")+"-"+etapa+".dpapi");
        byte[] json=JsonSerializer.SerializeToUtf8Bytes(dados);
        try
        {
            var protegido=ProtecaoSegredosAplicacao.Provedor.Proteger(json,Encoding.UTF8.GetBytes("netconf:"+alvo.ToString("N")));
            string tmp=destino+".tmp";
            try{using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){f.Write(protegido);f.Flush(true);}File.Move(tmp,destino,false);}
            finally{if(File.Exists(tmp))File.Delete(tmp);}
        }
        finally{CryptographicOperations.ZeroMemory(json);}
    }
    internal static async Task<ResultadoNetconf> ExecutarAsync(DispositivoInventariado d,int porta,string usuario,string senha,string chave,
        string xml,bool aplicar,Func<Guid,Task<bool>> confirmar,Action<string> progresso,CancellationToken ct,Guid? planoBackboneId=null)
    {
        Guid operador=SessaoAplicacao.UsuarioAtual.Id;
        Autorizar(d.Id,operador);
        var config=LerConfiguracao(xml);
        if(porta is <1 or >65535||usuario.Length is <1 or >128||senha.Length is <1 or >4096||
            chave.Length is <43 or >60||Uri.CheckHostName(d.Address.Trim()) is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
            throw new InvalidDataException("Destino ou credenciais inválidos.");
        byte[] esperada=Convert.FromBase64String(chave.Trim().Replace("SHA256:","",StringComparison.Ordinal).TrimEnd('=')+"=");
        if(esperada.Length!=32)throw new InvalidDataException("Chave inválida.");
        await Exclusiva.WaitAsync(ct);
        try
        {
            PlanoMudancaBackbone? planoBackbone=planoBackboneId is Guid vinculo?RegistroDePlanosBackbone.Verificar(vinculo,d.Id,d.Address,aplicar):null;
            return await Task.Run(async ()=>
            {
                Guid id=Guid.NewGuid();
                string etapa="Inicialização";string situacao="Não aplicado.";
                bool runningLock=false,candidateLock=false,editando=false,tentativaCommit=false,confirmacaoEnviada=false,encerrado=false;
                XElement? antes=null;
                bool auditado=false,resultadoGravado=false;
                using var cliente=new NetConfClient(d.Address.Trim(),porta,usuario,senha);
                cliente.ConnectionInfo.Timeout=TimeSpan.FromSeconds(8);
                cliente.OperationTimeout=TimeSpan.FromSeconds(18);
                cliente.AutomaticMessageIdHandling=false;
                cliente.HostKeyReceived+=(_,e)=>e.CanTrust=CryptographicOperations.FixedTimeEquals(SHA256.HashData(e.HostKey),esperada);
                int mensagem=0;
                XElement Rpc(XElement operacao)
                {
                    string mid=(++mensagem).ToString(System.Globalization.CultureInfo.InvariantCulture);
                    string req=new XElement(Nc+"rpc",new XAttribute("message-id",mid),operacao).ToString(SaveOptions.DisableFormatting);
                    var resposta=cliente.SendReceiveRpc(req);
                    if(resposta.OuterXml.Length>4_194_304)throw new InvalidDataException("Resposta muito grande.");
                    using var txt=new StringReader(resposta.OuterXml);
                    using var leitor=XmlReader.Create(txt,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=4_194_304});
                    var r=XDocument.Load(leitor).Root;
                    if(r?.Name!=Nc+"rpc-reply"||r.Attribute("message-id")?.Value!=mid||r.Descendants(Nc+"rpc-error").Any())throw new InvalidDataException("RPC rejeitada ou resposta inválida.");
                    return r;
                }
                void Ok(XElement operacao)
                {
                    ct.ThrowIfCancellationRequested();
                    if(Rpc(operacao).Element(Nc+"ok")==null)throw new InvalidDataException("RPC sem confirmação.");
                }
                XElement Dados(string armazenamento)=>Rpc(new XElement(Nc+"get-config",new XElement(Nc+"source",new XElement(Nc+armazenamento))))
                    .Element(Nc+"data")??throw new InvalidDataException("Datastore sem resposta.");
                XElement Bloqueio(string acao,string ds)=>new(Nc+acao,new XElement(Nc+"target",new XElement(Nc+ds)));
                bool Limpeza(XElement operacao)
                {
                    if(!cliente.IsConnected)return false;
                    try{return Rpc(operacao).Element(Nc+"ok")!=null;}
                    catch{return false;}
                }
                try
                {
                    string pasta=Path.Combine(CaminhosDeDadosDaPlataforma.DiretorioDeDados,"ncm-netconf",d.Id.ToString("N"));
                    if(Directory.Exists(pasta)&&Directory.EnumerateFiles(pasta,"*-plano.dpapi").Take(100).Count()>=100)
                        throw new InvalidDataException("Limite local de transações atingido.");
                    await cliente.ConnectAsync(ct);
                    var capacidades=cliente.ServerCapabilities;
                    var caps=XDocument.Parse(capacidades.OuterXml).Descendants(Nc+"capability").Select(e=>e.Value.Split('?')[0]).ToHashSet(StringComparer.Ordinal);
                    if(!caps.Contains("urn:ietf:params:netconf:capability:candidate:1.0")||
                       !caps.Contains("urn:ietf:params:netconf:capability:confirmed-commit:1.1")||
                       !(caps.Contains("urn:ietf:params:netconf:capability:validate:1.0")||caps.Contains("urn:ietf:params:netconf:capability:validate:1.1"))||
                       !caps.Contains("urn:ietf:params:netconf:capability:rollback-on-error:1.0"))
                        throw new InvalidDataException("Capacidades obrigatórias não disponíveis.");
                    etapa="Bloqueio de running e candidate";progresso(etapa);
                    Ok(Bloqueio("lock","running"));runningLock=true;
                    Ok(Bloqueio("lock","candidate"));candidateLock=true;
                    ct.ThrowIfCancellationRequested();
                    antes=Dados("running");var candidata=Dados("candidate");
                    if(!XNode.DeepEquals(antes,candidata))throw new InvalidDataException("Candidate contém mudanças externas; operação bloqueada.");
                    etapa="Backup seguro e validação";progresso(etapa);
                    string baseXml=antes.ToString(SaveOptions.DisableFormatting),proposta=config.ToString(SaveOptions.DisableFormatting);
                    Autorizar(d.Id,operador);
                    Guardar(d.Id,id,"plano",new {id,alvo=d.Id,operador,instante=DateTimeOffset.UtcNow,aplicar,planoBackbone,baseXml,proposta,hashBase=Hash(baseXml),hashProposta=Hash(proposta)});
                    auditado=true;editando=true;
                    Ok(new XElement(Nc+"edit-config",new XElement(Nc+"target",new XElement(Nc+"candidate")),
                        new XElement(Nc+"default-operation","merge"),new XElement(Nc+"error-option","rollback-on-error"),config));
                    Ok(new XElement(Nc+"validate",new XElement(Nc+"source",new XElement(Nc+"candidate"))));
                    var esperado=Dados("candidate");
                    if(XNode.DeepEquals(antes,esperado))
                    {
                        encerrado=Limpeza(new XElement(Nc+"discard-changes"));
                        situacao=encerrado?"Validação concluída: nenhuma diferença encontrada.":"Sem diferença; descarte não confirmado.";
                    }
                    else if(!aplicar)
                    {
                        encerrado=Limpeza(new XElement(Nc+"discard-changes"));
                        situacao=encerrado?"Candidate validado e descartado; running não alterado.":"Validação concluída, mas descarte do candidate não confirmado.";
                    }
                    else
                    {
                        Autorizar(d.Id,operador);
                        if(planoBackbone!=null&&planoBackbone.ExpiraUtc<=DateTimeOffset.UtcNow)throw new InvalidDataException("Plano expirou antes do commit.");
                        etapa="Commit provisório (rollback automático em 120 s)";progresso(etapa);
                        tentativaCommit=true;
                        Ok(new XElement(Nc+"commit",new XElement(Nc+"confirmed"),new XElement(Nc+"confirm-timeout","120")));
                        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
                        prazo.CancelAfter(TimeSpan.FromSeconds(65));
                        bool manter=false;
                        try{manter=await confirmar(id).WaitAsync(prazo.Token);}catch(OperationCanceledException){}
                        if(manter&&!ct.IsCancellationRequested)
                        {
                            Autorizar(d.Id,operador);
                            etapa="Verificando running antes de confirmar";progresso(etapa);
                            if(!XNode.DeepEquals(esperado,Dados("running")))throw new InvalidDataException("Running divergiu do candidate validado.");
                            Autorizar(d.Id,operador);
                            ct.ThrowIfCancellationRequested();
                            confirmacaoEnviada=true;
                            Ok(new XElement(Nc+"commit"));
                            encerrado=true;
                            situacao="Commit confirmado pelo equipamento. Valide os serviços afetados.";
                        }
                        else
                        {
                            bool cancelou=Limpeza(new XElement(Nc+"cancel-commit"));
                            bool voltou=cancelou&&XNode.DeepEquals(antes,Dados("running"));
                            encerrado=voltou&&Limpeza(new XElement(Nc+"discard-changes"));
                            situacao=voltou?"Rollback confirmado por leitura do running.":"Rollback solicitado; estado não confirmado. Verifique por acesso de contingência.";
                            if(voltou&&!encerrado)situacao+=" Candidate não confirmado.";
                        }
                    }
                }
                catch(Exception)
                {
                    if(tentativaCommit)
                    {
                        if(confirmacaoEnviada)situacao="Confirmação enviada, resposta não verificada. Estado indeterminado; confira o running por acesso de contingência.";
                        else
                        {
                            bool cancelou=Limpeza(new XElement(Nc+"cancel-commit"));
                            bool voltou=false;
                            try{voltou=cancelou&&antes is not null&&XNode.DeepEquals(antes,Dados("running"));}catch{}
                            if(voltou){encerrado=Limpeza(new XElement(Nc+"discard-changes"));situacao="Rollback confirmado por leitura do running.";}
                            else situacao="Sessão interrompida ou resposta incerta; rollback automático esperado pelo protocolo. Verificação independente obrigatória.";
                        }
                    }
                    else
                    {
                        bool descartado=!editando||Limpeza(new XElement(Nc+"discard-changes"));
                        encerrado=descartado;
                        situacao="Interrompido na etapa: "+etapa+". Running não recebeu commit. "+(descartado?"":"Candidate não confirmado; confira antes de nova alteração.");
                    }
                }
                finally
                {
                    if(candidateLock)
                    {
                        if(editando&&!tentativaCommit&&!encerrado)Limpeza(new XElement(Nc+"discard-changes"));
                        if(!Limpeza(Bloqueio("unlock","candidate")))situacao+=" Liberação do candidate não confirmada.";
                    }
                    if(runningLock&&!Limpeza(Bloqueio("unlock","running")))situacao+=" Liberação do running não confirmada.";
                    if(auditado)
                    {
                        try{Guardar(d.Id,id,"resultado",new {id,alvo=d.Id,operador,instante=DateTimeOffset.UtcNow,situacao});resultadoGravado=true;}catch{}
                    }
                }
                if(auditado&&!resultadoGravado)situacao+=" Resultado da auditoria não gravado; plano protegido preservado.";
                return new ResultadoNetconf(id,situacao);
            },ct);
        }
        finally{Exclusiva.Release();}
    }
}
