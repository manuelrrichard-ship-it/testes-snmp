using System.Globalization;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal static class PainelDePoe
{
    internal static async Task<object> ConsultarAsync(DispositivoInventariado d, CancellationToken ct)
    {
        const string raizPortas = "1.3.6.1.2.1.105.1.1.1";
        const string raizFontes = "1.3.6.1.2.1.105.1.3.1";
        var leitor = new LeitorDeEngenhariaSnmp(d);
        var administracao = await leitor.LerAsync(raizPortas+".3","PoE habilitado",ct,2048);
        var deteccao = await leitor.LerAsync(raizPortas+".6","Detecção PoE",ct,2048);
        var classe = await leitor.LerAsync(raizPortas+".10","Classe PoE",ct,2048);
        var fontes = LeitorDeEngenhariaSnmp.Linhas(await leitor.LerAsync(raizFontes,"Fontes PoE",ct,1024),raizFontes);
        Dictionary<(int Grupo,int Porta), long?[]> linhas = [];
        void Ler(IReadOnlyList<VariavelSnmp> dados, int coluna, int destino)
        {
            string prefixo = raizPortas+"."+coluna+".";
            foreach(var v in dados)
            {
                if(!v.Oid.StartsWith(prefixo,StringComparison.Ordinal))continue;
                var partes=v.Oid[prefixo.Length..].Split('.');
                if(partes.Length!=2 || !int.TryParse(partes[0],NumberStyles.None,CultureInfo.InvariantCulture,out int g) ||
                    !int.TryParse(partes[1],NumberStyles.None,CultureInfo.InvariantCulture,out int p) || g<1 || p<1)continue;
                if(!linhas.TryGetValue((g,p),out var valores))linhas[(g,p)]=valores=new long?[3];
                valores[destino]=LeitorDeEngenhariaSnmp.Numero(v.Value);
            }
        }
        Ler(administracao,3,0);Ler(deteccao,6,1);Ler(classe,10,2);
        return new { instante=DateTimeOffset.UtcNow, avisos=leitor.Avisos,
            portas=linhas.OrderBy(x=>x.Key.Grupo).ThenBy(x=>x.Key.Porta).Select(x=>new { grupo=x.Key.Grupo,porta=x.Key.Porta,
                habilitada=x.Value[0] switch {1=>"Sim",2=>"Não",_=>"Não informado"},
                estado=x.Value[1] switch {1=>"Desabilitada",2=>"Procurando",3=>"Fornecendo energia",4=>"Falha",5=>"Teste",6=>"Outra falha",_=>"Não informado"},
                classe=x.Value[2] is >=1 and <=5?x.Value[2]-1:null}),
            fontes=fontes.OrderBy(x=>x.Key).Select(x=>new { grupo=x.Key,
                capacidadeW=LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(2)),
                estado=LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(3)) switch {1=>"Ligada",2=>"Desligada",3=>"Falha",_=>"Não informado"},
                consumoW=LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(4)),
                alertaPercentual=LeitorDeEngenhariaSnmp.Numero(x.Value.GetValueOrDefault(5))})};
    }
}
