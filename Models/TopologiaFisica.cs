namespace Netgatewaysaver.Models;

public enum CamadaDeRede { L1, L2, L3, MPLS, Desconhecida }
public enum TipoDePontoFisico { Pop, Rack, Chassi, Placa, Porta, Odf, Bandeja, Emenda, Caixa, Site, Outro }
public enum OrigemDeEvidenciaTopologica { InventarioManual, Snmp, Lldp, Cdp, Netconf, ApiFabricante, NmsOptico, DescobertaDeCamada2, Inferencia }

public sealed record PontoFisicoDeRede(
    Guid Id,
    string Nome,
    TipoDePontoFisico Tipo,
    string Localizacao,
    string? IdentificadorExterno = null,
    string? Equipamento = null,
    string? Observacao = null);

public sealed record TrechoDeFibra(
    Guid Id,
    Guid OrigemId,
    Guid DestinoId,
    string IdentificadorDoCabo,
    int? Fibra,
    double? DistanciaKm,
    double? AtenuacaoDb,
    string TipoDeFibra,
    string Estado,
    string? Circuito = null);

public sealed record EnlaceInventariado(
    Guid Id,
    Guid PontaAId,
    Guid PontaBId,
    CamadaDeRede Camada,
    string Protocolo,
    double? CapacidadeBitsPorSegundo,
    int? Vlan,
    string? VrF,
    string? Circuito,
    OrigemDeEvidenciaTopologica Evidencia,
    double Confianca,
    DateTime AtualizadoEmUtc,
    bool Confirmado);

public sealed record VizinhancaDeProtocolo(
    Guid EquipamentoLocalId,
    string InterfaceLocal,
    string IdentidadeRemota,
    string InterfaceRemota,
    string Protocolo,
    OrigemDeEvidenciaTopologica Evidencia,
    DateTime DescobertoEmUtc);
