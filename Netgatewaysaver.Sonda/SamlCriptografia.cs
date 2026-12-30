using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;

namespace Netgatewaysaver.Sonda;

internal sealed class SamlCriptografia : IDisposable
{
    internal const string X="http://www.w3.org/2001/04/xmlenc#",X11="http://www.w3.org/2009/xmlenc11#";
    private const string A="urn:oasis:names:tc:SAML:2.0:assertion",D="http://www.w3.org/2000/09/xmldsig#";
    private readonly X509Certificate2 certificado;
    internal string CertificadoPublico=>Convert.ToBase64String(certificado.RawData);
    internal string Thumbprint=>certificado.Thumbprint;
    private SamlCriptografia(X509Certificate2 certificado)=>this.certificado=certificado;
    private static void Exigir(bool ok){if(!ok)throw new InvalidDataException("Declaração SAML cifrada incompatível.");}
    private static XmlElement[] Filhos(XmlElement e)=>e.ChildNodes.OfType<XmlElement>().ToArray();
    private static XmlElement Um(XmlElement e,string nome,string ns)=>Filhos(e).Where(x=>x.LocalName==nome&&x.NamespaceURI==ns).ToArray() is [var unico]?unico:throw new InvalidDataException();
    private static bool E(XmlElement e,string nome,string ns)=>e.LocalName==nome&&e.NamespaceURI==ns;
    private static bool Vigente(X509Certificate2 c)=>DateTime.UtcNow>=c.NotBefore.ToUniversalTime()&&DateTime.UtcNow<c.NotAfter.ToUniversalTime();
    internal static SamlCriptografia Abrir(string caminho)
    {
        string? senha=Environment.GetEnvironmentVariable("NGS_SAML_CRIPTOGRAFIA_SENHA");
        Exigir(!string.IsNullOrWhiteSpace(caminho)&&caminho.Length<=2048&&!caminho.Any(char.IsControl)&&new FileInfo(caminho).Length<=1048576&&
            senha is {Length:>=1 and <=1024}&&!senha.Any(char.IsControl)&&AesGcm.IsSupported);
        var cert=X509CertificateLoader.LoadPkcs12FromFile(caminho,senha,X509KeyStorageFlags.EphemeralKeySet);
        try
        {
            using var rsa=cert.GetRSAPrivateKey();
            Exigir(rsa!=null&&rsa.KeySize is >=2048 and <=8192&&Vigente(cert)&&
                !cert.Extensions.OfType<X509KeyUsageExtension>().Any(e=>!e.KeyUsages.HasFlag(X509KeyUsageFlags.KeyEncipherment)));
            return new(cert);
        }
        catch{cert.Dispose();throw;}
    }

    private static byte[] Cifra(XmlElement elemento,int max)
    {
        var dados=Um(elemento,"CipherData",X);
        var valor=Um(dados,"CipherValue",X);
        Exigir(Filhos(dados).Length==1&&Filhos(valor).Length==0&&valor.InnerText.Length<=max*2);
        byte[] b=Convert.FromBase64String(valor.InnerText);
        Exigir(b.Length>0&&b.Length<=max);
        return b;
    }

    internal static XmlDocument LerXml(byte[] bytes)
    {
        Exigir(bytes.Length is >=1 and <=262144);
        var doc=new XmlDocument{PreserveWhitespace=true,XmlResolver=null};
        using var stream=new MemoryStream(bytes,false);
        using var leitor=XmlReader.Create(stream,new XmlReaderSettings{DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,
            MaxCharactersInDocument=262144,MaxCharactersFromEntities=1024});
        doc.Load(leitor);
        return doc;
    }

    internal XmlDocument Descriptografar(XmlElement wrapper)
    {
        Exigir(Vigente(certificado)&&E(wrapper,"EncryptedAssertion",A));
        var dados=Um(wrapper,"EncryptedData",X);
        Exigir(Filhos(wrapper).Length==1&&dados.GetAttribute("Type")==X+"Element"&&Filhos(dados).Length==3);
        var metodo=Um(dados,"EncryptionMethod",X);
        string algoritmo=metodo.GetAttribute("Algorithm");
        int tamanho=algoritmo switch{X11+"aes128-gcm"=>16,X11+"aes256-gcm"=>32,_=>0};
        Exigir(tamanho>0&&Filhos(metodo).Length==0);
        var keyInfo=Um(dados,"KeyInfo",D);
        var chave=Um(keyInfo,"EncryptedKey",X);
        Exigir(Filhos(keyInfo).Length==1&&Filhos(chave).All(e=>E(e,"EncryptionMethod",X)||E(e,"CipherData",X)||E(e,"KeyInfo",D))&&
            Filhos(chave).Length is 2 or 3&&Filhos(chave).Count(e=>E(e,"KeyInfo",D))<=1);
        foreach(var info in Filhos(chave).Where(e=>E(e,"KeyInfo",D)))
            Exigir(Filhos(info).All(e=>E(e,"KeyName",D)||E(e,"X509Data",D))&&
                info.GetElementsByTagName("RetrievalMethod",D).Count==0&&info.GetElementsByTagName("KeyInfoReference","http://www.w3.org/2009/xmldsig11#").Count==0);
        var transporte=Um(chave,"EncryptionMethod",X);
        Exigir(transporte.GetAttribute("Algorithm")==X11+"rsa-oaep"&&Filhos(transporte).Length==2);
        var digest=Um(transporte,"DigestMethod",D);var mgf=Um(transporte,"MGF",X11);
        Exigir(digest.GetAttribute("Algorithm")==X+"sha256"&&mgf.GetAttribute("Algorithm")==X11+"mgf1sha256"&&
            Filhos(digest).Length==0&&Filhos(mgf).Length==0);
        using var rsa=certificado.GetRSAPrivateKey()??throw new InvalidDataException();
        byte[] chaveCifrada=Cifra(chave,1024);
        Exigir(chaveCifrada.Length==rsa.KeySize/8);
        byte[] cifrado=Cifra(dados,196608);
        Exigir(cifrado.Length>28);
        byte[]? chaveClara=null,claro=null;
        try
        {
            chaveClara=rsa.Decrypt(chaveCifrada,RSAEncryptionPadding.OaepSHA256);
            Exigir(chaveClara.Length==tamanho);
            claro=new byte[cifrado.Length-28];
            using var aes=new AesGcm(chaveClara,16);
            aes.Decrypt(cifrado.AsSpan(0,12),cifrado.AsSpan(12,claro.Length),cifrado.AsSpan(cifrado.Length-16),claro);
            var doc=LerXml(claro);
            Exigir(doc.DocumentElement is {} raiz&&E(raiz,"Assertion",A)&&doc.GetElementsByTagName("Assertion",A).Count==1&&
                doc.GetElementsByTagName("EncryptedAssertion",A).Count==0&&doc.GetElementsByTagName("EncryptedData",X).Count==0);
            return doc;
        }
        finally
        {
            if(chaveClara!=null)CryptographicOperations.ZeroMemory(chaveClara);
            if(claro!=null)CryptographicOperations.ZeroMemory(claro);
        }
    }
    public void Dispose()=>certificado.Dispose();
}
