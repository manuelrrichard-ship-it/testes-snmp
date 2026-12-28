using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Netgatewaysaver.Services.Notificacoes;

namespace Netgatewaysaver.Noc;

internal sealed class RoteadorDeAvisos
{
    public RoteadorDeAvisos() { }
    public sealed record Regra
    {
        public string Tipo { get; init; } = "alerta";
        public string? Origem { get; init; }
        public string? Equipe { get; init; }
        public string[] Severidades { get; init; } = [];
        public int[] Dias { get; init; } = [1,2,3,4,5,6,7];
        public string Inicio { get; init; } = "00:00";
        public string Fim { get; init; } = "00:00";
        public int FusoMinutos { get; init; } = -180;
        public string[] Canais { get; init; } = [];

        internal bool Corresponde(NotificacaoOperacional aviso, bool escala)
        {
            if (Tipo!="qualquer" && Tipo!=(escala?"escala":"alerta") ||
                Origem!=null && !string.Equals(Origem,aviso.Origem,StringComparison.OrdinalIgnoreCase) ||
                Equipe!=null && !string.Equals(Equipe,aviso.EquipeDestino??aviso.Atributos.GetValueOrDefault("equipe"),StringComparison.OrdinalIgnoreCase) ||
                Severidades.Length>0 && !Severidades.Contains(aviso.Severidade.ToString(),StringComparer.OrdinalIgnoreCase))
                return false;
            var local=aviso.CriadaEmUtc.ToOffset(TimeSpan.FromMinutes(FusoMinutos));
            var hora=TimeOnly.FromDateTime(local.DateTime);
            var inicio=Hora(Inicio);
            var fim=Hora(Fim);
            static int Dia(DateTimeOffset data)=>((int)data.DayOfWeek+6)%7+1;
            if(inicio==fim) return Dias.Contains(Dia(local));
            if(inicio<fim) return hora>=inicio && hora<fim && Dias.Contains(Dia(local));
            return (hora>=inicio && Dias.Contains(Dia(local))) ||
                (hora<fim && Dias.Contains(Dia(local.AddDays(-1))));
        }
        private static TimeOnly Hora(string valor)=>TimeOnly.ParseExact(valor,"HH:mm",CultureInfo.InvariantCulture);
        internal void Validar(IReadOnlySet<string> canais)
        {
            if(Tipo is not ("alerta" or "escala" or "qualquer") ||
                Origem is {Length:>256 or 0} || Equipe is {Length:>100 or 0} ||
                Severidades is null || Severidades.Length>3 ||
                Severidades.Any(x=>!Enum.GetNames<SeveridadeDeNotificacao>().Contains(x,StringComparer.OrdinalIgnoreCase)) ||
                Dias is not {Length:>=1 and <=7} || Dias.Any(x=>x<1 || x>7) ||
                FusoMinutos is <-840 or >840 || !TimeOnly.TryParseExact(Inicio,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ||
                !TimeOnly.TryParseExact(Fim,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ||
                Canais is not {Length:>=1 and <=64} || Canais.Any(x=>x==null || !canais.Contains(x)))
                throw new InvalidDataException("Regra de alerta inválida ou canal não configurado.");
        }
    }

    public sealed record DestinoSmtp
    {
        public string Nome { get; init; } = "";
        public string[] Destinatarios { get; init; } = [];
    }

    public DestinoSmtp[] DestinosSmtp { get; init; } = [];
    public Regra[] Regras { get; init; } = [];
    internal bool TemEscala=>Regras.Any(x=>x.Tipo is "escala" or "qualquer");

    internal static RoteadorDeAvisos Abrir()
    {
        var caminho=Environment.GetEnvironmentVariable("NGS_ROTAS_ALERTAS");
        if(string.IsNullOrEmpty(caminho)) return new();
        using var arquivo=File.OpenRead(caminho);
        if(arquivo.Length>131072) throw new InvalidDataException("Arquivo de rotas excede 128 KiB.");
        var config=JsonSerializer.Deserialize<RoteadorDeAvisos>(arquivo,new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive=true,
            UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,
            MaxDepth=12
        })??throw new InvalidDataException("Arquivo de rotas inválido.");
        if(config.DestinosSmtp is not {Length:<=32} || config.Regras is not {Length:<=256} ||
            config.DestinosSmtp.Any(x=>x is null || x.Nome is null ||
                !Regex.IsMatch(x.Nome,@"\Asmtp-[a-z0-9][a-z0-9-]{0,31}\z") ||
                x.Nome=="smtp-pop" || x.Destinatarios is not {Length:>=1 and <=32} ||
                x.Destinatarios.Any(d=>string.IsNullOrWhiteSpace(d) || d.Length>254)) ||
            config.DestinosSmtp.Select(x=>x.Nome).Distinct(StringComparer.Ordinal).Count()!=config.DestinosSmtp.Length ||
            config.Regras.Any(x=>x is null))
            throw new InvalidDataException("Confira as rotas e os destinatários.");
        return config;
    }

    internal void Validar(IReadOnlySet<string> canais)
    {
        foreach(var regra in Regras) regra.Validar(canais);
    }

    internal IReadOnlyCollection<string> Selecionar(NotificacaoOperacional aviso,bool escala,IReadOnlyCollection<string> padrao)
    {
        var regra=Regras.FirstOrDefault(r=>r.Corresponde(aviso,escala));
        return regra==null ? padrao : regra.Canais.Distinct(StringComparer.Ordinal).ToArray();
    }
}
