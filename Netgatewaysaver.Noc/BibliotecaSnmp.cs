namespace Netgatewaysaver.Noc;

internal sealed record CanalDaBiblioteca(string Nome,string Oid,string Unidade,double Fator,double? Minimo,double? Maximo);
internal sealed record ImportacaoSnmp(string Grupo,int Intervalo,Guid[] Alvos,CanalDaBiblioteca[] Canais);
public sealed partial class CadastroNoc
{
    internal Task ImportarSnmpAsync(ImportacaoSnmp lote,CancellationToken ct)=>AlterarAsync(ct,c=>{
        Texto(lote.Grupo);
        if (lote.Alvos is not {Length:>0 and <=128} || lote.Canais is not {Length:>0 and <=64} ||
            lote.Canais.Length*lote.Alvos.Length>1024 || lote.Alvos.Distinct().Count()!=lote.Alvos.Length)
            throw new InvalidDataException("Selecione até 128 ativos, 64 canais e 1024 medições por lote.");
        var ativos=inventario().Where(a=>a.SnmpEnabled).Select(a=>a.Id).ToHashSet();
        var existentes=c.Sondas.Select(s=>(s.Alvo,s.Tipo,s.Rotulo)).ToHashSet();
        var sensores=new List<Sonda>();
        foreach (var alvo in lote.Alvos)
        {
            if (!ativos.Contains(alvo)) throw new InvalidDataException("O equipamento precisa ter SNMP ativo.");
            foreach (var canal in lote.Canais)
            {
                if (canal==null) throw new InvalidDataException();
                Texto(canal.Nome);
                var rotulo=lote.Grupo+" / "+canal.Nome;
                if (!existentes.Add((alvo,"snmp.numeric",rotulo))) throw new InvalidDataException("Canal repetido. Use outro grupo ou nome.");
                var s=new Sonda(Guid.NewGuid(),alvo,"snmp.numeric",rotulo,lote.Intervalo,null,canal.Oid,canal.Fator,
                    null,null,null,canal.Minimo,canal.Maximo,null,lote.Grupo,canal.Unidade);
                Validar(s);
                sensores.Add(s);
            }
        }
        return c with {Sondas=[..c.Sondas,..sensores]};
    });
}
