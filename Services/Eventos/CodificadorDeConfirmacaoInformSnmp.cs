using System.Buffers;

namespace Netgatewaysaver.Services.Eventos;

public static class CodificadorDeConfirmacaoInformSnmp
{
    public static byte[] CriarRespostaV1V2c(ReadOnlySpan<byte> datagrama)
    {
        var mensagem = LerTlv(datagrama, 0, out int fimMensagem);
        if (mensagem.Tag != 0x30 || fimMensagem != datagrama.Length)
            throw new InvalidDataException("Mensagem SNMP BER inválida.");

        ReadOnlySpan<byte> corpo = mensagem.Conteudo;
        int posicao = 0;
        var versao = LerTlv(corpo, posicao, out posicao);
        if (versao.Tag != 0x02 || versao.Conteudo.Length != 1 || versao.Conteudo[0] != 1)
            throw new InvalidDataException("Somente SNMPv2c Inform pode receber ACK neste fluxo.");
        var comunidade = LerTlv(corpo, posicao, out posicao);
        if (comunidade.Tag != 0x04 || comunidade.Conteudo.Length is < 1 or > 255)
            throw new InvalidDataException("Comunidade SNMP inválida.");
        var pdu = LerTlv(corpo, posicao, out posicao);
        if (pdu.Tag != 0xA6 || posicao != corpo.Length)
            throw new InvalidDataException("A mensagem não contém uma PDU InformRequest SNMPv2c.");

        ReadOnlySpan<byte> dadosPdu = pdu.Conteudo;
        int p = 0;
        var requestId = LerTlv(dadosPdu, p, out p);
        if (requestId.Tag != 0x02 || requestId.Conteudo.Length is < 1 or > 4)
            throw new InvalidDataException("Request-ID inválido na PDU InformRequest.");
        var status = LerTlv(dadosPdu, p, out p);
        var indice = LerTlv(dadosPdu, p, out p);
        var varbinds = LerTlv(dadosPdu, p, out p);
        if (status.Tag != 0x02 || indice.Tag != 0x02 || varbinds.Tag != 0x30 || p != dadosPdu.Length)
            throw new InvalidDataException("Estrutura da PDU InformRequest inválida.");

        byte[] respostaPdu = MontarSequencia(0xA2,
            Concatenar(requestId.Codificado, new byte[] { 0x02, 0x01, 0x00 }, new byte[] { 0x02, 0x01, 0x00 }, varbinds.Codificado));
        return MontarSequencia(0x30, Concatenar(versao.Codificado, comunidade.Codificado, respostaPdu));
    }

    private static Tlv LerTlv(ReadOnlySpan<byte> dados, int inicio, out int fim)
    {
        if (inicio < 0 || inicio > dados.Length - 2) throw new InvalidDataException("TLV BER truncado.");
        int pos = inicio;
        byte tag = dados[pos++];
        int primeiro = dados[pos++];
        int tamanho;
        if ((primeiro & 0x80) == 0) tamanho = primeiro;
        else
        {
            int quantidade = primeiro & 0x7F;
            if (quantidade is 0 or > 3 || pos > dados.Length - quantidade || dados[pos] == 0)
                throw new InvalidDataException("Comprimento BER inválido.");
            tamanho = 0;
            for (int i = 0; i < quantidade; i++) tamanho = checked((tamanho << 8) | dados[pos++]);
            if (tamanho < 128 || (quantidade > 1 && tamanho < (1 << (8 * (quantidade - 1)))))
                throw new InvalidDataException("Comprimento BER não canônico.");
        }
        if (tamanho > dados.Length - pos) throw new InvalidDataException("Conteúdo BER truncado.");
        fim = checked(pos + tamanho);
        return new Tlv(tag, dados.Slice(pos, tamanho).ToArray(), dados.Slice(inicio, fim - inicio).ToArray());
    }

    private static byte[] MontarSequencia(byte tag, byte[] conteudo)
    {
        var saida = new ArrayBufferWriter<byte>(conteudo.Length + 6);
        Escrever(saida, tag);
        EscreverComprimento(saida, conteudo.Length);
        Escrever(saida, conteudo);
        return saida.WrittenSpan.ToArray();
    }

    private static void EscreverComprimento(IBufferWriter<byte> destino, int tamanho)
    {
        if (tamanho < 128) { Escrever(destino, (byte)tamanho); return; }
        Span<byte> bytes = stackalloc byte[4];
        int quantidade = 0;
        int valor = tamanho;
        while (valor > 0) { bytes[3 - quantidade++] = (byte)valor; valor >>= 8; }
        Escrever(destino, (byte)(0x80 | quantidade));
        Escrever(destino, bytes[(4 - quantidade)..]);
    }

    private static void Escrever(IBufferWriter<byte> destino, byte valor)
    {
        Span<byte> span = destino.GetSpan(1); span[0] = valor; destino.Advance(1);
    }

    private static void Escrever(IBufferWriter<byte> destino, ReadOnlySpan<byte> valores)
    {
        valores.CopyTo(destino.GetSpan(valores.Length)); destino.Advance(valores.Length);
    }

    private static byte[] Concatenar(params byte[][] partes)
    {
        int tamanho = partes.Sum(x => x.Length);
        byte[] resultado = new byte[tamanho];
        int offset = 0;
        foreach (byte[] parte in partes) { parte.CopyTo(resultado, offset); offset += parte.Length; }
        return resultado;
    }

    private sealed record Tlv(byte Tag, byte[] Conteudo, byte[] Codificado);
}
