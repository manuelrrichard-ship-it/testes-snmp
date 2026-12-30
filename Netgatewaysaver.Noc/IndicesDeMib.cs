using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services;

namespace Netgatewaysaver.Noc;

internal sealed record PedidoIndices(Guid Alvo,string Oid);
internal static class IndicesDeMib
{
    private static readonly SemaphoreSlim limite=new(2);
    internal static async Task<object> ConsultarAsync(PedidoIndices p,IReadOnlyList<DispositivoInventariado> inventario,CancellationToken ct)
    {
        if(p.Oid is not {Length:>=5 and <=256} || !Regex.IsMatch(p.Oid,@"\A1\.3(?:\.(?:0|[1-9][0-9]{0,9})){2,126}\z") ||
            p.Oid.Split('.').Any(x=>!uint.TryParse(x,out _)))throw new InvalidDataException("OID base inválido.");
        var d=inventario.SingleOrDefault(x=>x.Id==p.Alvo&&x.SnmpEnabled)??throw new InvalidDataException("Ativo SNMP não encontrado.");
        if(!await limite.WaitAsync(0,ct))throw new InvalidDataException("Aguarde as consultas de índices.");
        using var prazo=CancellationTokenSource.CreateLinkedTokenSource(ct);
        prazo.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            var ip=IPAddress.TryParse(d.Address,out var literal)?literal:
                (await Dns.GetHostAddressesAsync(d.Address,AddressFamily.InterNetwork,prazo.Token)).First();
            var vars=await new ClienteSnmp().PercorrerAsync(new IPEndPoint(ip,d.SnmpPort),d,p.Oid,prazo.Token,maxItems:256);
            var indices=vars.Where(x=>x.Oid.StartsWith(p.Oid+".",StringComparison.Ordinal)&&
                x.Value.Kind is (TipoSnmp.Integer or TipoSnmp.Counter32 or TipoSnmp.Counter64 or TipoSnmp.Gauge or TipoSnmp.TimeTicks))
                .Select(x=>x.Oid[(p.Oid.Length+1)..]).Distinct().ToArray();
            return new {indices,parcial=vars.Count>=256};
        }
        finally{limite.Release();}
    }
}
