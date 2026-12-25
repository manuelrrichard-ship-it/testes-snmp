namespace Netgatewaysaver.Models;

public enum ProtocoloDeGerenciamento { SnmpV1, SnmpV2c, SnmpV3, Netconf, Restconf, HttpApi, Gnmi, Syslog, StreamingTelemetry, Proprietario, Desconhecido }
public enum EstadoDoAdaptador { Planejado, ContratoDisponivel, EmDesenvolvimento, Experimental, ValidadoEmLaboratorio, ValidadoEmProducao, Descontinuado }

public sealed record IdentidadeDeEquipamento(string Fabricante, string Familia, string Modelo,
    string VersaoDeSoftware, string? NumeroDeSerie, string? IdentificadorDeGerenciamento);

public sealed record CapacidadeDeAdaptador(string Identificador, string Descricao,
    IReadOnlySet<ProtocoloDeGerenciamento> Protocolos, EstadoDoAdaptador Estado,
    string? VersaoMinimaDeFirmware = null, string? VersaoMaximaValidada = null);

public sealed record ContextoDeConexaoDeEquipamento(string Endereco, int Porta,
    ProtocoloDeGerenciamento Protocolo, string PerfilDeCredencial, TimeSpan Timeout,
    bool ValidarCertificadoTls = true);

public sealed record ResultadoDeDescobertaDeEquipamento(IdentidadeDeEquipamento Identidade,
    DateTimeOffset ColetadoEmUtc, string Adaptador, string VersaoDoAdaptador,
    IReadOnlyList<string> Avisos);
