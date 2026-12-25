namespace Netgatewaysaver.Models;

public enum EstadoDePortaPon { Desconhecido, Ativa, Inativa, Falha, AdministrativamenteDesativada }
public enum TecnologiaPon { Gpon, XgsPon, Epon, XgPon, Combo, Desconhecida }
public enum EstadoDeCto { Desconhecido, Ativa, Alarme, Manutencao, Desativada }
public enum OrigemDeCoordenada { CadastroManual, GpsCampo, NmsFabricante, Importacao, Geocodificacao }

public sealed record PortaPonInventariada(
    Guid Id, Guid OltId, string Nome, TecnologiaPon Tecnologia, int Slot, int Porta,
    int? OnuRegistradas, int? OnuOnline, double? PotenciaTxDbm, double? PotenciaRxMediaDbm,
    EstadoDePortaPon Estado, string? PerfilOptico = null, DateTime AtualizadoEmUtc = default);

public sealed record OltInventariada(
    Guid Id, string Nome, string Fabricante, string Modelo, string Identificador,
    string Pop, string? EnderecoGerencia, int? QuantidadeDeSlots, int? QuantidadeDePortasPon,
    DateTime AtualizadoEmUtc, string? VersaoFirmware = null);

public sealed record CtoInventariada(
    Guid Id, string Identificador, string Pop, string Endereco,
    double Latitude, double Longitude, OrigemDeCoordenada OrigemCoordenada,
    double? AltitudeMetros, int CapacidadeDePortas, int PortasOcupadas,
    EstadoDeCto Estado, Guid? OltId, Guid? PortaPonId,
    string? IdentificadorDoSplitter, string? CaboAlimentador,
    string? CaboDeDistribuicao, double? PotenciaEntradaDbm,
    double? PotenciaSaidaDbm, DateTime AtualizadoEmUtc);

public sealed record VinculoCtoCliente(Guid CtoId, string IdentificadorDoServico,
    string IdentificadorExternoDoCrm, string? PortaDaCto, DateTime AtualizadoEmUtc);

public sealed record ResultadoDeValidacaoGeografica(bool Valido, IReadOnlyList<string> Erros);
