namespace Netgatewaysaver.Models;

public enum EstadoDaOrdemDeServico { Aberta, Atribuida, EmDeslocamento, EmExecucao, AguardandoMaterial, AguardandoTerceiro, AguardandoNoc, Concluida, Validada, Rejeitada, Cancelada }
public enum TipoDeAtividadeDeCampo { Instalacao, Ativacao, ManutencaoPreventiva, ManutencaoCorretiva, ReparoDeFibra, FusaoDeFibra, TrocaDeEquipamento, Configuracao, Inspecao, MedicaoOptica, Vistoria, Outro }
public enum TipoDeEvidenciaDeCampo { Foto, Video, Documento, ArquivoDeMedicao, Assinatura, Outro }
public enum SeveridadeDaPendencia { Baixa, Media, Alta, Critica }

public sealed record OrdemDeServicoDeCampo(
    Guid Id, string Numero, string Titulo, string Descricao, TipoDeAtividadeDeCampo Tipo,
    EstadoDaOrdemDeServico Estado, string? ClienteId, string? CircuitoId, string? EquipamentoId,
    string? PortaId, string? OltId, string? CtoId, string? EnlaceId,
    Guid CriadaPorId, string CriadaPor, Guid? TecnicoResponsavelId, string? TecnicoResponsavel,
    DateTimeOffset CriadaEmUtc, DateTimeOffset AtualizadaEmUtc, DateTimeOffset? PrazoUtc,
    string Prioridade, long Versao);

public sealed record EventoDaOrdemDeServico(
    Guid Id, Guid OrdemDeServicoId, long Sequencia, string TipoEvento, string Descricao,
    Guid AutorId, string Autor, string PerfilDoAutor, DateTimeOffset OcorridoEmUtc,
    string? EstadoAnterior, string? EstadoNovo, string? CorrelacaoId);

public sealed record RegistroDeExecucaoDeCampo(
    Guid Id, Guid OrdemDeServicoId, Guid TecnicoId, string Tecnico,
    DateTimeOffset InicioUtc, DateTimeOffset? FimUtc, string AtividadeExecutada,
    string Resultado, string? Diagnostico, string? SolucaoAplicada,
    string? EquipamentoId, string? PortaId, string? CircuitoId, string? CtoId,
    double? Latitude, double? Longitude, string? ObservacaoDeLocalizacao);

public sealed record EvidenciaDeCampo(
    Guid Id, Guid OrdemDeServicoId, Guid? RegistroDeExecucaoId, TipoDeEvidenciaDeCampo Tipo,
    string NomeOriginal, string NomeArmazenado, string ContentType, long TamanhoBytes,
    string Sha256, Guid EnviadaPorId, DateTimeOffset EnviadaEmUtc, string Classificacao);

public sealed record MedicaoDeCampo(
    Guid Id, Guid OrdemDeServicoId, Guid? RegistroDeExecucaoId, string Grandeza,
    double Valor, string Unidade, string Instrumento, string? IdentificacaoDoInstrumento,
    DateTimeOffset MedidaEmUtc, string PontoDeMedicao, string? Observacao);

public sealed record PendenciaDeCampo(
    Guid Id, Guid OrdemDeServicoId, string Descricao, SeveridadeDaPendencia Severidade,
    string ResponsavelPelaResolucao, DateTimeOffset CriadaEmUtc, DateTimeOffset? ResolvidaEmUtc,
    string? Resolucao, Guid CriadaPorId);

public sealed record ResumoDeAtividadeDeCampo(
    OrdemDeServicoDeCampo Ordem, IReadOnlyList<EventoDaOrdemDeServico> Historico,
    IReadOnlyList<RegistroDeExecucaoDeCampo> Execucoes, IReadOnlyList<EvidenciaDeCampo> Evidencias,
    IReadOnlyList<MedicaoDeCampo> Medicoes, IReadOnlyList<PendenciaDeCampo> Pendencias);
