using HtmlNdiEngine.Models;
using Serilog;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace HtmlNdiEngine.Engine;

/// <summary>
/// Minimal HTTP control API for a single converter instance (plain TcpListener,
/// no http.sys/URL ACL required). Mirrors the upstream Tractus.HtmlToNdi endpoints.
/// </summary>
public partial class ControlApiServer : IDisposable
{
    private readonly ConverterInstance _instance;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;

    public int Port { get; private set; }

    public ControlApiServer(ConverterInstance instance)
    {
        _instance = instance;
    }

    public void Start(int port)
    {
        Port = port;
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        _cts = new CancellationTokenSource();
        Task.Run(() => AcceptLoop(_cts.Token));
        Log.Information("[{Name}] Control API listening on port {Port}", _instance.Config.Name, port);
    }

    private async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener!.AcceptTcpClientAsync(ct);
            }
            catch (Exception)
            {
                return;
            }

            _ = Task.Run(() => HandleClient(client), ct);
        }
    }

    private async Task HandleClient(TcpClient client)
    {
        try
        {
            using (client)
            {
                client.ReceiveTimeout = 5000;
                var stream = client.GetStream();

                // Read request line + headers until blank line.
                var header = new List<byte>();
                var buf = new byte[1];
                var state = 0;
                while (state < 4)
                {
                    var n = await stream.ReadAsync(buf, 0, 1);
                    if (n == 0) return;
                    header.Add(buf[0]);
                    state = buf[0] switch
                    {
                        (byte)'\r' when state is 0 or 2 => state + 1,
                        (byte)'\n' when state is 1 or 3 => state + 1,
                        _ => 0,
                    };
                }

                var headerText = Encoding.ASCII.GetString(header.ToArray());
                var requestLine = headerText.Split("\r\n")[0];
                var parts = requestLine.Split(' ');
                if (parts.Length < 2)
                {
                    return;
                }

                var method = parts[0].ToUpperInvariant();
                var uri = new Uri("http://localhost" + parts[1]);
                var segments = uri.AbsolutePath.Trim('/').Split('/');

                var contentLength = 0;
                foreach (Match m in HeaderRegex().Matches(headerText))
                {
                    if (m.Groups[1].Value.Equals("Content-Length", StringComparison.OrdinalIgnoreCase))
                    {
                        int.TryParse(m.Groups[2].Value.Trim(), out contentLength);
                    }
                }

                var body = "";
                if (contentLength > 0)
                {
                    var bodyBuf = new byte[contentLength];
                    var read = 0;
                    while (read < contentLength)
                    {
                        var n = await stream.ReadAsync(bodyBuf.AsMemory(read, contentLength - read));
                        if (n == 0) break;
                        read += n;
                    }

                    body = Encoding.UTF8.GetString(bodyBuf, 0, read);
                }

                var (status, payload) = Route(method, segments, body);
                await WriteResponse(stream, status, payload);
            }
        }
        catch { }
    }

    private (int status, string payload) Route(string method, string[] segments, string body)
    {
        try
        {
            switch (segments[0].ToLowerInvariant())
            {
                case "seturl" when method == "POST":
                {
                    var url = JsonSerializer.Deserialize<Dictionary<string, string>>(body)?["url"];
                    if (string.IsNullOrWhiteSpace(url))
                    {
                        return (400, "\"missing url\"");
                    }

                    _instance.SetUrl(url);
                    return (200, "true");
                }
                case "scroll" when segments.Length == 2 && int.TryParse(segments[1], out var inc):
                    _instance.ScrollBy(inc);
                    return (200, "true");
                case "click" when segments.Length == 3 &&
                                  int.TryParse(segments[1], out var x) &&
                                  int.TryParse(segments[2], out var y):
                    _instance.Click(x, y);
                    return (200, "true");
                case "keystroke" when method == "POST":
                {
                    var toSend = JsonSerializer.Deserialize<SendKeystrokeModel>(body,
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })?.ToSend ?? "";
                    _instance.SendKeystrokes(toSend);
                    return (200, "true");
                }
                case "type" when segments.Length == 2:
                    _instance.SendKeystrokes(Uri.UnescapeDataString(segments[1]));
                    return (200, "true");
                case "refresh":
                    _instance.Refresh();
                    return (200, "true");
                case "status":
                    return (200, JsonSerializer.Serialize(new
                    {
                        name = _instance.Config.Name,
                        url = _instance.CurrentUrl,
                        width = _instance.Config.Width,
                        height = _instance.Config.Height,
                        frameRate = _instance.Config.FrameRate,
                        port = Port,
                        running = _instance.IsRunning,
                    }));
                default:
                    return (404, "\"not found\"");
            }
        }
        catch (Exception ex)
        {
            return (500, JsonSerializer.Serialize(ex.Message));
        }
    }

    private static async Task WriteResponse(NetworkStream stream, int status, string payload)
    {
        var reason = status switch { 200 => "OK", 400 => "Bad Request", 404 => "Not Found", _ => "Error" };
        var body = Encoding.UTF8.GetBytes(payload);
        var head = Encoding.ASCII.GetBytes(
            $"HTTP/1.1 {status} {reason}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head);
        await stream.WriteAsync(body);
    }

    [GeneratedRegex(@"(?im)^([^:\r\n]+):[ \t]*(.+)$")]
    private static partial Regex HeaderRegex();

    public void Dispose()
    {
        try { _cts?.Cancel(); } catch { }
        try { _listener?.Stop(); } catch { }
        _cts?.Dispose();
    }
}
