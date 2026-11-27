using System.Net;
using System.Net.Sockets;
using Avalonia.Platform;

namespace Stepler.App.Services;

/// <summary>
/// Локальный веб-сервер встроенной справки. Отдаёт страницу, стили и скриншоты только с 127.0.0.1.
/// </summary>
public sealed class LocalHelpServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;

    public string Url { get; }

    public LocalHelpServer()
    {
        var port = GetFreePort();
        Url = $"http://127.0.0.1:{port}/";
        _listener.Prefixes.Add(Url);
    }

    public void Start()
    {
        if (_listener.IsListening) return;
        _listener.Start();
        _loop = Task.Run(() => ServeAsync(_cts.Token), _cts.Token);
    }

    public void Dispose()
    {
        _cts.Cancel();
        if (_listener.IsListening) _listener.Stop();
        _loop?.Wait(TimeSpan.FromMilliseconds(200));
        _cts.Dispose();
        _listener.Close();
    }

    private async Task ServeAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync().WaitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { break; }
            catch (HttpListenerException) { break; }
            catch (ObjectDisposedException) { break; }
            _ = Task.Run(() => Handle(context), ct);
        }
    }

    private static void Handle(HttpListenerContext context)
    {
        try
        {
            var path = (context.Request.Url?.AbsolutePath ?? "/").TrimStart('/');
            if (string.IsNullOrWhiteSpace(path)) path = "index.html";
            path = path.Replace('\\', '/');
            if (path.Split('/').Any(p => p == "..") || !IsKnownAsset(path))
            {
                context.Response.StatusCode = 404;
                Write(context, "<h1>Страница не найдена</h1>", "text/html; charset=utf-8");
                return;
            }

            using var stream = AssetLoader.Open(new Uri("avares://Stepler.App/Assets/help/" + path));
            using var memory = new MemoryStream();
            stream.CopyTo(memory);
            Write(context, memory.ToArray(), ContentType(path));
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 500;
            Write(context, "<h1>Ошибка справки</h1><p>" + WebUtility.HtmlEncode(ex.Message) + "</p>",
                "text/html; charset=utf-8");
        }
    }

    private static bool IsKnownAsset(string path)
        => path is "index.html" or "assets/help.css" ||
           (path.StartsWith("assets/", StringComparison.OrdinalIgnoreCase) &&
            path.EndsWith(".png", StringComparison.OrdinalIgnoreCase));

    private static string ContentType(string path)
        => path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
            ? "image/png"
            : path.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
                ? "text/css; charset=utf-8"
                : "text/html; charset=utf-8";

    private static void Write(HttpListenerContext context, string text, string contentType)
        => Write(context, System.Text.Encoding.UTF8.GetBytes(text), contentType);

    private static void Write(HttpListenerContext context, byte[] bytes, string contentType)
    {
        context.Response.ContentType = contentType;
        context.Response.ContentLength64 = bytes.Length;
        context.Response.Headers.Add("Cache-Control", "no-store");
        context.Response.OutputStream.Write(bytes, 0, bytes.Length);
        context.Response.OutputStream.Close();
    }

    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }
}
