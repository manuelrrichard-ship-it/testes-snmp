using Netgatewaysaver.Models;
using Netgatewaysaver.Sonda;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

public sealed record CanalModeloSnmp(string Nome,string Oid,string Unidade="",double Fator=1,
    bool Indexado=false,int MaxInstancias=6,double? Minimo=null,double? Maximo=null);
public sealed record ModeloSnmp(Guid Id,string Nome,string SysObjectId,bool Prefixo,bool Automatico,CanalModeloSnmp[] Canais);

internal static class ModelosSnmp
{
    internal static void Validar(ModeloSnmp[]? modelos)
    {
        if(modelos==null)return;
        if(modelos.Length>128||modelos.Any(m=>m==null)||modelos.Select(m=>m.Id).Distinct().Count()!=modelos.Length||
            modelos.Select(m=>(m.SysObjectId,m.Prefixo)).Distinct().Count()!=modelos.Length||
            modelos.Select(m=>m.Nome).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=modelos.Length)
            throw new InvalidDataException("Modelos SNMP repetidos ou acima do limite de 128.");
        foreach(var m in modelos)
        {
            if(m.Id==Guid.Empty||m.Nome is not {Length:>0 and <=32}||string.IsNullOrWhiteSpace(m.Nome)||m.Nome.Any(char.IsControl)||
                m.SysObjectId is not {Length:>=5 and <=256}||!SensoresPadronizados.Oid(m.SysObjectId)||
                !m.SysObjectId.StartsWith("1.3.6.1.4.1.",StringComparison.Ordinal)||
                m.Canais is not {Length:>0 and <=24}||m.Canais.Any(c=>c==null)||
                m.Canais.Select(c=>c.Oid).Distinct(StringComparer.Ordinal).Count()!=m.Canais.Length||
                m.Canais.Select(c=>c.Nome).Distinct(StringComparer.Ordinal).Count()!=m.Canais.Length)
                throw new InvalidDataException("Modelo SNMP inválido. Informe sysObjectID privado e até 24 canais distintos.");
            foreach(var canal in m.Canais)
            {
                if(canal.Nome is not {Length:>0 and <=36}||string.IsNullOrWhiteSpace(canal.Nome)||canal.Nome.Any(char.IsControl)||
                    canal.Oid is not {Length:>=5 and <=256}||!SensoresPadronizados.Oid(canal.Oid)||
                    canal.Unidade is not {Length:<=24}||canal.Unidade.Any(char.IsControl)||
                    !double.IsFinite(canal.Fator)||canal.Fator==0||Math.Abs(canal.Fator)>1e9||
                    canal.MaxInstancias is <1 or >8||canal.Minimo>canal.Maximo||
                    canal.Minimo is double min&&!double.IsFinite(min)||canal.Maximo is double max&&!double.IsFinite(max))
                    throw new InvalidDataException("Canal inválido: OID, nome, escala, unidade, índices ou limites.");
            }
        }
    }

    internal static ModeloSnmp? Selecionar(IEnumerable<ModeloSnmp> modelos,string objeto,bool automatico)
    {
        if(string.IsNullOrEmpty(objeto))return null;
        var m=modelos.Where(x=>objeto==x.SysObjectId ||
            x.Prefixo&&objeto.StartsWith(x.SysObjectId+".",StringComparison.Ordinal))
            .OrderBy(x=>x.Prefixo).ThenByDescending(x=>x.SysObjectId.Length).FirstOrDefault();
        return automatico&&m?.Automatico!=true?null:m;
    }

    internal static CanalDaBiblioteca? Confirmar(CanalModeloSnmp canal,VariavelSnmp v)
    {
        if(v.Oid is not {Length:>=5 and <=256}||!SensoresPadronizados.Oid(v.Oid)||
            (canal.Indexado?!v.Oid.StartsWith(canal.Oid+".",StringComparison.Ordinal):v.Oid!=canal.Oid)||
            v.Value.Kind is not (TipoSnmp.Integer or TipoSnmp.Gauge or TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.TimeTicks))
            return null;
        double bruto=v.Value.Kind==TipoSnmp.Integer?v.Value.Signed:(double)v.Value.Unsigned;
        if(!double.IsFinite(bruto*canal.Fator))return null;
        string nome=canal.Nome;
        if(canal.Indexado)
        {
            string indice=v.Oid[(canal.Oid.Length+1)..];
            if(!SensoresPadronizados.IndiceComposto(indice))return null;
            nome+=" "+indice;
            if(nome.Length>60)
            {
                var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(indice)));
                nome=nome[..50]+"-"+hash[..9];
            }
        }
        return new(nome,v.Oid,canal.Unidade,canal.Fator,canal.Minimo,canal.Maximo);
    }
}

public sealed partial class CadastroNoc
{
    internal Task SalvarModeloSnmpAsync(ModeloSnmp modelo,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        var lista=c.ModelosSnmp??[];
        if(modelo.Id==Guid.Empty)modelo=modelo with {Id=Guid.NewGuid()};
        else if(!lista.Any(x=>x.Id==modelo.Id))throw new InvalidDataException("Modelo removido ou não encontrado.");
        var novos=lista.Where(x=>x.Id!=modelo.Id).Append(modelo).ToArray();
        ModelosSnmp.Validar(novos);
        return c with {ModelosSnmp=novos};
    });

    internal Task ExcluirModeloSnmpAsync(Guid id,CancellationToken ct)=>AlterarAsync(ct,c=>
    {
        if(id==Guid.Empty||!(c.ModelosSnmp??[]).Any(x=>x.Id==id))throw new InvalidDataException("Modelo não encontrado.");
        return c with {ModelosSnmp=(c.ModelosSnmp??[]).Where(x=>x.Id!=id).ToArray()};
    });
}
