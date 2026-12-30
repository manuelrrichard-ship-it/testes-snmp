using System.Text.Json;
using System.Text.RegularExpressions;
using Netgatewaysaver.Models;
using Netgatewaysaver.Services.Sensores;

namespace Netgatewaysaver.Noc;

public sealed record Ponto(Guid Id, string Nome, string Tipo, string Pop, double? Latitude, double? Longitude,
    int? Capacidade, int? Ocupadas, bool Passivo = false);
public sealed record Enlace(Guid Id, Guid A, string PortaA, Guid B, string PortaB, string Camada, string Circuito, EngenhariaDeEnlace? Engenharia = null);
public sealed record Sonda(Guid Id, Guid Alvo, string Tipo, string Rotulo, int Intervalo, int? Porta,
    string Oid, double Fator, double? Ignorar, double? Minimo, double? Maximo, double? CriticoMin, double? CriticoMax, Guid? PontoMedido = null,string GrupoCanal="",string UnidadeCanal="")
{
    public ConfiguracaoDeSensor Configurar()
    {
        var limites = new List<LimiteDeSensor>();
        void Incluir(double? valor, bool inferior, EstadoDeSensor estado)
        {
            if (valor.HasValue) limites.Add(new(inferior ? "mínimo" : "máximo",
                inferior ? TipoDeLimiteDeSensor.MenorQue : TipoDeLimiteDeSensor.MaiorQue, valor.Value, null, estado));
        }
        Incluir(CriticoMin, true, EstadoDeSensor.Critico);
        Incluir(CriticoMax, false, EstadoDeSensor.Critico);
        Incluir(Minimo, true, EstadoDeSensor.Aviso);
        Incluir(Maximo, false, EstadoDeSensor.Aviso);
        return new(Id, Alvo.ToString(), Tipo, true, TimeSpan.FromSeconds(Intervalo), limites, Rotulo);
    }
}
public sealed record Cadastro(Ponto[] Pontos, Enlace[] Enlaces, Sonda[] Sondas,GrupoDeMonitoramento[]? Grupos=null,ContratoDeCliente[]? Contratos=null,RegraDeDescoberta[]? Descobertas=null,PainelDeSensores[]? Paineis=null,ModeloSnmp[]? ModelosSnmp=null,CanalOpticoNoc[]? CanaisOpticos=null,RedeIpam[]? RedesIpam=null,RackNoc[]? Racks=null);
public sealed partial class CadastroNoc
{
    public static readonly string[] Tipos = ["OLT", "CTO", "ONU", "ONT", "Splitter", "DWDM", "Firewall", "Router", "Switch", "Servidor", "POP", "Cliente", "Outro", "Câmera", "NVR", "CLP", "Retificadora", "UPS", "PDU", "Sensor ambiental", "NMS"];
    public static readonly string[] Camadas = ["L1", "GPON", "DWDM", "L2", "VLAN", "L3", "MPLS", "BGP", "OSPF", "Gerência"];
    public static readonly string[] Sensores = ["icmp.ping","tcp.port","dns.query","http.response","https.response",
        "optical.rx","optical.tx","optical.osnr","optical.ber","gpon.onu.rx","gpon.olt.pon","snmp.cpu","snmp.memory",
        "snmp.temperature","snmp.disk","snmp.interface.status","snmp.interface.rx","snmp.interface.tx","bgp.peer","ospf.neighbor","power.supply","fan.status",
        "snmp.uptime","optical.q","optical.fec","optical.postber","optical.bias","optical.temperature","optical.voltage","gpon.olt.rx","gpon.onu.tx","gpon.pon.online","gpon.pon.offline","power.battery","power.runtime","power.voltage","power.current","ambient.humidity","ambient.door","snmp.numeric"];
    private readonly SemaphoreSlim trava = new(1, 1);
    private readonly Func<string, CancellationToken, Task>? salvarNoBanco;
    private readonly string caminho;
    private readonly Func<IReadOnlyList<DispositivoInventariado>> inventario;
    private volatile Cadastro atual;
    public Cadastro Atual => atual;
    public CadastroNoc(string pasta, Func<IReadOnlyList<DispositivoInventariado>> inventario)
        : this(pasta, inventario, LerLocal(pasta), null) { }

    internal CadastroNoc(string pasta, Func<IReadOnlyList<DispositivoInventariado>> inventario, Cadastro cadastro,
        Func<string, CancellationToken, Task>? salvarNoBanco)
    {
        this.inventario = inventario;
        this.salvarNoBanco = salvarNoBanco;
        Directory.CreateDirectory(pasta);
        caminho = Path.Combine(pasta, "noc.json");
        atual = cadastro;
        ValidarEstrutura(atual);
    }

    private static readonly JsonSerializerOptions OpcoesEstritas = new()
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };

    internal static Cadastro LerLocal(string pasta, bool estrito = false)
    {
        string arquivo = Path.Combine(pasta, "noc.json");
        if (!File.Exists(arquivo)) return new([], [], []);
        if (new FileInfo(arquivo).Length > 8_388_608) throw new InvalidDataException("Cadastro grande demais.");
        return JsonSerializer.Deserialize<Cadastro>(File.ReadAllBytes(arquivo), estrito ? OpcoesEstritas : JsonSerializerOptions.Default)
            ?? throw new InvalidDataException("Cadastro inválido.");
    }

    private static void ValidarEstrutura(Cadastro c)
    {
        if (c.Pontos is null || c.Enlaces is null || c.Sondas is null ||
            c.Sondas.Length > 2048 || c.Enlaces.Length > 8192 || c.Pontos.Length > 4096 ||
            c.Pontos.Any(p => p is null) || c.Enlaces.Any(e => e is null) || c.Sondas.Any(s => s is null))
            throw new InvalidDataException("Cadastro inválido ou acima do limite.");
        var ids = new HashSet<Guid>();
        foreach (var id in c.Pontos.Select(p => p.Id).Concat(c.Enlaces.Select(e => e.Id)).Concat(c.Sondas.Select(s => s.Id)))
            if (id == Guid.Empty || !ids.Add(id)) throw new InvalidDataException("ID do cadastro vazio ou repetido.");
        if (c.Descobertas is {} regras && (regras.Length>2000 || regras.Count(x=>x?.Perfil==true)>4 || regras.Any(x=>x==null || x.Alvo==Guid.Empty || x.Intervalo is <15 or >3600)
            || regras.DistinctBy(x=>x.Alvo).Count()!=regras.Length)) throw new InvalidDataException("Confira os modelos de descoberta.");
        ModelosSnmp.Validar(c.ModelosSnmp);
        ValidarCanaisOpticos(c);
        ValidarIpam(c);
        ValidarRacks(c);
        ValidarGestao(c);
        foreach (var s in c.Sondas) Validar(s);
        foreach (var p in c.Pontos) Validar(p);
        foreach (var e in c.Enlaces)
        {
            Validar(e);
            ValidarVinculo(e,c);
        }
    }

    internal static void ValidarReferencias(Cadastro c, IReadOnlyList<DispositivoInventariado> dispositivos)
    {
        ValidarEstrutura(c);
        ValidarCanaisOpticos(c,dispositivos);
        ValidarIpam(c,dispositivos);
        ValidarRacks(c,dispositivos);
        var ativos = new Dictionary<Guid, bool>();
        foreach (var d in dispositivos)
            if (d.Id == Guid.Empty || !ativos.TryAdd(d.Id, d.SnmpEnabled)) throw new InvalidDataException("ID de equipamento inválido.");
        var nos = ativos.Keys.ToHashSet();
        foreach (var p in c.Pontos)
            if (p.Passivo ? !nos.Add(p.Id) : !ativos.ContainsKey(p.Id))
                throw new InvalidDataException("Ponto do mapa sem equipamento correspondente ou em conflito.");
        var enlaces = new HashSet<(Guid, string, Guid, string, string, string)>();
        foreach (var e in c.Enlaces)
        {
            if (!nos.Contains(e.A) || !nos.Contains(e.B) || nos.Contains(e.Id))
                throw new InvalidDataException("Confira os equipamentos e pontos dos enlaces.");
            var chave = e.A.CompareTo(e.B) < 0
                ? (e.A, e.PortaA, e.B, e.PortaB, e.Camada, e.Circuito)
                : (e.B, e.PortaB, e.A, e.PortaA, e.Camada, e.Circuito);
            if (!enlaces.Add(chave)) throw new InvalidDataException("Enlace repetido.");
        }
        var sondas = new HashSet<(Guid, string, string)>();
        foreach (var s in c.Sondas)
        {
            if (nos.Contains(s.Id) || !ativos.TryGetValue(s.Alvo, out bool snmp) || EhSnmp(s.Tipo) && !snmp ||
                s.PontoMedido is { } id && (!nos.Contains(id) || !EhSnmp(s.Tipo)) ||
                !sondas.Add((s.Alvo, s.Tipo, s.Rotulo)))
                throw new InvalidDataException("Confira o alvo, o ponto de medição e o rótulo de cada sensor.");
        }
    }

    private static void Texto(string texto, bool vazio = false)
    {
        if (texto == null || !vazio && string.IsNullOrWhiteSpace(texto) || texto.Length > 96 || texto.Any(char.IsControl))
            throw new InvalidDataException("Confira os nomes, portas e rótulos.");
    }
    private static void Validar(Ponto p)
    {
        Texto(p.Nome); Texto(p.Pop, true);
        if (!Tipos.Contains(p.Tipo) || p.Latitude.HasValue != p.Longitude.HasValue ||
            p.Latitude is < -85.05112878 or > 85.05112878 || p.Longitude is < -180 or > 180 ||
            p.Capacidade is < 1 or > 1000000 || p.Ocupadas is < 0 ||
            p.Ocupadas.HasValue && (p.Capacidade == null || p.Ocupadas > p.Capacidade))
            throw new InvalidDataException("Confira tipo, par de coordenadas, capacidade e ocupação.");
    }
    private static void Validar(Enlace e)
    {
        Texto(e.PortaA); Texto(e.PortaB); Texto(e.Circuito, true);
        if (e.A == e.B || !Camadas.Contains(e.Camada)) throw new InvalidDataException("Enlace inválido.");
    }
    private static void ValidarVinculo(Enlace e, Cadastro c)
    {
        if (e.Engenharia is not { } p) return;
        Texto(p.Rede); Texto(p.Grupo,true);
        if(p.GruposDeRisco is { } grupos)
        {
            if(grupos.Length>16)throw new InvalidDataException("Limite de 16 grupos adicionais por recurso.");
            foreach(string grupo in grupos)Texto(grupo);
            if(grupos.Select(x=>x.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=grupos.Length)
                throw new InvalidDataException("Grupos de risco repetidos.");
        }
        if (p.Custo is < 1 or > 10000000 || !double.IsFinite(p.CapacidadeMbps) || p.CapacidadeMbps is <= 0 or > 100000000
            || !double.IsFinite(p.ReservaMbps) || p.ReservaMbps < 0 || p.ReservaMbps >= p.CapacidadeMbps || p.InterfaceA <= 0 ||
            p.Sensor != null && !c.Sondas.Any(s => s.Id == p.Sensor && (s.Alvo == e.A || s.Alvo == e.B || s.PontoMedido == e.A || s.PontoMedido == e.B)) ||
            (p.Pop == null) != (p.Medicao == null) || p.Pop != null && (p.InterfaceA != null ||
            !PostgreSql.RepositorioDeSondas.Valido(p.Pop) || string.IsNullOrWhiteSpace(p.Medicao) || p.Medicao.Length > 96))
            throw new InvalidDataException("Confira o custo, a capacidade, o sensor e a fonte de uso do enlace.");
    }
    internal Task EngenhariaAsync(Guid id, EngenhariaDeEnlace? engenharia, CancellationToken ct) => AlterarAsync(ct, c =>
    {
        var e = c.Enlaces.FirstOrDefault(x => x.Id == id) ?? throw new InvalidDataException("Enlace ausente.");
        var novo = e with { Engenharia = engenharia };
        ValidarVinculo(novo,c);
        return c with { Enlaces = c.Enlaces.Select(x => x.Id == id ? novo : x).ToArray() };
    });

    internal static void Validar(Sonda s)
    {
        Texto(s.Rotulo);
        Texto(s.GrupoCanal,true);
        Texto(s.UnidadeCanal,true);
        if (s.UnidadeCanal.Length>24 || !double.IsFinite(s.Fator)) throw new InvalidDataException("Unidade ou fator inválido.");
        var limites = new[] { s.CriticoMin, s.Minimo, s.Maximo, s.CriticoMax }.OfType<double>().ToArray();
        if (!Sensores.Contains(s.Tipo) || s.Intervalo is < 5 or > 86400 || s.Fator == 0 || Math.Abs(s.Fator) > 1e9 ||
            !limites.SequenceEqual(limites.Order()) || s.Porta is < 1 or > 65535 ||
            s.Tipo == "tcp.port" && s.Porta == null)
            throw new InvalidDataException("Confira o sensor, limites em ordem crescente, intervalo, porta e fator.");
        if (EhSnmp(s.Tipo) && (s.Oid is not { Length: >= 5 and <= 256 } ||
            !Regex.IsMatch(s.Oid, @"\A1\.3(?:\.(?:0|[1-9][0-9]{0,9})){2,126}\z", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100))
            || s.Oid.Split('.').Any(v => !uint.TryParse(v, out _))))
            throw new InvalidDataException("Informe o OID numérico completo, incluindo o índice.");
    }
    public static bool EhSnmp(string tipo) => tipo is not ("tcp.port" or "icmp.ping" or "dns.query" or "http.response" or "https.response");
    internal void Incorporar(Cadastro cadastro)
    {
        ValidarReferencias(cadastro,inventario());
        atual=cadastro;
    }

    internal async Task ComTravaAsync(Func<Task> acao, CancellationToken ct)
    {
        await trava.WaitAsync(ct).ConfigureAwait(false);
        try { await acao().ConfigureAwait(false); }
        finally { trava.Release(); }
    }

    private Task AlterarAsync(CancellationToken ct, Func<Cadastro, Cadastro> editar) => ComTravaAsync(async () =>
    {
        var novo = editar(atual);
        ValidarGestao(novo);
        ValidarCanaisOpticos(novo,inventario());
        ValidarIpam(novo,inventario());
        ValidarRacks(novo,inventario());
        if (novo.Grupos?.Any(g=>g.Depende!=null)==true) Resolver(novo,new Dictionary<Guid,EstadoAtualDeSensor>());
        var dados = JsonSerializer.SerializeToUtf8Bytes(novo);
        if (dados.Length > 8_388_608 || novo.Sondas.Length > 2048 || novo.Enlaces.Length > 8192 || novo.Pontos.Length > 4096)
            throw new InvalidDataException("Limite do cadastro atingido.");
        if (salvarNoBanco is not null)
        {
            ValidarReferencias(novo, inventario());
            await salvarNoBanco(System.Text.Encoding.UTF8.GetString(dados), ct).ConfigureAwait(false);
        }
        else
        {
            string tmp = caminho + "." + Guid.NewGuid().ToString("N");
            try
            {
                await File.WriteAllBytesAsync(tmp, dados, ct).ConfigureAwait(false);
                File.Move(tmp, caminho, true);
            }
            finally { File.Delete(tmp); }
        }
        atual = novo;
    }, ct);

    private bool Existe(Guid id) => inventario().Any(d => d.Id == id) || atual.Pontos.Any(p => p.Passivo && p.Id == id);
    public void Salvar(Ponto p) => SalvarAsync(p).GetAwaiter().GetResult();
    public Task SalvarAsync(Ponto p, CancellationToken ct = default) => AlterarAsync(ct, c =>
    {
        Validar(p);
        if (p.Id != Guid.Empty && !Existe(p.Id)) throw new InvalidDataException("Ativo ausente.");
        var ponto = p with { Id = p.Id == Guid.Empty ? Guid.NewGuid() : p.Id, Passivo = !inventario().Any(d => d.Id == p.Id) };
        return c with { Pontos = [.. c.Pontos.Where(x => x.Id != ponto.Id), ponto] };
    });
    public void Salvar(Enlace e) => SalvarAsync(e).GetAwaiter().GetResult();
    public Task SalvarAsync(Enlace e, CancellationToken ct = default) => AlterarAsync(ct, c =>
    {
        Validar(e);
        ValidarVinculo(e,c);
        if (!Existe(e.A) || !Existe(e.B)) throw new InvalidDataException("Extremidade ausente.");
        if (c.Enlaces.Any(x => x.Camada == e.Camada && x.Circuito == e.Circuito &&
            (x.A == e.A && x.B == e.B && x.PortaA == e.PortaA && x.PortaB == e.PortaB ||
             x.A == e.B && x.B == e.A && x.PortaA == e.PortaB && x.PortaB == e.PortaA)))
            throw new InvalidDataException("Enlace já cadastrado.");
        return c with { Enlaces = [.. c.Enlaces, e with { Id = Guid.NewGuid() }] };
    });
    public void Salvar(Sonda s) => SalvarAsync(s).GetAwaiter().GetResult();
    public Task SalvarAsync(Sonda s, CancellationToken ct = default) => AlterarAsync(ct, c =>
    {
        Validar(s);
        var d = inventario().SingleOrDefault(x => x.Id == s.Alvo);
        if (d == null || EhSnmp(s.Tipo) && !d.SnmpEnabled) throw new InvalidDataException("Ativo ou SNMP indisponível.");
        if (s.PontoMedido is { } remoto && (!Existe(remoto) || !EhSnmp(s.Tipo)))
            throw new InvalidDataException("Ponto de medição inválido.");
        if (c.Sondas.Any(x => x.Alvo == s.Alvo && x.Tipo == s.Tipo && x.Rotulo == s.Rotulo))
            throw new InvalidDataException("Use um rótulo distinto por porta ou canal.");
        return c with { Sondas = [.. c.Sondas, s with { Id = Guid.NewGuid() }] };
    });
    public void Ajustar(Sonda revisao) => AjustarAsync(revisao).GetAwaiter().GetResult();
    public Task AjustarAsync(Sonda revisao, CancellationToken ct = default) => AlterarAsync(ct, c =>
    {
        var antes = c.Sondas.SingleOrDefault(x => x.Id == revisao.Id) ?? throw new InvalidDataException("Sensor removido.");
        var nova = antes with
        {
            Minimo = revisao.Minimo,
            Maximo = revisao.Maximo,
            CriticoMin = revisao.CriticoMin,
            CriticoMax = revisao.CriticoMax,
            Intervalo = revisao.Intervalo
        };
        Validar(nova);
        return c with { Sondas = c.Sondas.Select(s => s.Id == nova.Id ? nova : s).ToArray() };
    });
    public void Excluir(Guid id) => ExcluirAsync(id).GetAwaiter().GetResult();
    public Task ExcluirAsync(Guid id, CancellationToken ct = default) => AlterarAsync(ct, c =>
    {
        if (c.Enlaces.Any(e => e.A == id || e.B == id || e.Engenharia?.Sensor == id) || c.Sondas.Any(s => s.Alvo == id || s.PontoMedido == id))
            throw new InvalidDataException("Remova as dependências antes de excluir o ponto.");
        return c with { Pontos=c.Pontos.Where(x=>x.Id!=id).ToArray(), Enlaces=c.Enlaces.Where(x=>x.Id!=id).ToArray(),
            Sondas=c.Sondas.Where(x=>x.Id!=id).ToArray() };
    });
}
