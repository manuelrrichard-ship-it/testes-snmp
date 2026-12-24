using System.Buffers.Binary;

namespace Netgatewaysaver.Services;

public static class NormalizadorDeQuadrosCapturados
{
    private const int Nulo = 0;
    private const int Ethernet = 1;
    private const int IpBruto = 12;
    private const int Retorno = 108;
    private const int LinuxCozido = 113;
    private const int LinuxCozidoV2 = 276;
    private const int TamanhoEthernet = 14;
    private const int TamanhoMaximoDoQuadro = 1_048_576;
    private const int TamanhoLinuxCozido = 16;
    private const int TamanhoLinuxCozidoV2 = 20;
    private const ushort TipoHardwareEthernet = 1;

    public static bool TentarNormalizar(
        int tipoDeEnlace,
        byte[] quadroCapturado,
        out byte[] quadroEthernet,
        out string motivo) =>
        TentarNormalizar(tipoDeEnlace, quadroCapturado, out quadroEthernet, out motivo, out _, out _);

    public static bool TentarNormalizar(
        int tipoDeEnlace,
        byte[] quadroCapturado,
        out byte[] quadroEthernet,
        out string motivo,
        out bool origemFisicaDisponivel,
        out bool destinoFisicoDisponivel)
    {
        ArgumentNullException.ThrowIfNull(quadroCapturado);
        quadroEthernet = [];
        motivo = string.Empty;
        origemFisicaDisponivel = false;
        destinoFisicoDisponivel = false;
        if (quadroCapturado.Length > TamanhoMaximoDoQuadro)
        {
            motivo = "Quadro capturado excede o limite de 1 MiB.";
            return false;
        }

        switch (tipoDeEnlace)
        {
            case Ethernet:
                if (quadroCapturado.Length < TamanhoEthernet)
                {
                    motivo = "Quadro Ethernet menor que o cabeçalho mínimo.";
                    return false;
                }

                quadroEthernet = quadroCapturado;
                origemFisicaDisponivel = true;
                destinoFisicoDisponivel = true;
                return true;

            case LinuxCozido:
                return TentarConverterLinuxCozido(quadroCapturado, false, out quadroEthernet, out motivo, out origemFisicaDisponivel);

            case LinuxCozidoV2:
                return TentarConverterLinuxCozido(quadroCapturado, true, out quadroEthernet, out motivo, out origemFisicaDisponivel);

            case IpBruto:
                return TentarConverterIpBruto(quadroCapturado, out quadroEthernet, out motivo);

            case Nulo:
                return TentarConverterRetorno(quadroCapturado, false, out quadroEthernet, out motivo);

            case Retorno:
                return TentarConverterRetorno(quadroCapturado, true, out quadroEthernet, out motivo);

            default:
                motivo = $"Tipo de enlace {tipoDeEnlace} não suportado pelo normalizador.";
                return false;
        }
    }

    private static bool TentarConverterLinuxCozido(
        byte[] quadro,
        bool versaoDois,
        out byte[] ethernet,
        out string motivo,
        out bool origemFisicaDisponivel)
    {
        int tamanhoCabecalho = versaoDois ? TamanhoLinuxCozidoV2 : TamanhoLinuxCozido;
        ethernet = [];
        motivo = string.Empty;
        origemFisicaDisponivel = false;

        if (quadro.Length < tamanhoCabecalho)
        {
            motivo = versaoDois
                ? "Cabeçalho Linux Cooked v2 truncado."
                : "Cabeçalho Linux Cooked v1 truncado.";
            return false;
        }

        ushort protocolo = versaoDois
            ? BinaryPrimitives.ReadUInt16BigEndian(quadro.AsSpan(0, 2))
            : BinaryPrimitives.ReadUInt16BigEndian(quadro.AsSpan(14, 2));
        ushort tipoHardware = versaoDois
            ? BinaryPrimitives.ReadUInt16BigEndian(quadro.AsSpan(8, 2))
            : BinaryPrimitives.ReadUInt16BigEndian(quadro.AsSpan(2, 2));
        int tamanhoEndereco = versaoDois ? quadro[11] : BinaryPrimitives.ReadUInt16BigEndian(quadro.AsSpan(4, 2));
        int deslocamentoEndereco = versaoDois ? 12 : 6;
        if (tamanhoEndereco > 8)
        {
            motivo = "Comprimento do endereço físico excede o campo Linux Cooked.";
            return false;
        }

        ethernet = new byte[TamanhoEthernet + quadro.Length - tamanhoCabecalho];
        origemFisicaDisponivel = tipoHardware == TipoHardwareEthernet && tamanhoEndereco >= 6;
        if (origemFisicaDisponivel)
            quadro.AsSpan(deslocamentoEndereco, 6).CopyTo(ethernet.AsSpan(6, 6));

        BinaryPrimitives.WriteUInt16BigEndian(ethernet.AsSpan(12, 2), protocolo);
        quadro.AsSpan(tamanhoCabecalho).CopyTo(ethernet.AsSpan(TamanhoEthernet));
        return true;
    }

    private static bool TentarConverterIpBruto(byte[] quadro, out byte[] ethernet, out string motivo)
    {
        ethernet = [];
        motivo = string.Empty;

        if (quadro.Length == 0)
        {
            motivo = "Pacote IP bruto vazio.";
            return false;
        }

        return CriarEthernetParaIp(quadro, out ethernet, out motivo);
    }

    private static bool TentarConverterRetorno(
        byte[] quadro,
        bool ordemDeRede,
        out byte[] ethernet,
        out string motivo)
    {
        ethernet = [];
        motivo = string.Empty;
        if (quadro.Length < 5)
        {
            motivo = "Cabeçalho de loopback truncado.";
            return false;
        }

        uint familia = ordemDeRede
            ? BinaryPrimitives.ReadUInt32BigEndian(quadro.AsSpan(0, 4))
            : BitConverter.ToUInt32(quadro, 0);
        ReadOnlySpan<byte> pacoteIp = quadro.AsSpan(4);
        int versao = pacoteIp[0] >> 4;
        bool familiaIpv4 = familia == 2 && versao == 4;
        bool familiaIpv6 = (familia is 10 or 24 or 28 or 30) && versao == 6;

        if (!familiaIpv4 && !familiaIpv6)
        {
            motivo = "Família de endereço ou versão IP não reconhecida no cabeçalho de loopback.";
            return false;
        }

        return CriarEthernetParaIp(pacoteIp, out ethernet, out motivo);
    }

    private static bool CriarEthernetParaIp(ReadOnlySpan<byte> pacoteIp, out byte[] ethernet, out string motivo)
    {
        ethernet = [];
        motivo = string.Empty;

        if (pacoteIp.Length == 0)
        {
            motivo = "Pacote IP vazio.";
            return false;
        }

        if (pacoteIp.Length > TamanhoMaximoDoQuadro - TamanhoEthernet)
        {
            motivo = "Pacote IP convertido excederia o limite de 1 MiB.";
            return false;
        }

        int versao = pacoteIp[0] >> 4;
        ushort tipo;
        int tamanhoMinimo;
        if (versao == 4)
        {
            tipo = 0x0800;
            tamanhoMinimo = 20;
        }
        else if (versao == 6)
        {
            tipo = 0x86DD;
            tamanhoMinimo = 40;
        }
        else
        {
            motivo = "Versão IP desconhecida no pacote capturado.";
            return false;
        }

        if (pacoteIp.Length < tamanhoMinimo)
        {
            motivo = "Cabeçalho IP bruto truncado.";
            return false;
        }

        if (versao == 4)
        {
            int tamanhoCabecalhoIpv4 = (pacoteIp[0] & 0x0F) * 4;
            if (tamanhoCabecalhoIpv4 < 20 || tamanhoCabecalhoIpv4 > pacoteIp.Length)
            {
                motivo = "Comprimento IHL inválido ou cabeçalho IPv4 truncado.";
                return false;
            }

            int tamanhoTotalIpv4 = BinaryPrimitives.ReadUInt16BigEndian(pacoteIp.Slice(2, 2));
            if (tamanhoTotalIpv4 < tamanhoCabecalhoIpv4)
            {
                motivo = "Comprimento total IPv4 menor que o cabeçalho.";
                return false;
            }
        }

        ethernet = new byte[TamanhoEthernet + pacoteIp.Length];
        BinaryPrimitives.WriteUInt16BigEndian(ethernet.AsSpan(12, 2), tipo);
        pacoteIp.CopyTo(ethernet.AsSpan(TamanhoEthernet));
        return true;
    }
}
