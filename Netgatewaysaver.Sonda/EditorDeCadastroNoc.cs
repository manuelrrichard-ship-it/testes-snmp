using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.PostgreSql;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed record EquipamentoAdministrativo(Guid Id,string Nome,string Endereco,string Tipo,string Fabricante,string Localizacao,string Serie,
    bool SnmpAtivo=false,int PortaSnmp=161,int VersaoSnmp=1,int Intervalo=30);
internal sealed record AlteracaoNoc(string Objeto,string Acao,string Chave,JsonElement? Item);
internal sealed record PedidoEdicaoNoc(long Revisao,AlteracaoNoc[] Alteracoes,bool ApenasValidar=false);
internal static class EditorDeCadastroNoc
{
    private static EquipamentoAdministrativo Dispositivo(JsonObject n)=>new(
        Guid.Parse(n["Id"]!.ToString()),n["Name"]?.GetValue<string>()??"",n["Address"]?.GetValue<string>()??"",
        n["Type"]?.GetValue<string>()??"",n["Vendor"]?.GetValue<string>()??"",n["Location"]?.GetValue<string>()??"",
        n["SerialNumber"]?.GetValue<string>()??"",n["SnmpEnabled"]?.GetValue<bool>()??false,
        n["SnmpPort"]?.GetValue<int>()??161,n["SnmpVersion"]?.GetValue<int>()??1,n["PollSeconds"]?.GetValue<int>()??30);
    private static JsonArray Inventario(CadastroPersistido r)=>JsonNode.Parse(r.InventarioProtegido) as JsonArray??throw new InvalidDataException();
    private static Cadastro Mapa(CadastroPersistido r)=>JsonSerializer.Deserialize<Cadastro>(r.Topologia)??throw new InvalidDataException();
    private static object Resumo(long revisao,JsonArray inventario,Cadastro mapa)=>new
    {revisao,equipamentos=inventario.Select(x=>Dispositivo(x!.AsObject())).ToArray(),mapa};
    internal static async Task<object?> LerAsync(NpgsqlDataSource fonte,CancellationToken ct)
    {
        var r=await new RepositorioPostgreSqlDeCadastro(fonte).LerAsync(ct);
        return r==null?null:Resumo(r.Versao,Inventario(r),Mapa(r));
    }
    private static bool Texto(string? s,int max,bool vazio=false)=>s!=null&&s.Length<=max&&(vazio||!string.IsNullOrWhiteSpace(s))&&!s.Any(char.IsControl);
    private static void Validar(EquipamentoAdministrativo d)
    {
        if(d.Id==Guid.Empty||!Texto(d.Nome,120)||!Texto(d.Endereco,255)||Uri.CheckHostName(d.Endereco)==UriHostNameType.Unknown||
            !Texto(d.Tipo,80,true)||!Texto(d.Fabricante,120,true)||!Texto(d.Localizacao,200,true)||!Texto(d.Serie,120,true)||
            d.PortaSnmp is <1 or >65535||d.VersaoSnmp is not (0 or 1 or 3)||d.Intervalo is <10 or >3600)
            throw new InvalidDataException("Equipamento inválido.");
    }
    private static T Ler<T>(AlteracaoNoc a) where T:class=>a.Item is {} i&&i.ValueKind==JsonValueKind.Object?
        i.Deserialize<T>(PlanoDeColeta.Json)??throw new InvalidDataException():throw new InvalidDataException();
    private static Guid Id(string s)=>Guid.TryParseExact(s,"D",out var id)&&id!=Guid.Empty?id:throw new InvalidDataException("ID inválido.");
    private static T[] Aplicar<T>(T[] itens,AlteracaoNoc a,Func<T,string> chave) where T:class
    {
        var anterior=itens.SingleOrDefault(x=>string.Equals(chave(x),a.Chave,StringComparison.OrdinalIgnoreCase));
        if(a.Acao=="criar"&&anterior!=null||a.Acao!="criar"&&anterior==null)throw new InvalidDataException("Objeto já existe ou não encontrado.");
        if(a.Acao=="excluir")
        {
            if(a.Item!=null)throw new InvalidDataException("Exclusão não recebe documento.");
            return itens.Where(x=>!ReferenceEquals(x,anterior)).ToArray();
        }
        var novo=Ler<T>(a);
        if(!string.Equals(chave(novo),a.Chave,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Chave não pode mudar.");
        return anterior==null?[..itens,novo]:itens.Select(x=>ReferenceEquals(x,anterior)?novo:x).ToArray();
    }
    private static void Equipamento(JsonArray inventario,AlteracaoNoc a)
    {
        var id=Id(a.Chave);
        var n=inventario.Select(x=>x!.AsObject()).SingleOrDefault(x=>Guid.Parse(x["Id"]!.ToString())==id);
        if(a.Acao=="criar"&&n!=null||a.Acao!="criar"&&n==null)throw new InvalidDataException("Equipamento já existe ou não encontrado.");
        if(a.Acao=="excluir")
        {
            if(a.Item!=null)throw new InvalidDataException();
            inventario.Remove(n);return;
        }
        var d=Ler<EquipamentoAdministrativo>(a);Validar(d);
        if(d.Id!=id)throw new InvalidDataException();
        if(n==null)
        {
            if(d.SnmpAtivo)throw new InvalidDataException("Habilite SNMP e sua credencial pelo administrador local.");
            n=new JsonObject{["Id"]=id.ToString("D"),["SnmpEnabled"]=false,["SnmpV3UserName"]=""};
            inventario.Add(n);
        }
        else
        {
            var antes=Dispositivo(n);
            if(d.SnmpAtivo!=antes.SnmpAtivo||antes.SnmpAtivo&&
                (d.Endereco!=antes.Endereco||d.PortaSnmp!=antes.PortaSnmp||d.VersaoSnmp!=antes.VersaoSnmp))
                throw new InvalidDataException("Vínculo SNMP e destino autenticado são administrados localmente.");
        }
        n["Name"]=d.Nome;n["Address"]=d.Endereco;n["Type"]=d.Tipo;n["Vendor"]=d.Fabricante;n["Location"]=d.Localizacao;
        n["SerialNumber"]=d.Serie;n["SnmpPort"]=d.PortaSnmp;n["SnmpVersion"]=d.VersaoSnmp;n["PollSeconds"]=d.Intervalo;
    }
    internal static async Task<object> EditarAsync(NpgsqlDataSource fonte,PedidoEdicaoNoc p,Func<string,Task> auditar,CancellationToken ct)
    {
        if(p.Revisao<1||p.Revisao>=long.MaxValue-1||p.Alteracoes is not {Length:>=1 and <=100}||
            p.Alteracoes.Any(a=>a==null||a.Acao is not ("criar" or "alterar" or "excluir")||!Texto(a.Chave,128)))
            throw new InvalidDataException("Lote NOC inválido.");
        var repo=new RepositorioPostgreSqlDeCadastro(fonte);
        var r=await repo.LerAsync(ct)??throw new InvalidDataException("Inicialize o cadastro NOC antes de editar.");
        if(r.Versao!=p.Revisao)throw new InvalidOperationException("Revisão alterada.");
        var inventario=Inventario(r);var mapa=Mapa(r);
        bool inventarioMudou=false, mapaMudou=false;
        foreach(var a in p.Alteracoes)
        {
            if(a.Objeto=="equipamento"){Equipamento(inventario,a);inventarioMudou=true;continue;}
            mapa=a.Objeto switch
            {
                "ponto"=>mapa with {Pontos=Aplicar(mapa.Pontos,a,x=>x.Id.ToString("D"))},
                "enlace"=>mapa with {Enlaces=Aplicar(mapa.Enlaces,a,x=>x.Id.ToString("D"))},
                "sensor"=>mapa with {Sondas=Aplicar(mapa.Sondas,a,x=>x.Id.ToString("D"))},
                "grupo"=>mapa with {Grupos=Aplicar(mapa.Grupos??[],a,x=>x.Caminho)},
                "contrato"=>mapa with {Contratos=Aplicar(mapa.Contratos??[],a,x=>x.Contrato)},
                "descoberta"=>mapa with {Descobertas=Aplicar(mapa.Descobertas??[],a,x=>x.Alvo.ToString("D"))},
                "painel"=>mapa with {Paineis=Aplicar(mapa.Paineis??[],a,x=>x.Id.ToString("D"))},
                "modelo-snmp"=>mapa with {ModelosSnmp=Aplicar(mapa.ModelosSnmp??[],a,x=>x.Id.ToString("D"))},
                _=>throw new InvalidDataException("Objeto NOC não suportado.")
            };
            mapaMudou=true;
        }
        if(inventario.Count>2000)throw new InvalidDataException("Limite de inventário.");
        var equipamentos=inventario.Select(x=>Dispositivo(x!.AsObject())).ToArray();
        foreach(var d in equipamentos)Validar(d);
        CadastroNoc.ValidarReferencias(mapa,equipamentos.Select(d=>new DispositivoInventariado
        {Id=d.Id,Name=d.Nome,Address=d.Endereco,Location=d.Localizacao,SnmpEnabled=d.SnmpAtivo}).ToArray());
        if((mapa.Descobertas??[]).Any(x=>!equipamentos.Any(d=>d.Id==x.Alvo&&d.SnmpAtivo)))
            throw new InvalidDataException("Descoberta precisa de equipamento SNMP autorizado.");
        var locais=equipamentos.ToDictionary(d=>d.Id,d=>d.Localizacao);
        foreach(var ponto in mapa.Pontos)locais[ponto.Id]=ponto.Pop;
        var pais=new Dictionary<Guid,Guid>();
        foreach(var sensor in mapa.Sondas)
        {
            string caminho=locais.GetValueOrDefault(sensor.Alvo,"")+"/";
            foreach(var grupo in (mapa.Grupos??[]).OrderBy(x=>x.Caminho.Length))
                if(grupo.Depende is Guid depende&&depende!=sensor.Id&&caminho.StartsWith(grupo.Caminho+"/",StringComparison.OrdinalIgnoreCase))
                    pais[sensor.Id]=depende;
        }
        foreach(var id in pais.Keys)
        {
            var vistos=new HashSet<Guid>{id};Guid atual=id;
            while(pais.TryGetValue(atual,out var pai))
            {if(!vistos.Add(pai))throw new InvalidDataException("Dependência circular.");atual=pai;}
        }
        string jsonMapa=JsonSerializer.Serialize(mapa),jsonInventario=inventario.ToJsonString();
        if(Encoding.UTF8.GetByteCount(jsonMapa)>8388608||Encoding.UTF8.GetByteCount(jsonInventario)>5242880)
            throw new InvalidDataException("Cadastro acima do limite.");
        if(p.ApenasValidar)return new {revisao=r.Versao,validado=true,publicado=false,alteracoes=p.Alteracoes.Length};
        await auditar("noc/cadastro/"+p.Revisao+"/"+p.Alteracoes.Length+"-objetos");
        long nova=await repo.AtualizarAsync(r.Versao,inventarioMudou?jsonInventario:null,mapaMudou?jsonMapa:null,ct);
        return new {revisao=nova,validado=true,publicado=true,alteracoes=p.Alteracoes.Length};
    }
}
