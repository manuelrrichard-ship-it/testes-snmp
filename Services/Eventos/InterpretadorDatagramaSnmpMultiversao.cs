using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class InterpretadorDatagramaSnmpMultiversao(
    IInterpretadorDatagramaSnmp interpretadorV1V2c,
    IInterpretadorDatagramaSnmp interpretadorV3) : IInterpretadorDatagramaSnmp
{
    public ValueTask<NotificacaoSnmp?> InterpretarAsync(ReadOnlyMemory<byte> datagrama,
        IPEndPoint origem, CancellationToken cancellationToken = default)
    {
        var interpretador = Selecionar(datagrama.Span);
        return interpretador.InterpretarAsync(datagrama, origem, cancellationToken);
    }

    public byte[]? CriarConfirmacao(ReadOnlyMemory<byte> datagrama) => Selecionar(datagrama.Span).CriarConfirmacao(datagrama);

    public void DescartarConfirmacao(ReadOnlyMemory<byte> datagrama)
    {
        try
        {
            if (Selecionar(datagrama.Span) is { } interpretador)
                interpretador.DescartarConfirmacao(datagrama);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException and not AccessViolationException)
        {
        }
    }

    private IInterpretadorDatagramaSnmp Selecionar(ReadOnlySpan<byte> datagrama)
    {
        int versao = LerVersaoBer(datagrama);
        return versao switch
        {
            0 or 1 => interpretadorV1V2c,
            3 => interpretadorV3,
            _ => throw new InvalidDataException("Versão SNMP não suportada pelo receptor.")
        };
    }

    private static int LerVersaoBer(ReadOnlySpan<byte> dados)
    {
        if (dados.Length < 5 || dados[0] != 0x30) throw new InvalidDataException("Mensagem BER SNMP inválida.");
        int indice = 1;
        int tamanhoSequencia = LerComprimento(dados, ref indice);
        if (tamanhoSequencia != dados.Length - indice || indice >= dados.Length || dados[indice++] != 0x02)
            throw new InvalidDataException("Sequência BER SNMP inválida.");
        int tamanhoInteiro = LerComprimento(dados, ref indice);
        if (tamanhoInteiro is < 1 or > 4 || tamanhoInteiro > dados.Length - indice)
            throw new InvalidDataException("Versão BER SNMP inválida.");
        int valor = 0;
        for (int i = 0; i < tamanhoInteiro; i++) valor = checked((valor << 8) | dados[indice++]);
        return valor;
    }

    private static int LerComprimento(ReadOnlySpan<byte> dados, ref int indice)
    {
        if (indice >= dados.Length) throw new InvalidDataException("Comprimento BER truncado.");
        int primeiro = dados[indice++];
        if ((primeiro & 0x80) == 0) return primeiro;
        int bytes = primeiro & 0x7F;
        if (bytes is < 1 or > 4 || bytes > dados.Length - indice) throw new InvalidDataException("Comprimento BER inválido.");
        int tamanho = 0;
        for (int i = 0; i < bytes; i++) tamanho = checked((tamanho << 8) | dados[indice++]);
        return tamanho;
    }
}
