
using System.Net;
using System.Net.Mail;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;

namespace Netgatewaysaver.Services.Notificacoes;

public sealed record ConfiguracaoSmtpSeguro(string Servidor, int Porta, string Remetente,
    IReadOnlyList<string> Destinatarios, string Usuario, string Senha,
    bool UsarStartTls = true, TimeSpan? Timeout = null, bool UsarOAuth2 = false)
{
    public override string ToString() => "SMTP [protegido]";
    public void Validar()
    {
        if (string.IsNullOrWhiteSpace(Servidor) || Servidor.Length > 253 || Porta is < 1 or > 65535
            || Uri.CheckHostName(Servidor) == UriHostNameType.Unknown || Servidor.Any(char.IsWhiteSpace)
            || Servidor.Contains('\r') || Servidor.Contains('\n')
            || (UsarOAuth2 ? !RespostaXoauth2.Valida(Usuario,Senha) :
                string.IsNullOrWhiteSpace(Usuario) || Usuario.Length > 128 || string.IsNullOrEmpty(Senha) || Senha.Length > 256
                || Encoding.UTF8.GetByteCount(Usuario + "\0" + Senha) > 360)
            || !UsarStartTls || Destinatarios is null || Destinatarios.Count is < 1 or > 50
            || Timeout is { } t && (t < TimeSpan.FromSeconds(2) || t > TimeSpan.FromSeconds(60)))
            throw new ArgumentException("Configuração SMTP inválida. STARTTLS é obrigatório neste canal.");

        ValidarEndereco(Remetente);

        foreach (string destinatario in Destinatarios)
            ValidarEndereco(destinatario);
    }

    private static void ValidarEndereco(string valor)
    {
        var endereco = new MailAddress(valor);

        if (valor.Any(c => c > 127 || char.IsControl(c)) || endereco.Address.Any(c => c > 127) || endereco.Address.Length > 254)
            throw new ArgumentException("Endereço SMTP deve usar formato ASCII compatível sem SMTPUTF8.");
    }
}

public sealed record AnexoSmtp(string Nome,string Tipo,byte[] Conteudo);

public sealed class CanalSmtpSeguro(ConfiguracaoSmtpSeguro configuracao) : ICanalDeNotificacao
{
    public Task EnviarAsync(NotificacaoOperacional notificacao,CancellationToken cancellationToken=default)=>
        EnviarComAnexosAsync(notificacao,[],cancellationToken);

    public async Task EnviarComAnexosAsync(NotificacaoOperacional notificacao,IReadOnlyList<AnexoSmtp> anexos,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(anexos);
        if(anexos.Count>3||anexos.Any(a=>a==null||a.Conteudo is not {Length:>0 and <=2097152}||
            a.Tipo is not ("text/csv" or "application/json" or "application/pdf")||
            !System.Text.RegularExpressions.Regex.IsMatch(a.Nome??"",@"\A[A-Za-z0-9_.-]{1,80}\z"))||
            anexos.Sum(a=>(long)a.Conteudo.Length)>4194304)
            throw new ArgumentException("Anexos SMTP inválidos.");

        ArgumentNullException.ThrowIfNull(notificacao);
        configuracao.Validar();

        if (!Enum.IsDefined(notificacao.Severidade))
            throw new ArgumentException("Severidade inválida.", nameof(notificacao));

        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limite.CancelAfter(configuracao.Timeout ?? TimeSpan.FromSeconds(15));

        using var cliente = new TcpClient();

        await cliente.ConnectAsync(configuracao.Servidor, configuracao.Porta, limite.Token).ConfigureAwait(false);

        Stream fluxo = cliente.GetStream();

        using var escritor = new StreamWriter(fluxo, new UTF8Encoding(false), 1024, true)
        {
            NewLine = "\r\n",
            AutoFlush = true
        };

        await LerRespostaAsync(fluxo, [220], limite.Token).ConfigureAwait(false);

        await ComandoAsync(escritor, fluxo, "EHLO netgatewaysaver.local", [250], limite.Token).ConfigureAwait(false);
        await ComandoAsync(escritor, fluxo, "STARTTLS", [220], limite.Token).ConfigureAwait(false);

        using var tls = new SslStream(fluxo, false);

        await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
        {
            TargetHost = configuracao.Servidor,
            EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
            CertificateRevocationCheckMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.Online
        }, limite.Token).ConfigureAwait(false);

        fluxo = tls;

        using var escritorTls = new StreamWriter(fluxo, new UTF8Encoding(false), 1024, true)
        {
            NewLine = "\r\n",
            AutoFlush = true
        };

        await ComandoAsync(escritorTls, fluxo, "EHLO netgatewaysaver.local", [250], limite.Token).ConfigureAwait(false);

        if(configuracao.UsarOAuth2)
        {
            await ComandoAsync(escritorTls,fluxo,"AUTH XOAUTH2",[334],limite.Token).ConfigureAwait(false);
            await RespostaXoauth2.EnviarAsync(tls,configuracao.Usuario,configuracao.Senha,limite.Token).ConfigureAwait(false);
            int codigo=await LerCodigoAsync(fluxo,limite.Token).ConfigureAwait(false);
            if(codigo==334)
            {
                await escritorTls.WriteLineAsync(ReadOnlyMemory<char>.Empty,limite.Token).ConfigureAwait(false);
                await LerCodigoAsync(fluxo,limite.Token).ConfigureAwait(false);
                throw new IOException("Autenticação SMTP OAuth2 recusada.");
            }
            if(codigo!=235)throw new IOException("Autenticação SMTP OAuth2 recusada.");
        }
        else
        {
            await AutenticarPlainAsync(tls, configuracao.Usuario, configuracao.Senha, limite.Token).ConfigureAwait(false);
        }

        await ComandoAsync(escritorTls, fluxo,
            "MAIL FROM:<" + new MailAddress(configuracao.Remetente).Address + ">",
            [250], limite.Token).ConfigureAwait(false);

        foreach (string destinatario in configuracao.Destinatarios)
        {
            await ComandoAsync(escritorTls, fluxo,
                "RCPT TO:<" + new MailAddress(destinatario).Address + ">",
                [250, 251], limite.Token).ConfigureAwait(false);
        }

        await ComandoAsync(escritorTls, fluxo, "DATA", [354], limite.Token).ConfigureAwait(false);

        string assunto = $"[Netgatewaysaver][{notificacao.Severidade}] {notificacao.Titulo}";

        if (notificacao.Mensagem is null || notificacao.Mensagem.Length > 4096
            || string.IsNullOrWhiteSpace(notificacao.Titulo) || notificacao.Titulo.Length > 256
            || string.IsNullOrWhiteSpace(notificacao.Origem) || notificacao.Origem.Length > 256)
            throw new ArgumentException("Conteúdo de notificação SMTP inválido.", nameof(notificacao));

        string corpo = CodificarCorpoSmtp(
            $"Evento: {notificacao.Id:D}\nOrigem: {notificacao.Origem}\nSeveridade: {notificacao.Severidade}\nCriado UTC: {notificacao.CriadaEmUtc:O}\nSimulado: {notificacao.Simulada}\n\n{notificacao.Mensagem}");

        string destinatarios = string.Join(",\r\n ",
            configuracao.Destinatarios.Select(x => "<" + new MailAddress(x).Address + ">"));

        string cabecalho =
            $"From: <{new MailAddress(configuracao.Remetente).Address}>\r\n" +
            $"To: {destinatarios}\r\n" +
            $"Subject: {CodificarCabecalho(assunto)}\r\n" +
            $"Date: {DateTimeOffset.UtcNow:R}\r\n" +
            $"Message-ID: <{notificacao.Id:D}@netgatewaysaver.invalid>\r\n" +
            "MIME-Version: 1.0\r\n";
        const string texto="Content-Type: text/plain; charset=utf-8\r\nContent-Transfer-Encoding: base64\r\n\r\n";
        var mensagem=new StringBuilder(cabecalho);
        if(anexos.Count==0)mensagem.Append(texto).Append(corpo).Append("\r\n.");
        else
        {
            string limiteMime="ngs-"+Guid.NewGuid().ToString("N");
            mensagem.Append("Content-Type: multipart/mixed; boundary=\"").Append(limiteMime).Append("\"\r\n\r\n");
            mensagem.Append("--").Append(limiteMime).Append("\r\n").Append(texto).Append(corpo).Append("\r\n");
            foreach(var a in anexos)
                mensagem.Append("--").Append(limiteMime).Append("\r\nContent-Type: ").Append(a.Tipo)
                    .Append("\r\nContent-Transfer-Encoding: base64\r\nContent-Disposition: attachment; filename=\"")
                    .Append(a.Nome).Append("\"\r\n\r\n").Append(Convert.ToBase64String(a.Conteudo,Base64FormattingOptions.InsertLineBreaks)).Append("\r\n");
            mensagem.Append("--").Append(limiteMime).Append("--\r\n.");
        }
        await escritorTls.WriteLineAsync(mensagem.ToString().AsMemory(), limite.Token).ConfigureAwait(false);
        await LerRespostaAsync(fluxo, [250], limite.Token).ConfigureAwait(false);
        try { await ComandoAsync(escritorTls, fluxo, "QUIT", [221], limite.Token).ConfigureAwait(false); }
        catch(Exception e) when(e is IOException or OperationCanceledException or SocketException) { }
    }

    private static async Task AutenticarPlainAsync(Stream fluxo,
        string usuario, string senha, CancellationToken cancellationToken)
    {
        char[] texto = new char[usuario.Length + senha.Length + 2];

        usuario.AsSpan().CopyTo(texto.AsSpan(1));
        senha.AsSpan().CopyTo(texto.AsSpan(usuario.Length + 2));

        byte[] bytes = new byte[Encoding.UTF8.GetByteCount(texto)];
        char[] base64 = new char[((bytes.Length + 2) / 3) * 4];
        byte[] comando = new byte[11 + base64.Length + 2];

        try
        {
            Encoding.UTF8.GetBytes(texto, bytes);

            if (!Convert.TryToBase64Chars(bytes, base64, out int quantidade))
                throw new CryptographicException("Não foi possível codificar as credenciais SMTP.");

            byte[] prefixo = Encoding.ASCII.GetBytes("AUTH PLAIN ");

            try
            {
                prefixo.CopyTo(comando, 0);

                for (int i = 0; i < quantidade; i++)
                    comando[prefixo.Length + i] = (byte)base64[i];

                comando[prefixo.Length + quantidade] = 13;
                comando[prefixo.Length + quantidade + 1] = 10;

                await fluxo.WriteAsync(
                    comando.AsMemory(0, prefixo.Length + quantidade + 2),
                    cancellationToken).ConfigureAwait(false);

                await fluxo.FlushAsync(cancellationToken).ConfigureAwait(false);

                await LerRespostaAsync(fluxo, [235], cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(prefixo);
            }
        }
        finally
        {
            Array.Clear(texto);
            CryptographicOperations.ZeroMemory(bytes);
            Array.Clear(base64);
            CryptographicOperations.ZeroMemory(comando);
        }
    }

    private static async Task ComandoAsync(StreamWriter escritor, Stream fluxo, string comando,
        int[] codigos, CancellationToken ct)
    {
        if (comando.Contains('\r') || comando.Contains('\n'))
            throw new InvalidDataException("Comando SMTP inválido.");

        await escritor.WriteLineAsync(comando.AsMemory(), ct).ConfigureAwait(false);

        await LerRespostaAsync(fluxo, codigos, ct).ConfigureAwait(false);
    }

    private static async Task LerRespostaAsync(Stream fluxo, int[] codigos, CancellationToken ct)
    {
        int codigo=await LerCodigoAsync(fluxo,ct).ConfigureAwait(false);
        if (!codigos.Contains(codigo))
            throw new IOException($"Servidor SMTP recusou operação ({codigo}).");
    }

    private static async Task<int> LerCodigoAsync(Stream fluxo,CancellationToken ct)
    {
        int codigo = -1;
        int codigoInicial = -1;
        int linhas = 0;
        string linha;

        do
        {
            linha = await LerLinhaLimitadaAsync(fluxo, 2048, ct).ConfigureAwait(false);

            if (++linhas > 50 || linha.Length < 3
                || !int.TryParse(linha.AsSpan(0, 3), out codigo)
                || linha.Length > 3 && linha[3] is not '-' and not ' ')
                throw new IOException("Resposta SMTP inválida ou encerrada.");

            if (codigoInicial < 0)
                codigoInicial = codigo;
            else if (codigo != codigoInicial)
                throw new IOException("Resposta SMTP multilinha inconsistente.");

        } while (linha.Length > 3 && linha[3] == '-');

        return codigo;
    }

    private static async Task<string> LerLinhaLimitadaAsync(Stream fluxo, int limite, CancellationToken ct)
    {
        byte[] linha = new byte[limite];
        byte[] unidade = new byte[1];
        int quantidade = 0;
        bool recebeuCarriageReturn = false;

        while (true)
        {
            int lido = await fluxo.ReadAsync(unidade.AsMemory(), ct).ConfigureAwait(false);

            if (lido == 0)
                throw new IOException("Servidor SMTP encerrou a conexão durante uma resposta.");

            byte atual = unidade[0];

            if (recebeuCarriageReturn)
            {
                if (atual != 0x0A)
                    throw new IOException("Resposta SMTP não terminou com CRLF.");

                return Encoding.ASCII.GetString(linha, 0, quantidade);
            }

            if (atual == 0x0D)
            {
                recebeuCarriageReturn = true;
                continue;
            }

            if (atual == 0x0A || atual > 0x7E || atual < 0x20 || quantidade == limite)
                throw new IOException("Linha SMTP excede o limite ou contém caracteres inválidos.");

            linha[quantidade++] = atual;
        }
    }

    private static string CodificarCabecalho(string valor) =>
        "=?UTF-8?B?" +
        Convert.ToBase64String(Encoding.UTF8.GetBytes(
            valor.Replace("\r", " ").Replace("\n", " "))) +
        "?=";

    private static string CodificarCorpoSmtp(string valor)
    {
        string normalizado = valor
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n');

        string codificado = Convert.ToBase64String(Encoding.UTF8.GetBytes(normalizado));

        return string.Join("\r\n",
            Enumerable.Range(0, (codificado.Length + 75) / 76)
                .Select(i => codificado.Substring(
                    i * 76,
                    Math.Min(76, codificado.Length - i * 76))));
    }
}
