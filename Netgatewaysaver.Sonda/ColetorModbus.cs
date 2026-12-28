using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;

namespace Netgatewaysaver.Sonda;

internal sealed class ColetorModbus
{
    private readonly ConcurrentDictionary<string,SemaphoreSlim> travas=new(StringComparer.Ordinal);

    internal async Task<(double,string)> MedirAsync(Medicao m,CancellationToken ct)
    {
        if(!ConsultaModbus.Validar(m)) throw new InvalidDataException();
        var c=ConsultaModbus.Interpretar(m.Campo)!;
        var ip=IPAddress.Parse(m.Alvo);
        int porta=m.Porta??502;
        string alvo=$"{ip}:{porta}";
        if(!(Environment.GetEnvironmentVariable("NGS_MODBUS_ALVOS")??"")
            .Split(',',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries).Contains(alvo,StringComparer.Ordinal))
            throw new InvalidDataException("Destino Modbus não autorizado localmente.");
        var trava=travas.GetOrAdd(ip.ToString(),_=>new SemaphoreSlim(1,1));
        await trava.WaitAsync(ct);
        try
        {
            using var cliente=new TcpClient(AddressFamily.InterNetwork);
            await cliente.ConnectAsync(ip,porta,ct);
            using var fluxo=cliente.GetStream();
            byte[] pedido=new byte[12];
            ushort transacao=(ushort)RandomNumberGenerator.GetInt32(0,65536);
            BinaryPrimitives.WriteUInt16BigEndian(pedido,transacao);
            BinaryPrimitives.WriteUInt16BigEndian(pedido.AsSpan(4),6);
            pedido[6]=c.Unidade;
            pedido[7]=c.Funcao;
            BinaryPrimitives.WriteUInt16BigEndian(pedido.AsSpan(8),c.Endereco);
            BinaryPrimitives.WriteUInt16BigEndian(pedido.AsSpan(10),(ushort)c.Quantidade);
            await fluxo.WriteAsync(pedido,ct);
            byte[] cabecalho=new byte[7];
            await fluxo.ReadExactlyAsync(cabecalho,ct);
            int tamanho=BinaryPrimitives.ReadUInt16BigEndian(cabecalho.AsSpan(4));
            if(BinaryPrimitives.ReadUInt16BigEndian(cabecalho)!=transacao ||
                BinaryPrimitives.ReadUInt16BigEndian(cabecalho.AsSpan(2))!=0 ||
                cabecalho[6]!=c.Unidade || tamanho is <3 or >254)
                throw new InvalidDataException("Resposta Modbus inválida.");
            byte[] pdu=new byte[tamanho-1];
            await fluxo.ReadExactlyAsync(pdu,ct);
            if(pdu[0]==(c.Funcao|0x80) && pdu.Length==2)
                throw new IOException("Exceção Modbus "+pdu[1]);
            int esperado=c.Funcao<=2?1:c.Quantidade*2;
            if(pdu[0]!=c.Funcao || pdu.Length!=esperado+2 || pdu[1]!=esperado)
                throw new InvalidDataException("Comprimento Modbus inválido.");
            double valor=Decodificar(c,pdu[2..]);
            if(!double.IsFinite(valor)) throw new InvalidDataException("Valor Modbus não numérico.");
            return (valor,m.Unidade);
        }
        finally
        {
            try { await Task.Delay(150,ct); }
            finally { trava.Release(); }
        }
    }

    internal static double Decodificar(ConsultaModbus c,byte[] dados)
    {
        if(c.Formato=="bit") return dados[0]&1;
        if(c.Ordem=="le") Array.Reverse(dados);
        else if(c.Ordem=="swapwords")
            for(int i=0,j=dados.Length-2;i<j;i+=2,j-=2)
            {
                (dados[i],dados[j])=(dados[j],dados[i]);
                (dados[i+1],dados[j+1])=(dados[j+1],dados[i+1]);
            }
        else if(c.Ordem=="swapbytes")
            for(int i=0;i<dados.Length;i+=2) (dados[i],dados[i+1])=(dados[i+1],dados[i]);
        return c.Formato switch
        {
            "u16"=>BinaryPrimitives.ReadUInt16BigEndian(dados),
            "i16"=>BinaryPrimitives.ReadInt16BigEndian(dados),
            "u32"=>BinaryPrimitives.ReadUInt32BigEndian(dados),
            "i32"=>BinaryPrimitives.ReadInt32BigEndian(dados),
            "u64"=>BinaryPrimitives.ReadUInt64BigEndian(dados),
            "i64"=>BinaryPrimitives.ReadInt64BigEndian(dados),
            "f32"=>BinaryPrimitives.ReadSingleBigEndian(dados),
            "f64"=>BinaryPrimitives.ReadDoubleBigEndian(dados),
            _=>throw new InvalidDataException()
        };
    }
}
