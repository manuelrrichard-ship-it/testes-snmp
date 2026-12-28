using System.Security.Cryptography;
using System.Text;
using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Eventos;

public sealed class ServicoDeIncidentes(IRepositorioDeIncidentes repositorio)
{
    public async Task<IncidenteDeRede> RegistrarEventoAsync(EventoSyslog evento, EstadoDeSensor severidade,
        string ator = "motor-eventos", CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(evento);
        if (evento.Id == Guid.Empty || evento.RecebidoEmUtc.Offset != TimeSpan.Zero
            || string.IsNullOrWhiteSpace(evento.EnderecoDeOrigem) || evento.EnderecoDeOrigem.Length > 256
            || evento.Mensagem is null || evento.Mensagem.Length > 8192
            || !Enum.IsDefined(severidade) || string.IsNullOrWhiteSpace(ator) || ator.Length > 128)
            throw new ArgumentException("Evento, severidade ou ator inválido.");
        string chave = CriarChave(evento);
        for (int tentativa = 0; tentativa < 16; tentativa++)
        {
            var eventoJaProcessado = await repositorio.ObterPorEventoAsync(evento.Id, cancellationToken).ConfigureAwait(false);
            if (eventoJaProcessado is not null) return eventoJaProcessado;
            var existente = await repositorio.ObterAtivoPorChaveAsync(chave, cancellationToken).ConfigureAwait(false);
            DateTimeOffset agora = evento.RecebidoEmUtc;
            if (existente is null)
            {
                string titulo = evento.Hostname is { Length: > 0 } host
                    ? $"Evento em {host[..Math.Min(host.Length, 240)]}" : "Evento de rede";
                var novo = new IncidenteDeRede(Guid.NewGuid(), chave,
                    titulo, evento.Mensagem, severidade, EstadoDeIncidente.Aberto, agora, agora, null, 1,
                    evento.DadosSimulados, 1, [evento.Id], [new RegistroDeHistoricoDeIncidente(agora, ator, "Aberto", "Incidente criado a partir de evento.")]);
                try
                {
                    await repositorio.SalvarAsync(novo, null, cancellationToken).ConfigureAwait(false);
                    return novo;
                }
                catch (InvalidOperationException) when (tentativa < 15)
                {
                    await AguardarConflitoAsync(tentativa, cancellationToken).ConfigureAwait(false);
                    continue;
                }
            }
            if (existente.EventosRelacionados.Contains(evento.Id)) return existente;
            var atualizado = existente with
            {
                Severidade = (int)severidade > (int)existente.Severidade ? severidade : existente.Severidade,
                AtualizadoEmUtc = agora > existente.AtualizadoEmUtc ? agora : existente.AtualizadoEmUtc,
                QuantidadeDeEventos = checked(existente.QuantidadeDeEventos + 1),
                DadosSimulados = existente.DadosSimulados || evento.DadosSimulados,
                Versao = existente.Versao + 1,
                EventosRelacionados = existente.EventosRelacionados.Append(evento.Id).TakeLast(10000).ToArray(),
                Historico = existente.Historico.Append(new RegistroDeHistoricoDeIncidente(agora, ator,
                    "Evento correlacionado", evento.Mensagem.Length > 2048 ? evento.Mensagem[..2048] : evento.Mensagem)).TakeLast(10000).ToArray()
            };
            try
            {
                await repositorio.SalvarAsync(atualizado, existente.Versao, cancellationToken).ConfigureAwait(false);
                return atualizado;
            }
            catch (InvalidOperationException) when (tentativa < 15)
            {
                await AguardarConflitoAsync(tentativa, cancellationToken).ConfigureAwait(false);
            }
        }
        throw new InvalidOperationException("Não foi possível registrar o evento após conflitos concorrentes; tente novamente.");
    }

    public async Task<IncidenteDeRede> AlterarEstadoAsync(Guid id, EstadoDeIncidente novoEstado, string ator,
        string? observacao = null, long? versaoEsperada = null, CancellationToken cancellationToken = default)
    {
        if (id == Guid.Empty || !Enum.IsDefined(novoEstado) || string.IsNullOrWhiteSpace(ator) || ator.Length > 128
            || observacao?.Length > 2048) throw new ArgumentException("Alteração de incidente inválida.");
        var atual = await repositorio.ObterPorIdAsync(id, cancellationToken).ConfigureAwait(false)
            ?? throw new KeyNotFoundException("Incidente não encontrado.");
        if (versaoEsperada is not null && versaoEsperada != atual.Versao) throw new InvalidOperationException("Versão do incidente desatualizada.");
        bool permitido = (atual.Estado, novoEstado) switch
        {
            (EstadoDeIncidente.Aberto, EstadoDeIncidente.Reconhecido) => true,
            (EstadoDeIncidente.Reconhecido, EstadoDeIncidente.EmAtendimento) => true,
            (EstadoDeIncidente.Aberto, EstadoDeIncidente.EmAtendimento) => true,
            (EstadoDeIncidente.EmAtendimento, EstadoDeIncidente.Resolvido) => true,
            (EstadoDeIncidente.Reconhecido, EstadoDeIncidente.Resolvido) => true,
            (EstadoDeIncidente.Resolvido, EstadoDeIncidente.Encerrado) => true,
            (EstadoDeIncidente.Resolvido, EstadoDeIncidente.Aberto) => true,
            _ => false
        };
        if (!permitido) throw new InvalidOperationException($"Transição {atual.Estado} -> {novoEstado} não permitida.");
        DateTimeOffset agora = DateTimeOffset.UtcNow;
        var atualizado = atual with { Estado = novoEstado, AtualizadoEmUtc = agora,
            ResolvidoEmUtc = novoEstado == EstadoDeIncidente.Resolvido ? agora : novoEstado == EstadoDeIncidente.Aberto ? null : atual.ResolvidoEmUtc,
            Versao = atual.Versao + 1,
            Historico = atual.Historico.Append(new RegistroDeHistoricoDeIncidente(agora, ator, novoEstado.ToString(), observacao)).ToArray() };
        await repositorio.SalvarAsync(atualizado, atual.Versao, cancellationToken).ConfigureAwait(false);
        return atualizado;
    }

    private static Task AguardarConflitoAsync(int tentativa, CancellationToken cancellationToken)
    {
        int atraso = Math.Min(250, 10 << Math.Min(tentativa, 4)) + Random.Shared.Next(0, 25);
        return Task.Delay(atraso, cancellationToken);
    }

    public static string CriarChave(EventoSyslog evento)
    {
        Guid elementoId = Guid.Empty;
        string? metrica = null;
        bool eventoOptico = string.Equals(evento.Formato, "interno-optico", StringComparison.Ordinal)
            && string.Equals(evento.Aplicacao, "netgatewaysaver-optico", StringComparison.Ordinal)
            && evento.DadosEstruturados is not null
            && evento.DadosEstruturados.TryGetValue("elementoOpticoId", out string? elemento)
            && Guid.TryParse(elemento, out elementoId) && elementoId != Guid.Empty
            && evento.DadosEstruturados.TryGetValue("metrica", out metrica)
            && !string.IsNullOrWhiteSpace(metrica) && metrica.Length <= 128;
        string material = eventoOptico
            ? string.Join('|', "optico-v1", evento.EnderecoDeOrigem.ToLowerInvariant(), elementoId.ToString("N"), metrica!.ToLowerInvariant())
            : string.Join('|', evento.EnderecoDeOrigem.ToLowerInvariant(), evento.Hostname?.ToLowerInvariant() ?? "",
                evento.Aplicacao?.ToLowerInvariant() ?? "", evento.IdentificadorDaMensagem?.ToLowerInvariant() ?? "", evento.Facilidade,
                NormalizarMensagem(evento.Mensagem));
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }

    private static string NormalizarMensagem(string mensagem)
    {
        var partes = mensagem.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', partes.Take(24)).ToLowerInvariant();
    }
}
