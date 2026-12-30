using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using Microsoft.AspNetCore.Http;

namespace Netgatewaysaver.Sonda;

internal sealed record ConfiguracaoSaml(string Entidade,string Emissor,string Sso,string Certificado,string AtributoGrupos,RegraCorporativa[] Regras,string Assinatura="resposta",string[]? CertificadosAdicionais=null,string? CertificadoRequisicao=null,bool ForcarAutenticacao=false,string? CertificadoCriptografia=null,bool ExigirCriptografia=false);

internal sealed class IdentidadeSaml : IDisposable
{
    private const string P="urn:oasis:names:tc:SAML:2.0:protocol",A="urn:oasis:names:tc:SAML:2.0:assertion",
        D="http://www.w3.org/2000/09/xmldsig#";
    private readonly ConfiguracaoSaml config;
    private readonly Uri sso,acs;
    private readonly X509Certificate2[] certificados;
    private readonly X509Certificate2? assinaturaRequisicao;
    private readonly SamlCriptografia? criptografia;
    private IdentidadeSaml(ConfiguracaoSaml config,Uri sso,Uri acs,X509Certificate2[] certificados,X509Certificate2? assinaturaRequisicao,SamlCriptografia? criptografia)
    {this.config=config;this.sso=sso;this.acs=acs;this.certificados=certificados;this.assinaturaRequisicao=assinaturaRequisicao;this.criptografia=criptografia;}
    private static bool Texto(string? s,int max)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=max&&!s.Any(char.IsControl);
    internal static IdentidadeSaml Criar(ConfiguracaoSaml c,Uri portal)
    {
        if(!Texto(c.Entidade,2048)||!Texto(c.Emissor,2048)||!Texto(c.AtributoGrupos,512)||
            !Uri.TryCreate(c.Sso,UriKind.Absolute,out var sso)||sso.Scheme!="https"||sso.UserInfo!=""||sso.Query!=""||sso.Fragment!=""||
            !Texto(c.Certificado,2048)||new FileInfo(c.Certificado).Length>65536)
            throw new InvalidDataException("Configuração SAML inválida.");
        RegraCorporativa.Validar(c.Regras);
        if(c.Assinatura is not ("resposta" or "declaracao" or "ambas" or "qualquer")||c.CertificadosAdicionais is {Length:>2})throw new InvalidDataException();
        var certificados=new List<X509Certificate2>();
        X509Certificate2? assinatura=null;
        SamlCriptografia? criptografia=null;
        try
        {
            foreach(var caminho in new[]{c.Certificado}.Concat(c.CertificadosAdicionais??[]))
            {
                if(!Texto(caminho,2048)||new FileInfo(caminho).Length>65536)throw new InvalidDataException();
                var cert=X509CertificateLoader.LoadCertificateFromFile(caminho);
                certificados.Add(cert);
                using var rsa=cert.GetRSAPublicKey();
                if(cert.HasPrivateKey||rsa==null||rsa.KeySize<2048)throw new InvalidDataException("Certificado de assinatura RSA inválido.");
            }
            if(c.CertificadoRequisicao!=null)
            {
                string? senha=Environment.GetEnvironmentVariable("NGS_SAML_REQUISICAO_SENHA");
                if(!Texto(c.CertificadoRequisicao,2048)||new FileInfo(c.CertificadoRequisicao).Length>1048576||!Texto(senha,1024))
                    throw new InvalidDataException("Configure PFX e senha local de assinatura de requisições SAML.");
                assinatura=X509CertificateLoader.LoadPkcs12FromFile(c.CertificadoRequisicao,senha,X509KeyStorageFlags.EphemeralKeySet);
                using var rsa=assinatura.GetRSAPrivateKey();
                if(rsa==null||rsa.KeySize<2048||!Vigente(assinatura))
                    throw new InvalidDataException("Certificado privado RSA inválido.");
                if(assinatura.Extensions.OfType<X509KeyUsageExtension>().Any(e=>!e.KeyUsages.HasFlag(X509KeyUsageFlags.DigitalSignature)))
                    throw new InvalidDataException("Certificado não habilitado para assinatura.");
            }
            if(c.CertificadoCriptografia!=null)
            {
                criptografia=SamlCriptografia.Abrir(c.CertificadoCriptografia);
                Exigir(assinatura==null||!string.Equals(assinatura.Thumbprint,criptografia.Thumbprint,StringComparison.OrdinalIgnoreCase));
            }
            Exigir(!c.ExigirCriptografia||criptografia!=null);
            return new(c,sso,new Uri(portal,"corporativo/saml/retorno"),certificados.ToArray(),assinatura,criptografia);
        }
        catch
        {
            foreach(var cert in certificados)cert.Dispose();
            assinatura?.Dispose();
            criptografia?.Dispose();
            throw;
        }
    }
    private static bool Vigente(X509Certificate2 cert)=>DateTime.UtcNow>=cert.NotBefore.ToUniversalTime()&&DateTime.UtcNow<cert.NotAfter.ToUniversalTime();
    internal bool Origem(HttpRequest req)=>string.Equals(req.Headers.Origin.ToString(),sso.GetLeftPart(UriPartial.Authority),StringComparison.OrdinalIgnoreCase);
    internal string Iniciar(string id,string estado)
    {
        var sb=new StringBuilder();
        using(var w=XmlWriter.Create(sb,new XmlWriterSettings{OmitXmlDeclaration=true}))
        {
            w.WriteStartElement("samlp","AuthnRequest",P);
            w.WriteAttributeString("ID",id);w.WriteAttributeString("Version","2.0");
            w.WriteAttributeString("IssueInstant",DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fff'Z'",CultureInfo.InvariantCulture));
            w.WriteAttributeString("Destination",sso.AbsoluteUri);
            if(config.ForcarAutenticacao)w.WriteAttributeString("ForceAuthn","true");
            w.WriteAttributeString("AssertionConsumerServiceURL",acs.AbsoluteUri);
            w.WriteAttributeString("ProtocolBinding","urn:oasis:names:tc:SAML:2.0:bindings:HTTP-POST");
            w.WriteElementString("saml","Issuer",A,config.Entidade);w.WriteEndElement();
        }
        using var ms=new MemoryStream();
        using(var zip=new DeflateStream(ms,CompressionLevel.Optimal,true))zip.Write(Encoding.UTF8.GetBytes(sb.ToString()));
        string consulta="SAMLRequest="+Uri.EscapeDataString(Convert.ToBase64String(ms.ToArray()))+"&RelayState="+Uri.EscapeDataString(estado);
        if(assinaturaRequisicao!=null)
        {
            Exigir(Vigente(assinaturaRequisicao));
            consulta+="&SigAlg="+Uri.EscapeDataString("http://www.w3.org/2001/04/xmldsig-more#rsa-sha256");
            using var rsa=assinaturaRequisicao.GetRSAPrivateKey()??throw new InvalidDataException();
            byte[] assinatura=rsa.SignData(Encoding.ASCII.GetBytes(consulta),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            consulta+="&Signature="+Uri.EscapeDataString(Convert.ToBase64String(assinatura));
        }
        return sso.AbsoluteUri+"?"+consulta;
    }
    private static XmlElement[] Filhos(XmlElement e,string nome,string ns)=>e.ChildNodes.OfType<XmlElement>().Where(x=>x.LocalName==nome&&x.NamespaceURI==ns).ToArray();
    private static XmlElement Um(XmlElement e,string nome,string ns)=>Filhos(e,nome,ns) is [var unico]?unico:throw new InvalidDataException("Elemento SAML ausente ou duplicado.");
    private static string Valor(XmlElement e,int max)
    {
        if(e.ChildNodes.OfType<XmlElement>().Any()||!Texto(e.InnerText,max))throw new InvalidDataException();
        return e.InnerText;
    }
    private static DateTimeOffset Data(string s)
    {
        if(!s.EndsWith('Z')||!DateTimeOffset.TryParseExact(s,["yyyy-MM-dd'T'HH:mm:ss'Z'","yyyy-MM-dd'T'HH:mm:ss.FFFFFFF'Z'"],
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out var data))throw new InvalidDataException();
        return data;
    }
    private static void Exigir(bool ok){if(!ok)throw new InvalidDataException("Resposta SAML incompatível.");}
    private static bool Canonico(string? s)=>s is "http://www.w3.org/2001/10/xml-exc-c14n#" or "http://www.w3.org/TR/2001/REC-xml-c14n-20010315";
    private sealed class AssinaturaRestrita(XmlDocument documento,XmlElement alvo,string identificador):SignedXml(documento)
    {
        public override XmlElement? GetIdElement(XmlDocument? document,string idValue)=>
            ReferenceEquals(document,documento)&&idValue==identificador?alvo:null;
    }

    private void Verificar(XmlDocument doc,XmlElement elemento,XmlElement assinatura,DateTimeOffset agora)
    {
        var id=elemento.GetAttribute("ID");
        Exigir(Regex.IsMatch(id,@"\A[A-Za-z_][A-Za-z0-9._-]{0,255}\z")&&Filhos(assinatura,"Object",D).Length==0);
        var signed=new AssinaturaRestrita(doc,elemento,id){Resolver=null};signed.LoadXml(assinatura);
        var info=signed.SignedInfo??throw new InvalidDataException();
        Exigir(Canonico(info.CanonicalizationMethod)&&info.SignatureMethod is
            "http://www.w3.org/2001/04/xmldsig-more#rsa-sha256" or "http://www.w3.org/2001/04/xmldsig-more#rsa-sha384" or "http://www.w3.org/2001/04/xmldsig-more#rsa-sha512");
        Exigir(info.References.Count==1&&info.References[0] is Reference);
        var referencia=(Reference)info.References[0]!;
        Exigir(referencia.Uri=="#"+id&&referencia.DigestMethod is
            "http://www.w3.org/2001/04/xmlenc#sha256" or "http://www.w3.org/2001/04/xmldsig-more#sha384" or "http://www.w3.org/2001/04/xmlenc#sha512");
        Exigir(referencia.TransformChain.Count==2&&referencia.TransformChain[0].Algorithm==SignedXml.XmlDsigEnvelopedSignatureTransformUrl&&Canonico(referencia.TransformChain[1].Algorithm));
        Exigir(certificados.Any(cert=>agora>=cert.NotBefore.ToUniversalTime()&&agora<cert.NotAfter.ToUniversalTime()&&signed.CheckSignature(cert,true)));
    }

    private static void VerificarIds(XmlDocument doc,HashSet<string> ids)
    {
        foreach(XmlElement e in doc.GetElementsByTagName("*"))
            foreach(XmlAttribute attr in e.Attributes)
                if(attr.LocalName.Equals("id",StringComparison.OrdinalIgnoreCase))
                    Exigir(ids.Add(attr.Value)&&(attr.Name=="ID"||attr.Name=="Id"&&(e.NamespaceURI is SamlCriptografia.X or SamlCriptografia.X11))&&
                        Regex.IsMatch(attr.Value,@"\A[A-Za-z_][A-Za-z0-9._-]{0,255}\z"));
    }
    internal string Metadados()
    {
        const string md="urn:oasis:names:tc:SAML:2.0:metadata";
        var sb=new StringBuilder();
        using(var w=XmlWriter.Create(sb,new XmlWriterSettings{OmitXmlDeclaration=true}))
        {
            w.WriteStartElement("md","EntityDescriptor",md);w.WriteAttributeString("entityID",config.Entidade);
            w.WriteStartElement("md","SPSSODescriptor",md);w.WriteAttributeString("protocolSupportEnumeration",P);
            w.WriteAttributeString("AuthnRequestsSigned",assinaturaRequisicao==null?"false":"true");
            w.WriteAttributeString("WantAssertionsSigned",(config.Assinatura is "declaracao" or "ambas")?"true":"false");
            void Chave(string uso,string cer)
            {
                w.WriteStartElement("md","KeyDescriptor",md);w.WriteAttributeString("use",uso);
                w.WriteStartElement("ds","KeyInfo",D);w.WriteStartElement("ds","X509Data",D);
                w.WriteElementString("ds","X509Certificate",D,cer);
                w.WriteEndElement();w.WriteEndElement();w.WriteEndElement();
            }
            if(assinaturaRequisicao!=null)Chave("signing",Convert.ToBase64String(assinaturaRequisicao.RawData));
            if(criptografia!=null)Chave("encryption",criptografia.CertificadoPublico);
            w.WriteStartElement("md","AssertionConsumerService",md);
            w.WriteAttributeString("Binding","urn:oasis:names:tc:SAML:2.0:bindings:HTTP-POST");
            w.WriteAttributeString("Location",acs.AbsoluteUri);w.WriteAttributeString("index","0");w.WriteAttributeString("isDefault","true");
            w.WriteEndElement();w.WriteEndElement();w.WriteEndElement();
        }
        return sb.ToString();
    }

    internal ApiDeOperacao.Chave? Validar(string resposta,string pedido)
    {
        Exigir(resposta.Length is >=1 and <=240000);
        var doc=SamlCriptografia.LerXml(Convert.FromBase64String(resposta));
        var raiz=doc.DocumentElement??throw new InvalidDataException();
        Exigir(raiz.LocalName=="Response"&&raiz.NamespaceURI==P&&raiz.GetAttribute("Version")=="2.0");
        var id=raiz.GetAttribute("ID");
        Exigir(Regex.IsMatch(id,@"\A[A-Za-z_][A-Za-z0-9._-]{0,255}\z"));
        var ids=new HashSet<string>(StringComparer.Ordinal);
        VerificarIds(doc,ids);
        int cifradas=doc.GetElementsByTagName("EncryptedAssertion",A).Count;
        int abertas=doc.GetElementsByTagName("Assertion",A).Count;
        Exigir((cifradas==1&&abertas==0&&criptografia!=null)||(cifradas==0&&abertas==1&&!config.ExigirCriptografia));
        var assinaturasResposta=Filhos(raiz,"Signature",D);
        Exigir(assinaturasResposta.Length<=1);
        bool respostaAssinada=assinaturasResposta.Length==1;
        var agora=DateTimeOffset.UtcNow;
        if(cifradas==1)Exigir(respostaAssinada&&doc.GetElementsByTagName("Signature",D).Count==1);
        if(respostaAssinada)Verificar(doc,raiz,assinaturasResposta[0],agora);
        Exigir(raiz.GetAttribute("Destination")==acs.AbsoluteUri&&raiz.GetAttribute("InResponseTo")==pedido&&
            Valor(Um(raiz,"Issuer",A),2048)==config.Emissor);
        var emitido=Data(raiz.GetAttribute("IssueInstant"));
        Exigir(emitido>=agora.AddMinutes(-5)&&emitido<=agora.AddSeconds(60));
        var status=Um(raiz,"Status",P);
        Exigir(Um(status,"StatusCode",P).GetAttribute("Value")=="urn:oasis:names:tc:SAML:2.0:status:Success");
        XmlDocument docDeclaracao=doc;
        XmlElement assertion;
        if(cifradas==1)
        {
            docDeclaracao=criptografia!.Descriptografar(Um(raiz,"EncryptedAssertion",A));
            VerificarIds(docDeclaracao,ids);
            assertion=docDeclaracao.DocumentElement!;
        }
        else assertion=Um(raiz,"Assertion",A);
        var assinaturasDeclaracao=Filhos(assertion,"Signature",D);
        Exigir(assinaturasDeclaracao.Length<=1&&docDeclaracao.GetElementsByTagName("Signature",D).Count==
            assinaturasDeclaracao.Length+(cifradas==0?assinaturasResposta.Length:0));
        bool declaracaoAssinada=assinaturasDeclaracao.Length==1;
        Exigir(config.Assinatura switch
        {
            "resposta"=>respostaAssinada,"declaracao"=>declaracaoAssinada,"ambas"=>respostaAssinada&&declaracaoAssinada,
            "qualquer"=>respostaAssinada||declaracaoAssinada,_=>false
        });
        if(declaracaoAssinada)Verificar(docDeclaracao,assertion,assinaturasDeclaracao[0],agora);
        Exigir(assertion.GetAttribute("Version")=="2.0"&&Regex.IsMatch(assertion.GetAttribute("ID"),@"\A[A-Za-z_][A-Za-z0-9._-]{0,255}\z")&&
            Valor(Um(assertion,"Issuer",A),2048)==config.Emissor);
        var emitida=Data(assertion.GetAttribute("IssueInstant"));
        Exigir(emitida>=agora.AddMinutes(-5)&&emitida<=agora.AddSeconds(60));
        var cond=Um(assertion,"Conditions",A);
        var antes=Data(cond.GetAttribute("NotBefore"));var ate=Data(cond.GetAttribute("NotOnOrAfter"));
        Exigir(antes<=agora.AddSeconds(60)&&ate>agora&&ate>antes&&ate<=agora.AddHours(2));
        var audiencias=Filhos(cond,"AudienceRestriction",A);
        Exigir(audiencias.Length>=1&&cond.ChildNodes.OfType<XmlElement>().All(x=>x.NamespaceURI==A&&x.LocalName is "AudienceRestriction" or "OneTimeUse"));
        foreach(var audiencia in audiencias)Exigir(Filhos(audiencia,"Audience",A).Any(x=>Valor(x,2048)==config.Entidade));
        var sujeito=Um(assertion,"Subject",A);
        var nome=Valor(Um(sujeito,"NameID",A),2048);
        var confirmacao=Um(sujeito,"SubjectConfirmation",A);
        Exigir(confirmacao.GetAttribute("Method")=="urn:oasis:names:tc:SAML:2.0:cm:bearer");
        var dados=Um(confirmacao,"SubjectConfirmationData",A);
        var ateConfirmacao=Data(dados.GetAttribute("NotOnOrAfter"));
        Exigir(dados.GetAttribute("Recipient")==acs.AbsoluteUri&&dados.GetAttribute("InResponseTo")==pedido&&
            !dados.HasAttribute("NotBefore")&&!dados.HasAttribute("Address")&&ateConfirmacao>agora);
        var auth=Um(assertion,"AuthnStatement",A);
        Exigir(Data(auth.GetAttribute("AuthnInstant"))<=agora.AddSeconds(60));
        if(auth.HasAttribute("SessionNotOnOrAfter"))
        {var fim=Data(auth.GetAttribute("SessionNotOnOrAfter"));Exigir(fim>agora);if(fim<ate)ate=fim;}
        if(ateConfirmacao<ate)ate=ateConfirmacao;
        if(agora.AddMinutes(10)<ate)ate=agora.AddMinutes(10);
        var grupos=new HashSet<string>(StringComparer.Ordinal);
        foreach(var statement in Filhos(assertion,"AttributeStatement",A))
            foreach(var attr in Filhos(statement,"Attribute",A).Where(x=>x.GetAttribute("Name")==config.AtributoGrupos))
                foreach(var valor in Filhos(attr,"AttributeValue",A))
                {Exigir(grupos.Count<256);grupos.Add(Valor(valor,2048));}
        return RegraCorporativa.Resolver(config.Regras,"saml",config.Emissor,nome,grupos,ate,StringComparer.Ordinal);
    }
    public void Dispose(){foreach(var cert in certificados)cert.Dispose();assinaturaRequisicao?.Dispose();criptografia?.Dispose();}
}
