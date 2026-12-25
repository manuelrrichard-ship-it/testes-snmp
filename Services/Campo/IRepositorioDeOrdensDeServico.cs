using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Campo;

public interface IRepositorioDeOrdensDeServico
{
    OrdemDeServicoDeCampo? Obter(Guid id);
    IReadOnlyList<OrdemDeServicoDeCampo> Listar(int quantidade, string? cursor);
    void Criar(OrdemDeServicoDeCampo ordem, EventoDaOrdemDeServico eventoInicial);
    void Atualizar(OrdemDeServicoDeCampo ordem, EventoDaOrdemDeServico evento);
    void AdicionarExecucao(RegistroDeExecucaoDeCampo registro, EventoDaOrdemDeServico evento);
    void AdicionarEvidencia(EvidenciaDeCampo evidencia, EventoDaOrdemDeServico evento);
    void AdicionarMedicao(MedicaoDeCampo medicao, EventoDaOrdemDeServico evento);
    void AdicionarPendencia(PendenciaDeCampo pendencia, EventoDaOrdemDeServico evento);
    void AtualizarPendencia(PendenciaDeCampo pendencia, EventoDaOrdemDeServico evento);
    ResumoDeAtividadeDeCampo? ObterResumo(Guid id);
}
