using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;


namespace Netgatewaysaver.Services;

public static class ArmazenamentoDoInventario
{
    private static readonly string Directory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Netgatewaysaver");

    private static readonly string FilePath = Path.Combine(Directory, "inventory.json");

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, MaxDepth = 16 };
    private static readonly JsonSerializerOptions Estritas = new(Options)
    {
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };
    private static readonly object Gate = new();
    private const int MaximumInventoryBytes = 5 * 1024 * 1024;
    private const int MaximumDevices = 2000;

    private sealed class Stored
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public string Address { get; set; } = "";
        public string Type { get; set; } = "";
        public string Vendor { get; set; } = "";
        public string Location { get; set; } = "";
        public string SerialNumber { get; set; } = "";
        public bool SnmpEnabled { get; set; }
        public int SnmpPort { get; set; } = 161;
        public int SnmpVersion { get; set; } = 1;
        public int PollSeconds { get; set; } = 30;
        public string? CommunityProtected { get; set; }
        public string SnmpV3UserName { get; set; } = "";
        public string? SnmpV3AuthenticationProtected { get; set; }
        public string? SnmpV3PrivacyProtected { get; set; }
    }

    public static List<DispositivoInventariado> Carregar(out string? warning)
    {
        warning = null;
        var devices = new List<DispositivoInventariado>();
        if (!File.Exists(FilePath)) return devices;

        try
        {
            var info = new FileInfo(FilePath);
            if (info.Length > MaximumInventoryBytes)
            {
                warning = $"O inventário excede o limite de {MaximumInventoryBytes / 1024 / 1024} MB e não foi carregado.";
                return devices;
            }

            return Ler(File.ReadAllText(FilePath), false, out warning);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            warning = $"Não foi possível ler o inventário: {ex.Message}";
        }

        return devices;
    }

    public static void Salvar(IEnumerable<DispositivoInventariado> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        lock (Gate)
        {
            var json = SerializarProtegido(devices);
            System.IO.Directory.CreateDirectory(Directory);
            string temp = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, json, new UTF8Encoding(false));
                File.Move(temp, FilePath, overwrite: true);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }
    }

    public static string CaminhoLocal => FilePath;

    public static List<DispositivoInventariado> LerProtegido(string json)
    {
        var equipamentos = Ler(json, true, out var aviso);
        if (aviso is not null || equipamentos.Select(d => d.Id).Distinct().Count() != equipamentos.Count)
            throw new InvalidDataException("Confira os identificadores, parâmetros SNMP e o cofre do usuário original.");
        return equipamentos;
    }

    private static List<DispositivoInventariado> Ler(string json, bool estrito, out string? warning)
    {
        warning = null;
        var devices = new List<DispositivoInventariado>();
        var stored = JsonSerializer.Deserialize<List<Stored>>(json, estrito ? Estritas : Options) ?? throw new InvalidDataException("Inventário vazio ou inválido.");
        if (stored.Count > MaximumDevices)
        {
            warning = $"O inventário contém mais de {MaximumDevices} registros. Os registros excedentes foram ignorados.";
            stored = stored.Take(MaximumDevices).ToList();
        }

        int unreadable = 0;
        int invalid = 0;

        foreach (var s in stored)
        {
            if (s is null || estrito && s.Id == Guid.Empty || string.IsNullOrWhiteSpace(s.Name) || string.IsNullOrWhiteSpace(s.Address)
                || s.Type is null || s.Vendor is null || s.Location is null || s.SerialNumber is null
                || s.Name.Length > 120 || s.Address.Length > 255 || s.Type.Length > 80
                || s.Vendor.Length > 120 || s.Location.Length > 200 || s.SerialNumber.Length > 120
                || s.SnmpPort is < 1 or > 65535 || s.SnmpVersion is not (0 or 1 or 3)
                || s.PollSeconds is < 10 or > 3600)
            {
                invalid++;
                continue;
            }
            string community = "";
            if (!string.IsNullOrEmpty(s.CommunityProtected))
            {
                try
                {
                    var plain = ProtecaoSegredosAplicacao.Provedor.Desproteger(
                        Convert.FromBase64String(s.CommunityProtected));
                    try { community = Encoding.UTF8.GetString(plain); }
                    finally { CryptographicOperations.ZeroMemory(plain); }
                }
                catch (Exception ex) when (ex is CryptographicException or FormatException)
                {
                    unreadable++;
                }
            }

            string authPassword = Unprotect(s.SnmpV3AuthenticationProtected, ref unreadable);
            string privacyPassword = Unprotect(s.SnmpV3PrivacyProtected, ref unreadable);
            if (s.SnmpEnabled && s.SnmpVersion == 3 && (string.IsNullOrWhiteSpace(s.SnmpV3UserName)
                || Encoding.UTF8.GetByteCount(authPassword) < 8 || Encoding.UTF8.GetByteCount(privacyPassword) < 8))
            {
                invalid++;
                continue;
            }

            if (estrito && s.SnmpEnabled && (s.SnmpVersion != 3 && (string.IsNullOrEmpty(community) || Encoding.UTF8.GetByteCount(community) > 255) ||
                s.SnmpVersion == 3 && (s.SnmpV3UserName is not { Length: <= 32 } || authPassword == privacyPassword)))
                throw new InvalidDataException("Revise as credenciais SNMP do inventário original.");

            devices.Add(new DispositivoInventariado
            {
                Id = s.Id == Guid.Empty ? Guid.NewGuid() : s.Id,
                Name = s.Name,
                Address = s.Address,
                Type = s.Type,
                Vendor = s.Vendor,
                Location = s.Location,
                SerialNumber = s.SerialNumber,
                SnmpEnabled = s.SnmpEnabled,
                SnmpPort = s.SnmpPort,
                SnmpVersion = s.SnmpVersion,
                PollSeconds = s.PollSeconds,
                Community = community,
                SnmpV3UserName = s.SnmpV3UserName ?? "",
                SnmpV3AuthenticationPassword = authPassword,
                SnmpV3PrivacyPassword = privacyPassword
            });
        }

        if (unreadable > 0)
            warning = $"{unreadable} comunidade(s) SNMP não puderam ser lidas (o arquivo veio de outro usuário ou máquina). Edite os equipamentos e informe-as de novo.";
        if (invalid > 0)
            warning = $"{warning} {invalid} registro(s) inválido(s) foram ignorados.".Trim();

        return devices;
    }

    public static string SerializarProtegido(IEnumerable<DispositivoInventariado> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var source = devices.Take(MaximumDevices + 1).ToList();
        if (source.Count > MaximumDevices)
            throw new InvalidOperationException($"O inventário aceita no máximo {MaximumDevices} equipamentos.");

        if (source.Select(d => d.Id).Distinct().Count() != source.Count)
            throw new InvalidDataException("O inventário contém identificadores repetidos.");

        foreach (var device in source)
        {
            if (device.Id == Guid.Empty || string.IsNullOrWhiteSpace(device.Name) || device.Name.Length > 120
                || string.IsNullOrWhiteSpace(device.Address) || device.Address.Length > 255
                || device.Type is null || device.Type.Length > 80
                || device.Vendor is null || device.Vendor.Length > 120
                || device.Location is null || device.Location.Length > 200
                || device.SerialNumber is null || device.SerialNumber.Length > 120
                || device.Community is null || Encoding.UTF8.GetByteCount(device.Community) > 255
                || device.SnmpPort is < 1 or > 65535 || device.SnmpVersion is not (0 or 1 or 3)
                || device.PollSeconds is < 10 or > 3600
                || (device.SnmpEnabled && device.SnmpVersion == 3 && (string.IsNullOrWhiteSpace(device.SnmpV3UserName)
                    || device.SnmpV3UserName.Length > 32
                    || Encoding.UTF8.GetByteCount(device.SnmpV3AuthenticationPassword) < 8
                    || Encoding.UTF8.GetByteCount(device.SnmpV3PrivacyPassword) < 8
                    || device.SnmpV3AuthenticationPassword == device.SnmpV3PrivacyPassword)))
                throw new InvalidOperationException("O inventário contém dados inválidos. Revise nome, endereço e parâmetros SNMP.");
        }

        var stored = source.Select(d => new Stored
        {
            Id = d.Id,
            Name = d.Name,
            Address = d.Address,
            Type = d.Type,
            Vendor = d.Vendor,
            Location = d.Location,
            SerialNumber = d.SerialNumber,
            SnmpEnabled = d.SnmpEnabled,
            SnmpPort = d.SnmpPort,
            SnmpVersion = d.SnmpVersion,
            PollSeconds = d.PollSeconds,
            CommunityProtected = d.Community.Length == 0
                ? null
                : Protect(d.Community),
            SnmpV3UserName = d.SnmpV3UserName,
            SnmpV3AuthenticationProtected = string.IsNullOrEmpty(d.SnmpV3AuthenticationPassword)
                ? null : Protect(d.SnmpV3AuthenticationPassword),
            SnmpV3PrivacyProtected = string.IsNullOrEmpty(d.SnmpV3PrivacyPassword)
                ? null : Protect(d.SnmpV3PrivacyPassword)
        }).ToList();


        string json = JsonSerializer.Serialize(stored, Options);
        if (Encoding.UTF8.GetByteCount(json) > MaximumInventoryBytes)
            throw new InvalidDataException("O inventário protegido excede 5 MB.");
        return json;
    }

    private static string Protect(string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        try { return Convert.ToBase64String(ProtecaoSegredosAplicacao.Provedor.Proteger(bytes)); }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }

    private static string Unprotect(string? protectedValue, ref int unreadable)
    {
        if (string.IsNullOrEmpty(protectedValue)) return "";
        try
        {
            byte[] plain = ProtecaoSegredosAplicacao.Provedor.Desproteger(Convert.FromBase64String(protectedValue));
            try { return Encoding.UTF8.GetString(plain); }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException)
        {
            unreadable++;
            return "";
        }
    }

}
