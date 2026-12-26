using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using QRCoder;

namespace Vitrola;

/// <summary>
/// Controle remoto pela rede local: serve uma página ao celular e recebe os comandos dela.
/// Só responde a quem tem a chave contida no QR code.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private const int Port = 47322, MaxHeader = 8192, MaxBody = 2048;

    private static readonly HashSet<string> Commands =
    [
        "state", "toggle", "next", "previous", "seek", "search", "volumeUp", "volumeDown", "mute",
        "up", "down", "left", "right", "ok", "back", "menu", "home",
    ];

    private readonly CancellationTokenSource _cts = new();
    private readonly string _key;
    private TcpListener? _http;

    /// <summary>Endereço para o celular; nulo se não há rede ou a porta está ocupada.</summary>
    public string? Url { get; private set; }

    public Func<string, string?, Task<string>>? Command { get; set; }

    public RemoteServer(string dataDir)
    {
        // A chave é mantida para o celular não precisar ler o QR code toda vez.
        var file = Path.Combine(dataDir, "remote-key");
        _key = File.Exists(file) ? File.ReadAllText(file).Trim() : "";
        if (_key.Length != 32) File.WriteAllText(file, _key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
    }

    public void Start()
    {
        if (LocalAddress() is not { } ip) return;
        try
        {
            _http = new TcpListener(IPAddress.Any, Port);
            _http.Start();
            // Depois do '#': o navegador não envia a chave no pedido da página.
            Url = $"http://{ip}:{Port}/#{_key}";
            _ = AcceptLoopAsync(_http);
        }
        catch (SocketException) { _http = null; }
    }

    private static IPAddress? LocalAddress() => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .Select(n => n.GetIPProperties())
        // Com gateway = rede de verdade; descarta adaptadores virtuais.
        .Where(p => p.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses)
        .Select(a => a.Address)
        .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);

    /// <summary>QR code do endereço, uma string de 0/1 por linha.</summary>
    public string[] QrRows()
    {
        if (Url is null) return [];
        using var generator = new QRCodeGenerator();
        using var qr = generator.CreateQrCode(Url, QRCodeGenerator.ECCLevel.M);
        return qr.ModuleMatrix.Select(row => string.Concat(row.Cast<bool>().Select(b => b ? '1' : '0'))).ToArray();
    }

    private async Task AcceptLoopAsync(TcpListener listener)
    {
        while (!_cts.IsCancellationRequested)
        {
            try { _ = HandleAsync(await listener.AcceptTcpClientAsync(_cts.Token)); }
            catch (SocketException) { }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException) { return; }
        }
    }

    private async Task HandleAsync(TcpClient client)
    {
        using var _ = client;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        try
        {
            var stream = client.GetStream();
            if (await ReadRequestAsync(stream, timeout.Token) is not { } request) return;
            var (status, type, body) = await RespondAsync(request).WaitAsync(timeout.Token);
            var bytes = Encoding.UTF8.GetBytes(body);
            var head = $"HTTP/1.1 {status}\r\nContent-Type: {type}; charset=utf-8\r\nContent-Length: {bytes.Length}\r\n" +
                       "Cache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n" +
                       "Content-Security-Policy: default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; " +
                       "connect-src 'self'; img-src https: data:; frame-ancestors 'none'\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(head), timeout.Token);
            await stream.WriteAsync(bytes, timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException
                                       or TimeoutException or InvalidOperationException or System.Runtime.InteropServices.COMException) { }
    }

    private async Task<(string Status, string Type, string Body)> RespondAsync(Request r)
    {
        // Host tem de ser um IP: impede que um site aponte o próprio domínio para este PC.
        if (!r.Headers.TryGetValue("Host", out var host) || !IPEndPoint.TryParse(host, out var _)) return ("403 Forbidden", "text/plain", "");
        if (r.Headers.TryGetValue("Origin", out var origin) && origin != $"http://{host}") return ("403 Forbidden", "text/plain", "");

        if (r is { Method: "GET", Path: "/" }) return ("200 OK", "text/html", MusicViewHandler.Resource("remote.html"));
        if (r is not { Method: "POST", Path: "/api" }) return ("404 Not Found", "text/plain", "");

        r.Headers.TryGetValue("X-Key", out var key);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(key ?? ""), Encoding.UTF8.GetBytes(_key)))
            return ("401 Unauthorized", "application/json", "{}");

        try
        {
            using var doc = JsonDocument.Parse(r.Body);
            var name = doc.RootElement.GetProperty("name").GetString() ?? "";
            var arg = doc.RootElement.TryGetProperty("arg", out var a) ? a.ToString() : null;
            if (!Commands.Contains(name) || Command is null) return ("400 Bad Request", "application/json", "{}");
            return ("200 OK", "application/json", await Command(name, arg));
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return ("400 Bad Request", "application/json", "{}");
        }
    }

    private sealed record Request(string Method, string Path, Dictionary<string, string> Headers, string Body);

    private static async Task<Request?> ReadRequestAsync(NetworkStream stream, CancellationToken ct)
    {
        var buffer = new byte[MaxHeader + MaxBody];
        int length = 0, headerEnd;
        while ((headerEnd = buffer.AsSpan(0, length).IndexOf("\r\n\r\n"u8)) < 0)
        {
            if (length >= MaxHeader) return null;
            var read = await stream.ReadAsync(buffer.AsMemory(length, MaxHeader - length), ct);
            if (read == 0) return null;
            length += read;
        }

        var lines = Encoding.ASCII.GetString(buffer, 0, headerEnd).Split("\r\n");
        var start = lines[0].Split(' ');
        if (start.Length < 3) return null;
        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var line in lines.Skip(1))
        {
            var colon = line.IndexOf(':');
            if (colon > 0) headers[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        var contentLength = 0;
        if (headers.TryGetValue("Content-Length", out var cl) &&
            (!int.TryParse(cl, out contentLength) || contentLength is < 0 or > MaxBody)) return null;

        var bodyStart = headerEnd + 4;
        while (length < bodyStart + contentLength)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length, bodyStart + contentLength - length), ct);
            if (read == 0) return null;
            length += read;
        }
        return new Request(start[0], start[1].Split('?')[0], headers,
            Encoding.UTF8.GetString(buffer, bodyStart, contentLength));
    }

    public void Dispose()
    {
        _cts.Cancel();
        _http?.Stop();
    }
}
