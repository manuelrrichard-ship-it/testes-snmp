using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Netgatewaysaver.PostgreSql;
using Npgsql;
using NpgsqlTypes;

namespace Netgatewaysaver.Sonda;

internal sealed record EnvelopeDeCredencial(string Chave,string Nonce,string Cifra,string Tag);
internal sealed record PublicacaoDeCredencial(string Pop,string No,string Nome,long Revisao,EnvelopeDeCredencial? Envelope);

internal sealed class CofreRemoto : IDisposable
{
    private readonly PlanoDeColeta plano;
    private readonly RSA rsa;
    private readonly HashSet<string> permitidos;
    private static bool NomeValido(string? nome)=>nome!=null&&nome!="NGS_CRED_BANCO"&&
        Regex.IsMatch(nome,@"\ANGS_CRED_[A-Z0-9_]{1,80}\z");
    private static bool NoValido(string? no)=>no!=null&&Regex.IsMatch(no,@"\A[A-Za-z0-9._-]{1,64}\z");

    private CofreRemoto(PlanoDeColeta plano,RSA rsa,HashSet<string> permitidos)
    {this.plano=plano;this.rsa=rsa;this.permitidos=permitidos;Limpar();}

    private static byte[] Contexto(PublicacaoDeCredencial p,long revisao)=>Encoding.UTF8.GetBytes(
        FormattableString.Invariant($"NGS-COFRE-v1\n{p.Pop}\n{p.No}\n{p.Nome}\n{revisao}"));
    internal static void Validar(PublicacaoDeCredencial p)
    {
        if(!RepositorioDeSondas.Valido(p.Pop)||p.Pop=="local"||!NoValido(p.No)||!NomeValido(p.Nome)||
            p.Revisao<0||p.Revisao>=long.MaxValue-1)throw new InvalidDataException("Destino ou revisão inválidos.");
        if(p.Envelope is {} e)
        {
            if(e.Chave is not {Length:512}||e.Nonce is not {Length:16}||e.Tag is not {Length:24}||
                e.Cifra is not {Length:>=4 and <=10924})throw new InvalidDataException("Envelope inválido.");
            if(Convert.FromBase64String(e.Chave).Length!=384||Convert.FromBase64String(e.Nonce).Length!=12||
                Convert.FromBase64String(e.Tag).Length!=16||Convert.FromBase64String(e.Cifra).Length is <1 or >8192)
                throw new InvalidDataException("Envelope inválido.");
        }
    }
    internal static async Task<object> ListarAsync(NpgsqlDataSource fonte,string pop,CancellationToken ct)
    {
        if(!RepositorioDeSondas.Valido(pop)||pop=="local")throw new InvalidDataException();
        await using var cmd=fonte.CreateCommand("""
            SELECT c.no,c.nome,c.revisao,c.envelope IS NOT NULL,c.atualizado,a.revisao,a.estado,a.instante
            FROM ngs.cofre_pop c LEFT JOIN ngs.cofre_confirmacoes a USING(pop,no,nome)
            WHERE c.pop=$1 ORDER BY c.no,c.nome LIMIT 5000
            """);
        cmd.Parameters.AddWithValue(pop);
        await using var r=await cmd.ExecuteReaderAsync(ct);
        var lista=new List<object>();
        while(await r.ReadAsync(ct))lista.Add(new {no=r.GetString(0),nome=r.GetString(1),revisao=r.GetInt64(2),ativo=r.GetBoolean(3),atualizado=r.GetDateTime(4),
            confirmada=r.IsDBNull(5)?(long?)null:r.GetInt64(5),estado=r.IsDBNull(6)?null:r.GetString(6),
            confirmadaEm=r.IsDBNull(7)?(DateTime?)null:r.GetDateTime(7)});
        return lista;
    }
    internal static async Task PublicarAsync(NpgsqlDataSource fonte,PublicacaoDeCredencial p,CancellationToken ct)
    {
        Validar(p);
        await using var cmd=fonte.CreateCommand("""
            INSERT INTO ngs.cofre_pop(pop,no,nome,revisao,envelope)
            SELECT $1,$2,$3,1,$5 WHERE $4=0 OR EXISTS(SELECT 1 FROM ngs.cofre_pop WHERE pop=$1 AND no=$2 AND nome=$3)
            ON CONFLICT(pop,no,nome) DO UPDATE SET revisao=ngs.cofre_pop.revisao+1,envelope=excluded.envelope,atualizado=clock_timestamp()
            WHERE ngs.cofre_pop.revisao=$4
            """);
        cmd.Parameters.AddWithValue(p.Pop);cmd.Parameters.AddWithValue(p.No);cmd.Parameters.AddWithValue(p.Nome);
        cmd.Parameters.AddWithValue(p.Revisao);
        cmd.Parameters.AddWithValue(NpgsqlDbType.Jsonb,p.Envelope==null?(object)DBNull.Value:JsonSerializer.Serialize(p.Envelope,PlanoDeColeta.Json));
        if(await cmd.ExecuteNonQueryAsync(ct)!=1)throw new InvalidOperationException("Revisão alterada.");
    }
    private static string Privada(string pasta)=>Path.Combine(pasta,OperatingSystem.IsWindows()?"cofre-privada.dpapi":"cofre-privada.pkcs8");
    internal static void Inicializar(string pasta)
    {
        if(!Directory.Exists(pasta))throw new InvalidDataException("Crie uma pasta de dados protegida primeiro.");
        var privada=Privada(pasta);var publica=Path.Combine(pasta,"cofre-publica.pem");
        if(File.Exists(privada)||File.Exists(publica))throw new InvalidOperationException("Chaves já existentes.");
        using var rsa=RSA.Create(3072);
        var bytes=rsa.ExportPkcs8PrivateKey();
        try
        {
            if(OperatingSystem.IsWindows())
            {
                var cifra=ProtectedData.Protect(bytes,null,DataProtectionScope.LocalMachine);
                using var f=new FileStream(privada,FileMode.CreateNew,FileAccess.Write,FileShare.None);
                f.Write(cifra);
            }
            else
            {
                using var f=new FileStream(privada,new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,
                    Share=FileShare.None,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
                f.Write(bytes);
            }
            using var pub=new StreamWriter(new FileStream(publica,FileMode.CreateNew,FileAccess.Write,FileShare.None));
            pub.Write(rsa.ExportSubjectPublicKeyInfoPem());
            Console.WriteLine("SHA256 SPKI: "+Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo())));
        }
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    internal static CofreRemoto? Abrir(PlanoDeColeta plano,string pasta)
    {
        var nomes=Environment.GetEnvironmentVariable("NGS_COFRE_NOMES");
        if(string.IsNullOrWhiteSpace(nomes))return null;
        if(plano.Central||plano.Pop=="local")throw new InvalidDataException("Cofre remoto exclusivo para POP.");
        var set=nomes.Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
        if(set.Count is <1 or >256||set.Any(x=>!NomeValido(x)))throw new InvalidDataException("Nomes do cofre inválidos.");
        foreach(var nome in set)Environment.SetEnvironmentVariable(nome,null);
        var caminho=Privada(pasta);
        if(new FileInfo(caminho).Length>8192)throw new InvalidDataException("Chave privada inválida.");
        if(!OperatingSystem.IsWindows()&&(File.GetUnixFileMode(caminho)&~(UnixFileMode.UserRead|UnixFileMode.UserWrite))!=0)
            throw new InvalidDataException("Chave privada precisa ter modo 0600.");
        var bytes=File.ReadAllBytes(caminho);
        if(OperatingSystem.IsWindows())bytes=ProtectedData.Unprotect(bytes,null,DataProtectionScope.LocalMachine);
        var rsa=RSA.Create();
        try
        {
            rsa.ImportPkcs8PrivateKey(bytes,out int lidos);
            if(lidos!=bytes.Length||rsa.KeySize!=3072)throw new InvalidDataException("Chave privada inválida.");
            return new(plano,rsa,set);
        }
        catch{rsa.Dispose();throw;}
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    internal static EnvelopeDeCredencial Cifrar(PublicacaoDeCredencial p,string publica,string segredo,string fingerprint)
    {
        Validar(p with {Envelope=null});
        using var rsa=RSA.Create();
        if(new FileInfo(publica).Length>8192)throw new InvalidDataException();
        rsa.ImportFromPem(File.ReadAllText(publica));
        if(rsa.KeySize!=3072||!string.Equals(Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo())),fingerprint,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Impressão digital da chave pública não confere.");
        var texto=Encoding.UTF8.GetBytes(segredo);
        var chave=RandomNumberGenerator.GetBytes(32);
        try
        {
            if(texto.Length is <1 or >8192||segredo.Contains('\0'))throw new InvalidDataException("Valor inválido.");
            var nonce=RandomNumberGenerator.GetBytes(12);var cifra=new byte[texto.Length];var tag=new byte[16];
            using var aes=new AesGcm(chave,16);
            aes.Encrypt(nonce,texto,cifra,tag,Contexto(p,p.Revisao+1));
            return new(Convert.ToBase64String(rsa.Encrypt(chave,RSAEncryptionPadding.OaepSHA256)),Convert.ToBase64String(nonce),Convert.ToBase64String(cifra),Convert.ToBase64String(tag));
        }
        finally{CryptographicOperations.ZeroMemory(texto);CryptographicOperations.ZeroMemory(chave);}
    }
    internal void VerificarDisponibilidade(Medicao m)
    {
        if(m.Segredo.Length==0)return;
        if(permitidos.Any(n=>(n==m.Segredo||n.StartsWith(m.Segredo+"_",StringComparison.Ordinal))&&
            string.IsNullOrEmpty(Environment.GetEnvironmentVariable(n))))
            throw new InvalidDataException("Credencial do cofre ausente ou revogada.");
    }
    internal void Limpar(){foreach(var nome in permitidos)Environment.SetEnvironmentVariable(nome,null);}
    private async Task ConfirmarAsync(NpgsqlConnection conexao,List<(string Nome,long Revisao,string? Json)> registros,
        bool titular,bool erro,CancellationToken ct)
    {
        if(registros.Count==0)return;
        await using var cmd=new NpgsqlCommand("""
            INSERT INTO ngs.cofre_confirmacoes(pop,no,nome,revisao,estado,instante)
            SELECT $1,$2,x.nome,x.revisao,x.estado,clock_timestamp()
            FROM unnest($3::text[],$4::bigint[],$5::text[]) AS x(nome,revisao,estado)
            JOIN ngs.cofre_pop c ON c.pop=$1 AND c.no=$2 AND c.nome=x.nome AND c.revisao=x.revisao
            ON CONFLICT(pop,no,nome) DO UPDATE SET revisao=excluded.revisao,estado=excluded.estado,instante=excluded.instante
            WHERE ngs.cofre_confirmacoes.revisao<=excluded.revisao
            """,conexao);
        cmd.Parameters.AddWithValue(plano.Pop);cmd.Parameters.AddWithValue(plano.No);
        cmd.Parameters.AddWithValue(registros.Select(x=>x.Nome).ToArray());
        cmd.Parameters.AddWithValue(registros.Select(x=>x.Revisao).ToArray());
        cmd.Parameters.AddWithValue(registros.Select(x=>erro?"erro":x.Json==null?"revogado":titular?"carregado":"validado-reserva").ToArray());
        if(await cmd.ExecuteNonQueryAsync(ct)!=registros.Count)throw new InvalidOperationException("Revisão do cofre mudou.");
    }
    internal async Task AtualizarAsync(NpgsqlConnection conexao,bool titular,CancellationToken ct)
    {
        Limpar();
        var registros=new List<(string Nome,long Revisao,string? Json)>();
        await using(var cmd=new NpgsqlCommand("SELECT nome,revisao,envelope::text FROM ngs.cofre_pop WHERE pop=$1 AND no=$2 AND nome=ANY($3)",conexao))
        {
            cmd.Parameters.AddWithValue(plano.Pop);cmd.Parameters.AddWithValue(plano.No);cmd.Parameters.AddWithValue(permitidos.ToArray());
            await using var r=await cmd.ExecuteReaderAsync(ct);
            while(await r.ReadAsync(ct))registros.Add((r.GetString(0),r.GetInt64(1),r.IsDBNull(2)?null:r.GetString(2)));
        }
        var valores=new Dictionary<string,string>(StringComparer.Ordinal);
        try
        {
            foreach(var registro in registros)
            {
                if(registro.Json==null)continue;
                var p=new PublicacaoDeCredencial(plano.Pop,plano.No,registro.Nome,registro.Revisao-1,
                    JsonSerializer.Deserialize<EnvelopeDeCredencial>(registro.Json,PlanoDeColeta.Json)??throw new InvalidDataException());
                Validar(p);
                var e=p.Envelope!;
                byte[] chave=rsa.Decrypt(Convert.FromBase64String(e.Chave),RSAEncryptionPadding.OaepSHA256);
                var cifra=Convert.FromBase64String(e.Cifra);var texto=new byte[cifra.Length];
                try
                {
                    using var aes=new AesGcm(chave,16);
                    aes.Decrypt(Convert.FromBase64String(e.Nonce),cifra,Convert.FromBase64String(e.Tag),texto,Contexto(p,p.Revisao+1));
                    string valor=new UTF8Encoding(false,true).GetString(texto);
                    if(valor.Contains('\0'))throw new InvalidDataException();
                    valores.Add(p.Nome,valor);
                }
                finally{CryptographicOperations.ZeroMemory(chave);CryptographicOperations.ZeroMemory(texto);}
            }
            if(titular)foreach(var par in valores)Environment.SetEnvironmentVariable(par.Key,par.Value);
            await ConfirmarAsync(conexao,registros,titular,false,ct);
        }
        catch(Exception e) when(!ct.IsCancellationRequested&&e is not OutOfMemoryException)
        {
            Limpar();
            try{await ConfirmarAsync(conexao,registros,titular,true,ct);}
            catch(Exception ex) when(!ct.IsCancellationRequested&&ex is not OutOfMemoryException){}
            throw;
        }
    }
    public void Dispose(){Limpar();rsa.Dispose();}
}
