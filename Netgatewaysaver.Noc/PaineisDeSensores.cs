namespace Netgatewaysaver.Noc;

public sealed record PainelDeSensores(Guid Id,string Nome,Guid[] Sensores,int Colunas=3,int Horas=24,bool MostrarGrafico=true);

public sealed partial class CadastroNoc
{
    private static void ValidarPaineis(Cadastro c)
    {
        var paineis=c.Paineis??[];
        var ids=c.Sondas.Select(s=>s.Id).ToHashSet();
        if (paineis.Length>64 || paineis.Any(p=>p==null || p.Id==Guid.Empty || p.Colunas is <1 or >6 ||
            p.Horas is not (1 or 6 or 24 or 168 or 720) || p.Sensores is not {Length:>=1 and <=24} ||
            p.Sensores.Distinct().Count()!=p.Sensores.Length || !ids.IsSupersetOf(p.Sensores)) ||
            paineis.DistinctBy(p=>p.Id).Count()!=paineis.Length ||
            paineis.DistinctBy(p=>p.Nome,StringComparer.OrdinalIgnoreCase).Count()!=paineis.Length)
            throw new InvalidDataException("Use nomes distintos e de 1 a 24 sensores válidos por painel. Remova os vínculos antes de excluir um sensor.");
        foreach (var painel in paineis) Texto(painel.Nome);
    }

    internal Task PainelAsync(PainelDeSensores? item,Guid id,CancellationToken ct) => AlterarAsync(ct,c=>{
        var lista=c.Paineis??[];
        if ((id==Guid.Empty && item==null) || id!=Guid.Empty && !lista.Any(x=>x.Id==id))
            throw new InvalidDataException("Painel não encontrado.");
        if (item==null) return c with {Paineis=lista.Where(x=>x.Id!=id).ToArray()};
        return c with {Paineis=[..lista.Where(x=>x.Id!=id),item with {Id=id==Guid.Empty?Guid.NewGuid():id}]};
    });
}
