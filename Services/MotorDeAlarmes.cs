using Netgatewaysaver.Models;

namespace Netgatewaysaver.Services;

public sealed class MotorDeAlarmes
{
    private sealed class EstadoInterno
    {
        public Guid DeviceId;
        public string Device = "";
        public Severidade Severidade;
        public string Title = "";
        public string Detail = "";
        public DateTime First;
        public DateTime Last;
        public DateTime? Cleared;
        public int Count;
        public TimeSpan? AutoClear;
    }

    private const int HistoryLimit = 300;

    private readonly object _gate = new();
    private readonly Dictionary<string, EstadoInterno> _active = new();
    private readonly List<EstadoInterno> _history = [];
    private long _version;

    public event Action<LinhaDeAlarme>? Raised;

    public long Version => Interlocked.Read(ref _version);

    public void Disparar(Guid deviceId, string device, string key, Severidade severity, string title, string detail, TimeSpan? autoClear = null)
    {
        LinhaDeAlarme? created = null;
        lock (_gate)
        {
            string id = $"{deviceId}|{key}";
            if (_active.TryGetValue(id, out var existing))
            {
                existing.Last = DateTime.Now;
                existing.Count++;
                existing.Detail = detail;
                existing.Severidade = severity;
                existing.Device = device;
            }
            else
            {
                var state = new EstadoInterno
                {
                    DeviceId = deviceId, Device = device, Severidade = severity, Title = title, Detail = detail,
                    First = DateTime.Now, Last = DateTime.Now, Count = 1, AutoClear = autoClear
                };
                _active[id] = state;
                created = CriarLinha(state);
            }
            Interlocked.Increment(ref _version);
        }

        if (created is not null) Raised?.Invoke(created);
    }

    public bool EstaAtivo(Guid deviceId, string key)
    {
        lock (_gate) return _active.ContainsKey($"{deviceId}|{key}");
    }

    public void Limpar(Guid deviceId, string key)
    {
        lock (_gate)
        {
            if (!_active.Remove($"{deviceId}|{key}", out var state)) return;
            Archive(state);
        }
    }

    public void LimparDispositivo(Guid deviceId)
    {
        lock (_gate)
        {
            foreach (var kv in _active.Where(kv => kv.Value.DeviceId == deviceId).ToList())
            {
                _active.Remove(kv.Key);
                Archive(kv.Value);
            }
        }
    }

    public void VerificarExpiracoes()
    {
        lock (_gate)
        {
            var now = DateTime.Now;
            foreach (var kv in _active.Where(kv => kv.Value.AutoClear is { } a && now - kv.Value.Last > a).ToList())
            {
                _active.Remove(kv.Key);
                Archive(kv.Value);
            }
        }
    }

    public int ContarAtivos(Guid deviceId)
    {
        lock (_gate) return _active.Values.Count(s => s.DeviceId == deviceId && s.Severidade >= Severidade.Warning);
    }

    public (int Critical, int Warning) ObterTotais()
    {
        lock (_gate)
            return (_active.Values.Count(s => s.Severidade == Severidade.Critical),
                    _active.Values.Count(s => s.Severidade == Severidade.Warning));
    }

    public IReadOnlyList<LinhaDeAlarme> ObterInstantaneo(int historyCount = 60)
    {
        lock (_gate)
        {
            var rows = _active.Values
                .OrderByDescending(s => s.Severidade).ThenByDescending(s => s.Last)
                .Select(CriarLinha)
                .ToList();
            rows.AddRange(_history.Take(historyCount).Select(CriarLinha));
            return rows;
        }
    }

    private void Archive(EstadoInterno state)
    {
        state.Cleared = DateTime.Now;
        _history.Insert(0, state);
        if (_history.Count > HistoryLimit) _history.RemoveRange(HistoryLimit, _history.Count - HistoryLimit);
        Interlocked.Increment(ref _version);
    }

    private static LinhaDeAlarme CriarLinha(EstadoInterno s) => new(
        s.Severidade,
        s.Device,
        s.Title,
        s.Detail,
        s.First.ToString("dd/MM HH:mm:ss"),
        s.Last.ToString("HH:mm:ss"),
        s.Count,
        s.Cleared is { } c ? $"Resolvido às {c:HH:mm:ss}" : "Ativo");
}
