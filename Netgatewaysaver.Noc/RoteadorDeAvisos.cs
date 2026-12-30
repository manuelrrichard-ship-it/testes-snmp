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
        public string? FusoHorario { get; init; }
        public DateOnly[] DatasIncluidas { get; init; } = [];
        public DateOnly[] DatasExcluidas { get; init; } = [];
        public DateOnly? InicioRodizio { get; init; }
        public int RodizioDias { get; init; } = 7;
        public string[][] RodizioCanais { get; init; } = [];
        public bool Silenciar { get; init; }


        internal bool Corresponde(NotificacaoOperacional aviso, bool escala)
        {
            if (Tipo!="qualquer" && Tipo!=(escala?"escala":"alerta") ||
                Origem!=null && !string.Equals(Origem,aviso.Origem,StringComparison.OrdinalIgnoreCase) ||
                Equipe!=null && !string.Equals(Equipe,aviso.EquipeDestino??aviso.Atributos.GetValueOrDefault("equipe"),StringComparison.OrdinalIgnoreCase) ||
                Severidades.Length>0 && !Severidades.Contains(aviso.Severidade.ToString(),StringComparer.OrdinalIgnoreCase))
                return false;
            return DataDoTurno(aviso.CriadaEmUtc)!=null;
        }

        private DateOnly? DataDoTurno(DateTimeOffset instante)
        {
            var local=FusoHorario==null?instante.ToOffset(TimeSpan.FromMinutes(FusoMinutos)):
                TimeZoneInfo.ConvertTime(instante,Zona(FusoHorario));
            var hora=TimeOnly.FromDateTime(local.DateTime);
            var inicio=Hora(Inicio);
            var fim=Hora(Fim);
            var data=DateOnly.FromDateTime(local.DateTime);
            if(inicio!=fim)
            {
                if(inicio<fim)
                {
                    if(hora<inicio||hora>=fim)return null;
                }
                else if(hora<fim)data=data.AddDays(-1);
                else if(hora<inicio)return null;
            }
            if(DatasExcluidas.Contains(data))return null;
            int dia=((int)data.DayOfWeek+6)%7+1;
            if(!DatasIncluidas.Contains(data)&&!Dias.Contains(dia))return null;
            if(InicioRodizio is {} marco && RodizioCanais.Length>0 && data<marco)return null;
            return data;
        }

        internal IReadOnlyCollection<string> Destinos(NotificacaoOperacional aviso)
        {
            if(Silenciar)return Array.Empty<string>();
            if(RodizioCanais.Length==0)return Canais.Distinct(StringComparer.Ordinal).ToArray();
            var data=DataDoTurno(aviso.CriadaEmUtc)??throw new InvalidDataException("Aviso fora do calendário.");
            var inicio=InicioRodizio??throw new InvalidDataException("Rodízio sem data inicial.");
            int indice=((data.DayNumber-inicio.DayNumber)/RodizioDias)%RodizioCanais.Length;
            return Canais.Concat(RodizioCanais[indice]).Distinct(StringComparer.Ordinal).ToArray();
        }

        private static TimeZoneInfo Zona(string id)
        {
            if(id.Length is <1 or >128 || id.Any(char.IsControl))throw new InvalidDataException("Fuso horário inválido.");
            try{return TimeZoneInfo.FindSystemTimeZoneById(id);}
            catch(Exception e) when(e is TimeZoneNotFoundException or InvalidTimeZoneException)
            {throw new InvalidDataException("Fuso horário não disponível neste sistema.",e);}
        }
        private static TimeOnly Hora(string valor)=>TimeOnly.ParseExact(valor,"HH:mm",CultureInfo.InvariantCulture);
        internal void Validar(IReadOnlySet<string> canais)
        {
            if(Tipo is not ("alerta" or "escala" or "qualquer") ||
                Origem is {Length:>256 or 0} || Equipe is {Length:>100 or 0} ||
                Severidades is null || Severidades.Length>3 ||
                Severidades.Any(x=>!Enum.GetNames<SeveridadeDeNotificacao>().Contains(x,StringComparer.OrdinalIgnoreCase)) ||
                Dias is not {Length:<=7} || Dias.Length==0 && DatasIncluidas is not {Length:>0} || Dias.Any(x=>x<1 || x>7) ||
                FusoMinutos is <-840 or >840 || !TimeOnly.TryParseExact(Inicio,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ||
                !TimeOnly.TryParseExact(Fim,"HH:mm",CultureInfo.InvariantCulture,DateTimeStyles.None,out _) ||
                DatasIncluidas is not {Length:<=366} || DatasExcluidas is not {Length:<=366} ||
                DatasIncluidas.Distinct().Count()!=DatasIncluidas.Length || DatasExcluidas.Distinct().Count()!=DatasExcluidas.Length ||
                Canais is not {Length:<=64} || Canais.Any(x=>x==null || !canais.Contains(x)) ||
                RodizioCanais is not {Length:<=52} || RodizioDias is <1 or >31 ||
                RodizioCanais.Any(g=>g is not {Length:>=1 and <=64} || g.Any(x=>x==null || !canais.Contains(x))) ||
                RodizioCanais.Length>0 && InicioRodizio==null || RodizioCanais.Length==0 && (!Silenciar && Canais.Length==0 || InicioRodizio!=null) ||
                Silenciar && (Canais.Length!=0 || RodizioCanais.Length!=0))
                throw new InvalidDataException("Regra de alerta inválida ou canal não configurado.");
            if(FusoHorario!=null)_=Zona(FusoHorario);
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
            AllowDuplicateProperties=false,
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
        return regra==null ? padrao : regra.Destinos(aviso);
    }
}
