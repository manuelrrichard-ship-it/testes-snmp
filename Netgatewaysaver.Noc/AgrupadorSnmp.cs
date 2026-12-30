using System.Net;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed class AgrupadorSnmp : IDisposable
{
    private sealed record Chave(IPEndPoint Destino,int Versao,string Comunidade,string Usuario,string Auth,string Priv)
    {
        public override string ToString()=>Destino.ToString();
    }
    private sealed record Pedido(string Oid,CancellationToken Ct,TaskCompletionSource<ValorSnmp?> Retorno);
    private sealed class Lote(Chave chave,DispositivoInventariado dispositivo)
    {
        public Chave Chave=>chave;
        public DispositivoInventariado Dispositivo=>dispositivo;
        public List<Pedido> Pedidos {get;}=[];
    }
    private readonly ClienteSnmp cliente=new();
    private readonly Dictionary<Chave,Lote> lotes=new();
    private readonly CancellationTokenSource fim=new();
    private readonly object trava=new();
    private bool encerrado;

    internal async Task<ValorSnmp?> ConsultarAsync(IPEndPoint destino,DispositivoInventariado equipamento,string oid,CancellationToken ct)
    {
        if(equipamento.SnmpVersion==0)
        {
            var valores=await cliente.ConsultarAsync(destino,equipamento,[oid],ct);
            return valores.SingleOrDefault(x=>x.Oid==oid)?.Value;
        }
        var d=equipamento.ComNumeroDeSerie(equipamento.SerialNumber);
        var chave=new Chave(destino,d.SnmpVersion,d.Community,d.SnmpV3UserName,d.SnmpV3AuthenticationPassword,d.SnmpV3PrivacyPassword);
        var resposta=new TaskCompletionSource<ValorSnmp?>(TaskCreationOptions.RunContinuationsAsynchronously);
        Lote lote;
        lock(trava)
        {
            if(encerrado)throw new ObjectDisposedException(nameof(AgrupadorSnmp));
            if(!lotes.TryGetValue(chave,out lote!))
            {
                lote=new(chave,d);
                lotes.Add(chave,lote);
                lote.Pedidos.Add(new(oid,ct,resposta));
                _=EnviarAsync(lote,fim.Token);
            }
            else lote.Pedidos.Add(new(oid,ct,resposta));
        }
        return await resposta.Task.WaitAsync(ct);
    }

    private async Task EnviarAsync(Lote lote,CancellationToken ct)
    {
        Pedido[] pedidos=[];
        try
        {
            await Task.Delay(35,ct);
            lock(trava)
            {
                lotes.Remove(lote.Chave);
                pedidos=lote.Pedidos.ToArray();
            }
            using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
            prazo.CancelAfter(TimeSpan.FromSeconds(7));
            foreach(var grupo in pedidos.Where(x=>!x.Ct.IsCancellationRequested).GroupBy(x=>x.Oid).Chunk(12))
            {
                var oids=grupo.Select(x=>x.Key).ToArray();
                try
                {
                    var resultados=await ConsultarLoteAsync(lote,oids,prazo.Token);
                    foreach(var pedidosOid in grupo)
                    {
                        var v=resultados.SingleOrDefault(x=>x.Oid==pedidosOid.Key)?.Value;
                        foreach(var p in pedidosOid)p.Retorno.TrySetResult(v);
                    }
                }
                catch(Exception e) when(e is not OutOfMemoryException)
                {
                    foreach(var p in grupo.SelectMany(g=>g))p.Retorno.TrySetException(e);
                }
            }
            foreach(var p in pedidos.Where(x=>x.Ct.IsCancellationRequested))p.Retorno.TrySetCanceled(p.Ct);
        }
        catch(Exception e) when(e is not OutOfMemoryException)
        {
            if(pedidos.Length==0)lock(trava)
            {
                if(lotes.TryGetValue(lote.Chave,out var atual)&&ReferenceEquals(atual,lote))lotes.Remove(lote.Chave);
                pedidos=lote.Pedidos.ToArray();
            }
            foreach(var p in pedidos)p.Retorno.TrySetException(e);
        }
    }

    private async Task<IReadOnlyList<VariavelSnmp>> ConsultarLoteAsync(Lote lote,string[] oids,CancellationToken ct)
    {
        try {return await cliente.ConsultarAsync(lote.Chave.Destino,lote.Dispositivo,oids,ct);}
        catch(ExcecaoSnmp e) when(oids.Length>1 && !ct.IsCancellationRequested &&
            (e.Message.Contains("erro SNMP 1 ",StringComparison.OrdinalIgnoreCase)||e.Message.Contains("erro SNMPv3 1 ",StringComparison.OrdinalIgnoreCase)))
        {
            var a=await ConsultarLoteAsync(lote,oids[..(oids.Length/2)],ct);
            var b=await ConsultarLoteAsync(lote,oids[(oids.Length/2)..],ct);
            return [..a,..b];
        }
    }
    public void Dispose()
    {
        lock(trava){if(encerrado)return;encerrado=true;}
        fim.Cancel();fim.Dispose();
    }
}
