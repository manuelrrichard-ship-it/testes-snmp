using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Noc;
using Netgatewaysaver.Services;

internal static class TestesFluxos
{
    private static void Exigir(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Resultado inesperado na coleta de fluxos.");
    }

    internal static byte[] NetFlow5()
    {
        var pacote = new byte[72];
        pacote[1] = 5;
        pacote[3] = 1;
        pacote[24] = 10;
        pacote[28] = 11;
        pacote[47] = 99;
        pacote[62] = 6;
        return pacote;
    }

    public static void Modelos()
    {
        var parser = new DecodificadorDeFluxos();
        var fonte = new IPEndPoint(IPAddress.Loopback, 3030);
        var agora = DateTimeOffset.UtcNow;
        var modelo = Convert.FromHexString("000A0028000000000000000000000001000200180100000400080004000C00040001000400040001");
        var dados = Convert.FromHexString("000A002400000000000000000000000101000014C0000201C00002020000020006000000");
        var retirada = Convert.FromHexString("000A00180000000000000000000000010002000801000000");
        byte[] invalido = [.. modelo, 0, 1, 0, 9];
        invalido[3] = (byte)invalido.Length;
        try { parser.Ler(invalido, fonte, agora); throw new InvalidOperationException(); }
        catch (InvalidDataException) { }
        Exigir(parser.Ler(dados, fonte, agora).Count == 0 && parser.ConjuntosSemModelo == 1);
        parser.Ler(modelo, fonte, agora);
        Exigir(parser.ModelosRecebidos == 1);
        parser.Ler(retirada, fonte, agora);
        Exigir(parser.Ler(dados, fonte, agora).Single().Bytes == 512);
        dados[15] = 2;
        Exigir(parser.Ler(dados, fonte, agora).Count == 0 && parser.ConjuntosSemModelo == 1);
    }

    public static void CabecalhoSflow()
    {
        var parser = new DecodificadorDeFluxos();
        var fonte = new IPEndPoint(IPAddress.Loopback, 6343);
        var pacote = new byte[164];
        void Campo(int p, uint n) => BinaryPrimitives.WriteUInt32BigEndian(pacote.AsSpan(p), n);
        Campo(0, 5); Campo(4, 1); Campo(24, 1); Campo(28, 1); Campo(32, 128); Campo(44, 400);
        Campo(64, 1); Campo(68, 1); Campo(72, 88); Campo(76, 1); Campo(80, 1500); Campo(88, 70);
        Convert.FromHexString("8100000186DD").CopyTo(pacote, 104);
        pacote[110] = 0x60;
        pacote[115] = 16;
        pacote[116] = 60;
        IPAddress.Parse("2001:db8::1").GetAddressBytes().CopyTo(pacote, 118);
        IPAddress.Parse("2001:db8::2").GetAddressBytes().CopyTo(pacote, 134);
        pacote[150] = 17;
        Convert.FromHexString("C0010035").CopyTo(pacote, 158);
        var fluxo = parser.Ler(pacote, fonte, DateTimeOffset.UtcNow).Single();
        Exigir(fluxo is { Amostragem: 400, Origem: "2001:db8::1", Destino: "2001:db8::2", Protocolo: 17, PortaDestino: 53, Bytes: 1500 });
        pacote[116] = 44;
        pacote[153] = 8;
        Exigir(parser.Ler(pacote, fonte, DateTimeOffset.UtcNow).Count == 0);
    }

    private static JsonElement Json(object valor) => JsonSerializer.SerializeToElement(valor, JsonSerializerOptions.Web);

    public static async Task OrigensAsync()
    {
        string? local = Environment.GetEnvironmentVariable("NGS_FLOW_BIND");
        string? fontes = Environment.GetEnvironmentVariable("NGS_FLOW_SOURCES");
        var pasta = Directory.CreateTempSubdirectory("ngs-udp-");
        try
        {
            IPEndPoint destino;
            using (var reserva = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
                destino = (IPEndPoint)reserva.Client.LocalEndPoint!;
            using var remetente = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            Environment.SetEnvironmentVariable("NGS_FLOW_BIND", destino.ToString());
            Environment.SetEnvironmentVariable("NGS_FLOW_SOURCES", "192.0.2.10");
            var receptor = new ReceptorDeFluxos(new ArquivoDeFluxos(pasta.FullName));
            using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var tarefa = receptor.ExecutarAsync(prazo.Token);
            try
            {
                Exigir(Json(receptor.Resumo()).GetProperty("ativo").GetBoolean());
                await remetente.SendAsync(NetFlow5(), destino, prazo.Token);
                while (Json(receptor.Resumo()).GetProperty("bloqueados").GetInt32() == 0) await Task.Delay(20, prazo.Token);
                Exigir(Json(receptor.Resumo()).GetProperty("registros").GetInt32() == 0 &&
                    Json(receptor.Serie.Consultar(60, DateTimeOffset.UtcNow)).GetProperty("comDados").GetInt32() == 0);
            }
            finally { await prazo.CancelAsync(); await tarefa; }
            Exigir(pasta.GetFiles().Length == 0);
        }
        finally
        {
            Environment.SetEnvironmentVariable("NGS_FLOW_BIND", local);
            Environment.SetEnvironmentVariable("NGS_FLOW_SOURCES", fontes);
            pasta.Delete(true);
        }
    }

    public static void Limite()
    {
        var receptor = new ReceptorDeFluxos(new ArquivoDeFluxos(""));
        var agora = DateTimeOffset.UtcNow;
        var fonte = new IPEndPoint(IPAddress.Loopback, 3030);
        var pacote = NetFlow5();
        for (int i = 0; i < 10001; ++i) receptor.Processar(pacote, fonte, agora);
        var resumo = Json(receptor.Resumo());
        Exigir(resumo.GetProperty("parcial").GetBoolean() && resumo.GetProperty("registros").GetInt32() == 10000);
        Exigir(Json(receptor.Serie.Consultar(60, agora)).GetProperty("bytes").GetInt64() == 10001 * 99);
    }

    private sealed class ArmazenamentoInstavel : IHistoricoDeFluxos
    {
        internal Action? DuranteGravacao { get; set; }
        internal MinutoDeFluxos? Salvo { get; private set; }

        public Task GravarAsync(Guid sessao, IReadOnlyList<MinutoDeFluxos> lote, CancellationToken ct)
        {
            if (DuranteGravacao is null) throw new IOException();
            DuranteGravacao();
            Salvo = lote.Single();
            return Task.CompletedTask;
        }
        public Task<IReadOnlyList<MinutoDeFluxos>> LerAsync(DateTimeOffset desde, Guid excetoSessao, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MinutoDeFluxos>>([]);
        public Task ExpurgarAsync(DateTimeOffset corte, CancellationToken ct) => Task.CompletedTask;
    }

    public static async Task RecuperarAsync()
    {
        var repo = new ArmazenamentoInstavel();
        var serie = new SerieDeFluxos(repo);
        var t = DateTimeOffset.UtcNow;
        void Registrar() => serie.Registrar([new("IPFIX", "127.0.0.1", "::1", "::2", 1, 2, 17, 1500, 1, null, t)], t);
        JsonElement Estado() => Json(serie.Consultar(60, t)).GetProperty("armazenamento");
        Registrar();
        await serie.SincronizarAsync(t, default);
        Exigir(Estado().GetProperty("falhaGravacao").GetBoolean() && Estado().GetProperty("pendentes").GetInt32() == 1);
        repo.DuranteGravacao = Registrar;
        await serie.SincronizarAsync(t, default);
        Exigir(repo.Salvo?.Registros == 1 && Estado().GetProperty("pendentes").GetInt32() == 1);
        repo.DuranteGravacao = () => { };
        await serie.SincronizarAsync(t, default);
        Exigir(repo.Salvo is { Registros: 2, Udp: 3000 } && Estado().GetProperty("pendentes").GetInt32() == 0
            && !Estado().GetProperty("falhaGravacao").GetBoolean());
    }

    public static async Task ArquivoAsync()
    {
        var pasta = Directory.CreateTempSubdirectory("ngs-fluxos-");
        try
        {
            var repo = new ArquivoDeFluxos(pasta.FullName);
            var t = new DateTimeOffset(2026, 1, 1, 2, 30, 40, TimeSpan.FromHours(-3));
            var serie = new SerieDeFluxos(repo);
            Fluxo fluxo = new("sFlow v5", "127.0.0.1", "2001:db8::1", "2001:db8::2", 1, 2, 17, 100, 1, 400, t);
            serie.Registrar([fluxo], t.AddMinutes(-1439));
            serie.Registrar([fluxo], t.AddMinutes(-60));
            serie.Registrar([fluxo], t);
            await serie.SincronizarAsync(t, default);
            serie.Registrar([fluxo with { Formato = "IPFIX", Amostragem = null, Protocolo = 6, Bytes = 40 }], t);
            await serie.SincronizarAsync(t, default);
            Exigir(pasta.GetFiles().Length == 3 && pasta.GetFiles().All(f => !File.ReadAllText(f.FullName).Contains("db8")));
            var nova = new SerieDeFluxos(repo);
            nova.Registrar([fluxo], t);
            await nova.SincronizarAsync(t, default);
            var janela = Json(nova.Consultar(60, t));
            Exigir(janela.GetProperty("inicio").GetDateTimeOffset().Offset == TimeSpan.Zero
                && janela.GetProperty("comDados").GetInt32() == 1 && janela.GetProperty("bytes").GetInt32() == 240
                && janela.GetProperty("amostrados").GetInt32() == 2 && janela.GetProperty("ipv6").GetInt32() == 240);
            Exigir(Json(nova.Consultar(360, t)).GetProperty("comDados").GetInt32() == 2);
            Exigir(Json(nova.Consultar(1440, t)).GetProperty("comDados").GetInt32() == 3);
            var outro = Path.Combine(pasta.FullName, "inventario.json");
            await File.WriteAllTextAsync(outro, "[]");
            await nova.SincronizarAsync(t.AddDays(1), default);
            Exigir(File.Exists(outro) && pasta.GetFiles().Length == 1 && Json(nova.Consultar(1440, t.AddDays(1))).GetProperty("comDados").GetInt32() == 0);
        }
        finally { pasta.Delete(true); }
    }
}
