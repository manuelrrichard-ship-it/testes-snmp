using System.Net;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Core.Contratos;

public interface IProtecaoSegredos
{
    byte[] Proteger(ReadOnlySpan<byte> dados, ReadOnlySpan<byte> contexto = default);
    byte[] Desproteger(ReadOnlySpan<byte> dadosProtegidos, ReadOnlySpan<byte> contexto = default);
}

public interface ILeitorDeRedesWifi
{
    Task<IReadOnlyList<EstadoDaRedeWifi>> ConsultarAsync(CancellationToken cancellationToken);
}

public interface ILeitorDePortasLocais
{
    IReadOnlyList<ConexaoLocal> Consultar();
}

public interface ILeitorDeVizinhosDeRede
{
    Task<IReadOnlyList<VizinhoDeRede>> ConsultarAsync(CancellationToken cancellationToken);
}

public interface ILocalizadorDeNmap
{
    string? Localizar(string? caminhoConfigurado);
}

public interface IVerificadorDePermissoesElevadas
{
    bool EstaElevado();
}

public interface IControladorDeCaptura
{
    bool EstaCapturando { get; }
    void Iniciar();
    void AtualizarInterfaces();
    void Parar();
}

public sealed record ConexaoLocal(
    string Protocolo, IPAddress EnderecoLocal, int PortaLocal,
    IPAddress? EnderecoRemoto, int? PortaRemota, string Estado, int? IdProcesso, string? NomeProcesso);

public sealed record VizinhoDeRede(
    IPAddress Endereco, string EnderecoFisico, string Interface, string Estado);

public enum EstadoDeDisponibilidadeDaFuncionalidade
{
    Disponivel,
    RequerPermissao,
    DependenciaAusente,
    ProvedorNaoConfigurado,
    NaoImplementadaNestaPlataforma,
    RequerVerificacaoEmTempoDeExecucao
}

public sealed record DisponibilidadeDaFuncionalidade(
    string Identificador,
    EstadoDeDisponibilidadeDaFuncionalidade Estado,
    string Descricao);
