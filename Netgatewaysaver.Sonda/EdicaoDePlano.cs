using System.Text.RegularExpressions;
using Netgatewaysaver.PostgreSql;
using Npgsql;

namespace Netgatewaysaver.Sonda;

internal sealed record OperacaoDePlano(string Acao,string Id,Medicao? Sensor=null,int? Posicao=null,string? NovoId=null);
internal sealed record EdicaoDePlano(string Pop,long Revisao,OperacaoDePlano[] Operacoes,
    int? Intervalo=null,int? Paralelismo=null,bool ValidarSomente=false);
internal sealed record ResultadoDeEdicao(string Pop,long RevisaoAtual,long RevisaoProposta,bool Publicada,AjusteDistribuido Documento);

internal static class EditorDePlanoDistribuido
{
    private static bool IdValido(string? id)=>id!=null && Regex.IsMatch(id,@"\A[a-zA-Z0-9._-]{1,96}\z");
    private static int Posicao(int? p,int tamanho)=>p==null?tamanho:
        p.Value>=0 && p.Value<=tamanho?p.Value:throw new InvalidDataException("Posição do sensor inválida.");

    internal static AjusteDistribuido Preparar(EdicaoDePlano pedido,PublicacaoDePlano atual)
    {
        if(!RepositorioDeSondas.Valido(pedido.Pop) || pedido.Pop=="local" || pedido.Revisao<=0 ||
            pedido.Revisao>=long.MaxValue-1 || pedido.Pop!=atual.Pop || pedido.Operacoes==null ||
            pedido.Operacoes.Length>256 || pedido.Operacoes.Length==0 && pedido.Intervalo==null && pedido.Paralelismo==null)
            throw new InvalidDataException("Edição de plano inválida.");
        if(pedido.Revisao!=atual.Revisao) throw new InvalidOperationException("Revisão alterada.");
        var documento=atual.Documento??throw new InvalidOperationException("Publique um plano inicial antes da edição incremental.");
        if(documento.Sensores==null || documento.Sensores.Any(s=>s==null)) throw new InvalidDataException();
        var sensores=documento.Sensores.ToList();
        foreach(var op in pedido.Operacoes)
        {
            if(op==null || !IdValido(op.Id)) throw new InvalidDataException("Identificador inválido.");
            int i=sensores.FindIndex(s=>s.Id==op.Id);
            switch(op.Acao)
            {
                case "adicionar":
                    if(i>=0 || op.Sensor==null || op.Sensor.Id!=op.Id || op.NovoId!=null) throw new InvalidDataException("Sensor já existe ou definição inválida.");
                    sensores.Insert(Posicao(op.Posicao,sensores.Count),op.Sensor);
                    break;
                case "alterar":
                    if(i<0 || op.Sensor==null || op.Sensor.Id!=op.Id || op.Posicao!=null || op.NovoId!=null)
                        throw new InvalidDataException("Edição exige o ID existente e a definição completa.");
                    sensores[i]=op.Sensor;
                    break;
                case "remover":
                    if(i<0 || op.Sensor!=null || op.Posicao!=null || op.NovoId!=null)
                        throw new InvalidDataException("Remoção inválida.");
                    sensores.RemoveAt(i);
                    break;
                case "mover":
                    if(i<0 || op.Sensor!=null || op.Posicao==null || op.NovoId!=null) throw new InvalidDataException("Movimentação inválida.");
                    var sensor=sensores[i];
                    sensores.RemoveAt(i);
                    sensores.Insert(Posicao(op.Posicao,sensores.Count),sensor);
                    break;
                case "clonar":
                    if(i<0 || op.Sensor!=null || !IdValido(op.NovoId) || sensores.Any(s=>s.Id==op.NovoId))
                        throw new InvalidDataException("Clone exige um novo ID.");
                    sensores.Insert(Posicao(op.Posicao,sensores.Count),sensores[i] with {Id=op.NovoId!});
                    break;
                default: throw new InvalidDataException("Operação de plano desconhecida.");
            }
            if(sensores.Count>256) throw new InvalidDataException("Limite de sensores por plano.");
        }
        var resultado=new AjusteDistribuido(sensores.ToArray(),pedido.Intervalo??documento.Intervalo,pedido.Paralelismo??documento.Paralelismo);
        new PlanoDeColeta(pedido.Pop,"validacao",resultado.Sensores,resultado.Intervalo,resultado.Paralelismo).Validar();
        return resultado;
    }

    internal static async Task<ResultadoDeEdicao> EditarAsync(NpgsqlDataSource fonte,EdicaoDePlano pedido,
        Func<string,Task> auditar,CancellationToken ct)
    {
        var atual=await PlanosDistribuidos.LerAsync(fonte,pedido.Pop,ct);
        var resultado=Preparar(pedido,atual);
        if(!pedido.ValidarSomente)
        {
            await auditar(pedido.Pop+"/edicao/base/"+pedido.Revisao+"/operacoes/"+pedido.Operacoes.Length);
            await PlanosDistribuidos.PublicarAsync(fonte,new(pedido.Pop,pedido.Revisao,resultado),ct);
        }
        return new(pedido.Pop,pedido.Revisao,pedido.Revisao+1,!pedido.ValidarSomente,resultado);
    }
}
