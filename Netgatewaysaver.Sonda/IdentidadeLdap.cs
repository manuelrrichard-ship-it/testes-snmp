using System.Formats.Asn1;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;

namespace Netgatewaysaver.Sonda;

internal sealed record ConfiguracaoLdap(string Host,int Porta,string BaseDn,string ContaConsulta,string AtributoUsuario,string AtributoGrupos,RegraCorporativa[] Regras);
internal sealed class IdentidadeLdap(ConfiguracaoLdap config,string senhaConsulta)
{
    private enum Escopo {Subarvore=2}
    private enum Alias {Nunca=0}
    private static readonly UTF8Encoding Utf8=new(false,true);
    private static bool Texto(string? s,int limite)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=limite&&!s.Any(char.IsControl);
    internal static IdentidadeLdap Criar(ConfiguracaoLdap c)
    {
        string? senha=Environment.GetEnvironmentVariable("NGS_API_LDAP_SEGREDO");
        if(Uri.CheckHostName(c.Host)!=UriHostNameType.Dns||c.Porta is <1 or >65535||
            !Texto(c.BaseDn,2048)||!Texto(c.ContaConsulta,2048)||!Texto(senha,4096)||
            !Regex.IsMatch(c.AtributoUsuario??"",@"\A[A-Za-z][A-Za-z0-9-]{0,63}\z")||
            !Regex.IsMatch(c.AtributoGrupos??"",@"\A[A-Za-z][A-Za-z0-9-]{0,63}\z"))throw new InvalidDataException("Configuração LDAPS inválida.");
        RegraCorporativa.Validar(c.Regras);
        return new(c,senha!);
    }
    private async Task ConectarAsync(TcpClient cliente,CancellationToken ct)
        =>await cliente.ConnectAsync(config.Host,config.Porta,ct);
    private Task AutenticarTlsAsync(SslStream tls,CancellationToken ct)=>tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions{
        TargetHost=config.Host,EnabledSslProtocols=SslProtocols.Tls12|SslProtocols.Tls13,
        CertificateRevocationCheckMode=X509RevocationMode.Online},ct);
    private static async Task VincularAsync(Stream tls,string dn,string senha,CancellationToken ct)
    {
        if(!Texto(dn,2048)||string.IsNullOrEmpty(senha)||senha.Length>4096||senha.Contains('\0'))throw new InvalidDataException();
        var segredo=Utf8.GetBytes(senha);
        byte[] pedido;
        try{pedido=ServicosAutenticados.Ldap(1,ServicosAutenticados.Aplicacao(0),w=>{
            w.WriteInteger(3);w.WriteOctetString(Utf8.GetBytes(dn));
            w.WriteOctetString(segredo,new Asn1Tag(TagClass.ContextSpecific,0));
        });}
        finally{System.Security.Cryptography.CryptographicOperations.ZeroMemory(segredo);}
        try{await tls.WriteAsync(pedido,ct);}
        finally{System.Security.Cryptography.CryptographicOperations.ZeroMemory(pedido);}
        var resposta=await ServicosAutenticados.QuadroAsync(tls,ct);
        if(resposta.ReadInteger()!=1)throw new InvalidDataException();
        ServicosAutenticados.Sucesso(resposta,1);
    }
    internal async Task<ApiDeOperacao.Chave?> AutorizarAsync(string usuario,string senha,CancellationToken ct)
    {
        if(!Texto(usuario,256)||string.IsNullOrEmpty(senha)||senha.Length>4096||senha.Contains('\0'))return null;
        using var cliente=new TcpClient();
        await ConectarAsync(cliente,ct);
        using var tls=new SslStream(cliente.GetStream());
        await AutenticarTlsAsync(tls,ct);
        await VincularAsync(tls,config.ContaConsulta,senhaConsulta,ct);
        var eq=new Asn1Tag(TagClass.ContextSpecific,3,true);
        var pedido=ServicosAutenticados.Ldap(2,ServicosAutenticados.Aplicacao(3),w=>{
            w.WriteOctetString(Utf8.GetBytes(config.BaseDn));w.WriteEnumeratedValue(Escopo.Subarvore);
            w.WriteEnumeratedValue(Alias.Nunca);w.WriteInteger(2);w.WriteInteger(5);w.WriteBoolean(false);
            w.PushSequence(eq);w.WriteOctetString(Utf8.GetBytes(config.AtributoUsuario));w.WriteOctetString(Utf8.GetBytes(usuario));w.PopSequence(eq);
            w.PushSequence();w.WriteOctetString(Utf8.GetBytes(config.AtributoGrupos));w.PopSequence();
        });
        await tls.WriteAsync(pedido,ct);
        string? dn=null;var grupos=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool completo=false;
        for(int i=0;i<4;i++)
        {
            var msg=await ServicosAutenticados.QuadroAsync(tls,ct);
            if(msg.ReadInteger()!=2)throw new InvalidDataException();
            if(msg.PeekTag().HasSameClassAndValue(ServicosAutenticados.Aplicacao(4)))
            {
                if(dn!=null)return null;
                var entrada=msg.ReadSequence(ServicosAutenticados.Aplicacao(4));
                dn=Utf8.GetString(entrada.ReadOctetString());
                if(!Texto(dn,2048))return null;
                var atributos=entrada.ReadSequence();
                while(atributos.HasData)
                {
                    var atributo=atributos.ReadSequence();string nome=Utf8.GetString(atributo.ReadOctetString());
                    var valores=atributo.ReadSetOf(skipSortOrderValidation:true);
                    if(!nome.Equals(config.AtributoGrupos,StringComparison.OrdinalIgnoreCase))return null;
                    while(valores.HasData)
                    {
                        string grupo=Utf8.GetString(valores.ReadOctetString());
                        if(!Texto(grupo,2048)||grupos.Count>=256)return null;
                        grupos.Add(grupo);
                    }
                    atributo.ThrowIfNotEmpty();
                }
                entrada.ThrowIfNotEmpty();
            }
            else if(msg.PeekTag().HasSameClassAndValue(ServicosAutenticados.Aplicacao(5)))
            {ServicosAutenticados.Sucesso(msg,5);completo=true;break;}
            else return null;
        }
        if(!completo||dn==null)return null;
        var chave=RegraCorporativa.Resolver(config.Regras,"ldap",config.Host,dn,grupos,DateTimeOffset.UtcNow.AddMinutes(10),StringComparer.OrdinalIgnoreCase);
        if(chave==null)return null;
        using var usuarioTcp=new TcpClient();
        await ConectarAsync(usuarioTcp,ct);
        using var usuarioTls=new SslStream(usuarioTcp.GetStream());
        await AutenticarTlsAsync(usuarioTls,ct);
        await VincularAsync(usuarioTls,dn,senha,ct);
        return chave;
    }
}
