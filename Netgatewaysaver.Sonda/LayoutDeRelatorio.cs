namespace Netgatewaysaver.Sonda;

internal sealed record BlocoDeRelatorio(string Tipo,string? Coluna=null,string? Texto=null);
internal sealed record LayoutDeRelatorio(string Orientacao,BlocoDeRelatorio[] Blocos,bool AnexarPdf=false)
{
    internal static LayoutDeRelatorio Padrao()=>new("paisagem",[new("tabela")]);
    internal void Validar(IEnumerable<string> nomes)
    {
        var colunas=nomes.ToHashSet(StringComparer.Ordinal);
        if(Orientacao is not ("retrato" or "paisagem") || Blocos is not {Length:>=1 and <=26} ||
            Blocos.Any(b=>b==null || (b.Tipo switch
            {
                "tabela"=>b.Coluna!=null||b.Texto!=null,
                "grafico"=>b.Coluna==null||!colunas.Contains(b.Coluna)||b.Texto!=null,
                "texto"=>string.IsNullOrWhiteSpace(b.Texto)||b.Texto.Length>1000||b.Texto.Any(char.IsControl)||b.Coluna!=null,
                _=>true
            })) || Blocos.Count(b=>b.Tipo=="tabela")>1 ||
            Blocos.Where(b=>b.Tipo=="grafico").GroupBy(b=>b.Coluna).Any(g=>g.Count()>1))
            throw new InvalidDataException("Layout de relatório inválido.");
    }
}
