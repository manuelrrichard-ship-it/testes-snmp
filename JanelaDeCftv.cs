using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Xml;
using System.Xml.Linq;
using Netgatewaysaver.Models;
using Netgatewaysaver.Security;

namespace Netgatewaysaver;

internal sealed class JanelaDeCftv : Window
{
    private readonly DispositivoInventariado dispositivo;
    private readonly CancellationTokenSource fim = new();
    private readonly TextBox porta = new() { Text = "443" }, rtsp = new() { Text = "554" }, usuario = new();
    private readonly PasswordBox senha = new();
    private readonly CheckBox ws = new() { Content = "Usar UsernameToken WS-Security (ONVIF)", IsChecked = true };
    private readonly TextBlock estado = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button consultar = new() { Content = "Consultar ONVIF e testar porta RTSP" };

    internal JanelaDeCftv(DispositivoInventariado equipamento)
    {
        dispositivo = equipamento;
        Title = "CFTV · " + equipamento.Name;
        Width = 660; Height = 620; MinHeight = 420; MinWidth = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetResourceReference(BackgroundProperty, "InkBrush");
        SetResourceReference(ForegroundProperty, "TextBrush");
        var painel = new StackPanel { Margin = new Thickness(22) };
        painel.Children.Add(new TextBlock { Text = "ONVIF · " + equipamento.Address, FontSize = 22, TextWrapping = TextWrapping.Wrap });
        Adicionar(painel, "Porta HTTPS (certificado válido obrigatório)", porta);
        Adicionar(painel, "Porta TCP do RTSP", rtsp);
        Adicionar(painel, "Usuário ONVIF", usuario);
        Adicionar(painel, "Senha (não armazenada)", senha);
        painel.Children.Add(ws);
        consultar.SetResourceReference(StyleProperty, "Primary"); consultar.Margin = new Thickness(0, 18, 0, 12);
        painel.Children.Add(consultar);
        var video=new Button {Content="Perfis ONVIF e vídeo local",Margin=new Thickness(0,8,0,12)};
        video.SetResourceReference(StyleProperty,"Ghost");
        video.Click+=(_,_)=>new JanelaDePerfisCftv(dispositivo){Owner=this}.ShowDialog();
        painel.Children.Add(video);painel.Children.Add(estado);
        Content = new ScrollViewer { Content = painel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        consultar.Click += async (_, _) => await ConsultarAsync();
        Closed += (_, _) => { senha.Clear(); fim.Cancel(); };
    }

    private static void Adicionar(StackPanel painel, string rotulo, Control controle)
    {
        painel.Children.Add(new TextBlock { Text = rotulo, Margin = new Thickness(0, 12, 0, 4), TextWrapping = TextWrapping.Wrap });
        if (controle is TextBox) controle.SetResourceReference(StyleProperty, "Field");
        painel.Children.Add(controle);
    }

    private async Task ConsultarAsync()
    {
        if (!int.TryParse(porta.Text, out int p) || p is < 1 or > 65535 ||
            !int.TryParse(rtsp.Text, out int r) || r is < 1 or > 65535 ||
            usuario.Text.Length is < 1 or > 128 || senha.Password.Length is < 1 or > 1024)
        { estado.Text = "Confira as portas e credenciais."; return; }
        consultar.IsEnabled = false;
        string segredo = senha.Password; senha.Clear();
        estado.Text = "Consultando...";
        try
        {
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarMonitoramento, $"cftv:{dispositivo.Id}");
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, $"cftv:{dispositivo.Id}");
            using var prazo = CancellationTokenSource.CreateLinkedTokenSource(fim.Token);
            prazo.CancelAfter(TimeSpan.FromSeconds(18));
            string alvo = dispositivo.Address.Trim();
            if (Uri.CheckHostName(alvo) is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
                throw new InvalidDataException();
            var destino = new UriBuilder("https", alvo, p, "/onvif/device_service").Uri;
            using var handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false, UseCookies=false,
                Credentials = ws.IsChecked == true ? null : new NetworkCredential(usuario.Text.Trim(), segredo), MaxResponseHeadersLength = 32 };
            using var cliente = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
            bool token = ws.IsChecked == true;
            string nome = usuario.Text.Trim();
            long inicio = Stopwatch.GetTimestamp();
            var dados = await SolicitarAsync(cliente, destino, "GetDeviceInformation", nome, segredo, token, prazo.Token);
            double duracao = Stopwatch.GetElapsedTime(inicio).TotalMilliseconds;
            XNamespace n = "http://www.onvif.org/ver10/device/wsdl";
            string[] campos = ["Manufacturer", "Model", "FirmwareVersion", "SerialNumber", "HardwareId"];
            var linhas = campos.Select((x, i) => new[] { "Fabricante", "Modelo", "Firmware", "Serial", "Hardware" }[i] + ": " + Limpar(dados.Element(n+x)?.Value)).ToList();
            try
            {
                var servicos = await SolicitarAsync(cliente, destino, "GetServices", nome, segredo, token, prazo.Token);
                linhas.Add("Serviços ONVIF: " + string.Join(", ", servicos.Elements(n+"Service").Take(40)
                    .Select(x => Limpar(x.Element(n+"Namespace")?.Value)).Distinct()));
            }
            catch (Exception) when (!prazo.IsCancellationRequested) { linhas.Add("Lista de serviços indisponível."); }
            linhas.Add($"Resposta ONVIF: {duracao:F0} ms");
            using var tcp = new TcpClient();
            try
            {
                using var tempo = CancellationTokenSource.CreateLinkedTokenSource(prazo.Token);
                tempo.CancelAfter(TimeSpan.FromSeconds(3));
                await tcp.ConnectAsync(alvo, r, tempo.Token);
                linhas.Add("RTSP: porta TCP acessível (não valida vídeo ou gravação).");
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException) { linhas.Add("RTSP: porta TCP não confirmada."); }
            SessaoAplicacao.Exigir(PermissaoAplicacao.ConsultarInventario, $"cftv:{dispositivo.Id}");
            estado.Text = string.Join(Environment.NewLine, linhas);
        }
        catch (Exception) { if (!fim.IsCancellationRequested) estado.Text = "ONVIF indisponível. Confira TLS, credenciais, relógio, porta e modo de autenticação."; }
        finally { consultar.IsEnabled = true; }
    }

    private static string Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? "Não informado"
        : new string(texto.Where(x => !char.IsControl(x)).Take(200).ToArray());

    internal static async Task<XElement> SolicitarAsync(HttpClient cliente, Uri destino, string operacao,
        string usuario, string senha, bool token, CancellationToken ct,XElement? corpo=null)
    {
        XNamespace s = "http://www.w3.org/2003/05/soap-envelope";
        XNamespace n = corpo?.Name.Namespace ?? XNamespace.Get("http://www.onvif.org/ver10/device/wsdl");
        XNamespace w = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
        XNamespace u = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
        XElement cabecalho = new(s+"Header");
        if (token)
        {
            byte[] nonce = RandomNumberGenerator.GetBytes(16);
            string criado = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
            byte[] sufixo = Encoding.UTF8.GetBytes(criado + senha);
            byte[] material = new byte[nonce.Length+sufixo.Length];
            nonce.CopyTo(material, 0); sufixo.CopyTo(material, nonce.Length);
            string digest;
            try { digest = Convert.ToBase64String(SHA1.HashData(material)); }
            finally { CryptographicOperations.ZeroMemory(material); CryptographicOperations.ZeroMemory(sufixo); }
            cabecalho.Add(new XElement(w+"Security", new XElement(w+"UsernameToken", new XElement(w+"Username", usuario),
                new XElement(w+"Password", new XAttribute("Type","http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest"), digest),
                new XElement(w+"Nonce", new XAttribute("EncodingType","http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary"), Convert.ToBase64String(nonce)),
                new XElement(u+"Created", criado))));
        }
        XElement pedido = corpo??new XElement(n+operacao);
        if (operacao == "GetServices") pedido.Add(new XElement(n+"IncludeCapability", false));
        var envelope = new XElement(s+"Envelope", cabecalho, new XElement(s+"Body", pedido));
        using var req = new HttpRequestMessage(HttpMethod.Post, destino);
        req.Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/soap+xml");
        req.Content.Headers.ContentType!.Parameters.Add(new("action", "\"" + n.NamespaceName + "/" + operacao + "\""));
        using var resp = await cliente.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
        resp.EnsureSuccessStatusCode();
        const int limite = 262144;
        if (resp.Content.Headers.ContentLength > limite) throw new InvalidDataException();
        await using var entrada = await resp.Content.ReadAsStreamAsync(ct);
        using var memoria = new MemoryStream();
        byte[] bloco = new byte[4096];
        int lido;
        while ((lido = await entrada.ReadAsync(bloco.AsMemory(), ct)) > 0)
        {
            if (memoria.Length+lido > limite) throw new InvalidDataException();
            memoria.Write(bloco, 0, lido);
        }
        memoria.Position = 0;
        using var xml = XmlReader.Create(memoria, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = limite });
        var doc = XDocument.Load(xml);
        return doc.Root?.Element(s+"Body")?.Element(n+(operacao+"Response")) ?? throw new InvalidDataException();
    }
}
