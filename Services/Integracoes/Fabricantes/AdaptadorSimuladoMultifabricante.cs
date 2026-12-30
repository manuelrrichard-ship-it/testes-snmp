using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services.Integracoes.Fabricantes;

public sealed class AdaptadorSimuladoMultifabricante : IAdaptadorDeEquipamento,
    IAdaptadorDeInterfaces, IAdaptadorDeMetricas, IAdaptadorDeRotasNormalizadas,
    IAdaptadorDeCanaisOpticos, IAdaptadorDeAlarmes
{
    public string Identificador => "simulador.multifabricante.v1";
    public string Fabricante => "Simulador";
    public IReadOnlyCollection<CapacidadeDeAdaptador> Capacidades { get; } =
    [
        new("interfaces", "Inventário e contadores normalizados de interfaces", new HashSet<ProtocoloDeGerenciamento> { ProtocoloDeGerenciamento.Desconhecido }, EstadoDoAdaptador.Experimental),
        new("metricas", "Métricas normalizadas de desempenho", new HashSet<ProtocoloDeGerenciamento> { ProtocoloDeGerenciamento.Desconhecido }, EstadoDoAdaptador.Experimental),
        new("rotas", "Tabela de rotas e estado de instalação simulado", new HashSet<ProtocoloDeGerenciamento> { ProtocoloDeGerenciamento.Desconhecido }, EstadoDoAdaptador.Experimental),
        new("optica", "Telemetria óptica e canais DWDM simulados", new HashSet<ProtocoloDeGerenciamento> { ProtocoloDeGerenciamento.Desconhecido }, EstadoDoAdaptador.Experimental),
        new("alarmes", "Alarmes normalizados simulados", new HashSet<ProtocoloDeGerenciamento> { ProtocoloDeGerenciamento.Desconhecido }, EstadoDoAdaptador.Experimental)
    ];

    public bool Reconhece(IdentidadeDeEquipamento identidade) =>
        identidade is not null && identidade.Fabricante.Equals(Fabricante, StringComparison.OrdinalIgnoreCase);

    public Task<ResultadoDeDescobertaDeEquipamento> DescobrirIdentidadeAsync(
        ContextoDeConexaoDeEquipamento contexto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        cancellationToken.ThrowIfCancellationRequested();
        var identidade = new IdentidadeDeEquipamento(Fabricante, "Laboratorio", "Roteador-Simulado",
            "sim-1.0", "SIM-0001", contexto.Endereco);
        return Task.FromResult(new ResultadoDeDescobertaDeEquipamento(identidade,
            DateTimeOffset.UtcNow, Identificador, "1.0.0",
            ["Dados sintéticos de laboratório. Não representam leitura de equipamento real."]));
    }

    public Task<ResultadoDeColeta<InterfaceNormalizada>> ColetarInterfacesAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default)
    {
        Validar(conexao, contexto, cancellationToken);
        DateTimeOffset instante = contexto.SolicitadoEmUtc;
        IReadOnlyList<InterfaceNormalizada> itens =
        [
            new("if-1", "GigabitEthernet0/0/1", "Uplink principal", EstadoOperacionalDeInterface.Up,
                1_000_000_000, 8_412_000_000, 12_710_000_000, 2, 0, instante, Identificador),
            new("if-2", "TenGigabitEthernet0/0/2", "Transporte", EstadoOperacionalDeInterface.Up,
                10_000_000_000, 82_412_000_000, 91_710_000_000, 0, 0, instante, Identificador),
            new("if-3", "GigabitEthernet0/0/3", "Acesso", EstadoOperacionalDeInterface.Down,
                1_000_000_000, 0, 0, 0, 0, instante, Identificador)
        ];
        return Task.FromResult(CriarResultado(itens, instante));
    }

    public Task<ResultadoDeColeta<AmostraDeMetricaNormalizada>> ColetarMetricasAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default)
    {
        Validar(conexao, contexto, cancellationToken);
        DateTimeOffset instante = contexto.SolicitadoEmUtc;
        IReadOnlyList<AmostraDeMetricaNormalizada> itens =
        [
            new("cpu.utilizacao", "Utilização de CPU", 37.5, UnidadeDeMedida.Percentual, instante, Identificador),
            new("memoria.utilizacao", "Utilização de memória", 62.0, UnidadeDeMedida.Percentual, instante, Identificador),
            new("temperatura.chassi", "Temperatura do chassi", 41.2, UnidadeDeMedida.GrausCelsius, instante, Identificador),
            new("trafego.uplink.rx", "Tráfego recebido no uplink", 425_000_000, UnidadeDeMedida.BitsPorSegundo, instante, Identificador),
            new("trafego.uplink.tx", "Tráfego transmitido no uplink", 280_000_000, UnidadeDeMedida.BitsPorSegundo, instante, Identificador)
        ];
        return Task.FromResult(CriarResultado(itens, instante));
    }

    public Task<ResultadoDeColeta<RotaNormalizada>> ColetarRotasAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default)
    {
        Validar(conexao, contexto, cancellationToken);
        DateTimeOffset instante = contexto.SolicitadoEmUtc;
        IReadOnlyList<RotaNormalizada> itens =
        [
            new("203.0.113.0/24", "192.0.2.2", "BGP", 20, 100, "64520:100", "64520 64530", "200", true, instante, Identificador),
            new("198.51.100.0/24", "192.0.2.6", "OSPF", 110, 20, null, null, null, true, instante, Identificador),
            new("2001:db8:100::/48", "2001:db8::2", "BGP", 20, 100, null, "64520 64540", "150", true, instante, Identificador)
        ];
        return Task.FromResult(CriarResultado(itens, instante));
    }

    public Task<ResultadoDeColeta<CanalOpticoNormalizado>> ColetarCanaisOpticosAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default)
    {
        Validar(conexao, contexto, cancellationToken);
        DateTimeOffset instante = contexto.SolicitadoEmUtc;
        IReadOnlyList<CanalOpticoNormalizado> itens =
        [
            new("och-193.1", "OTU4-1", 193.1, 1552.52, 1.8, -8.4, 31.5, 1e-5, 0, instante, Identificador, "dwdm-lab"),
            new("och-193.2", "OTU4-2", 193.2, 1551.72, 2.1, -14.8, 24.0, 8e-4, 1e-7, instante, Identificador, "dwdm-lab")
        ];
        return Task.FromResult(CriarResultado(itens, instante));
    }

    public Task<ResultadoDeColeta<AlarmeNormalizado>> ColetarAlarmesAsync(
        ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken = default)
    {
        Validar(conexao, contexto, cancellationToken);
        DateTimeOffset instante = contexto.SolicitadoEmUtc;
        IReadOnlyList<AlarmeNormalizado> itens =
        [
            new("sim-alarm-001", "if-3.down", "Interface indisponível", "Interface de acesso simulada em estado down.",
                TipoDeAlarmeNormalizado.Maior, instante.AddMinutes(-4), instante, true, Identificador, "if-3"),
            new("sim-alarm-002", "optical.rx.low", "Potência óptica baixa", "Leitura sintética abaixo do limite de laboratório.",
                TipoDeAlarmeNormalizado.Critico, instante.AddMinutes(-2), instante, true, Identificador, "och-193.2")
        ];
        return Task.FromResult(CriarResultado(itens, instante));
    }

    private ResultadoDeColeta<T> CriarResultado<T>(IReadOnlyList<T> itens, DateTimeOffset instante) =>
        new(itens, instante, instante, Identificador, "1.0.0",
            ["SIMULAÇÃO: valores sintéticos destinados a desenvolvimento e testes; não usar como estado operacional."], false);

    private static void Validar(ContextoDeConexaoDeEquipamento conexao, ContextoDeColeta contexto,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(conexao);
        ArgumentNullException.ThrowIfNull(contexto);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(contexto.IdentificadorDoDispositivo))
            throw new ArgumentException("Identificador do dispositivo é obrigatório.", nameof(contexto));
        if (contexto.JanelaMaximaDeDados < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(contexto), "Janela máxima de dados não pode ser negativa.");
    }
}
