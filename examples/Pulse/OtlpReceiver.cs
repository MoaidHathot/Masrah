using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Threading.Channels;

// One local OTLP/HTTP endpoint. Only the UI thread mutates the dashboard. Bound
// both the decoded size of an export and the backlog while the view is paused.
internal sealed class OtlpReceiver : IAsyncDisposable
{
    private readonly HttpListener listener = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<byte[]> queue = Channel.CreateBounded<byte[]>(16);
    private readonly Task loop;
    public string Label { get; }
    public OtlpReceiver(int port)
    {
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        Label = $" :{port}";
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        loop = ServeAsync();
    }

    public bool TryRead(out byte[] export) => queue.Reader.TryRead(out export!);

    private async Task ServeAsync()
    {
        while (!lifetime.IsCancellationRequested)
        {
            try
            {
                var context = await listener.GetContextAsync().ConfigureAwait(false);
                using var response = context.Response;
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                int status;
                try { status = await AcceptAsync(context.Request, deadline.Token).ConfigureAwait(false); }
                catch (Exception e) when (e is JsonException or InvalidDataException or InvalidOperationException) { status = 400; }
                catch (OperationCanceledException) { status = 408; }
                response.StatusCode = status;
                if (status != 200) continue;
                response.ContentType = "application/json";
                response.ContentLength64 = 2;
                await response.OutputStream.WriteAsync("{}"u8.ToArray(), lifetime.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException or IOException or OperationCanceledException)
            {
                if (lifetime.IsCancellationRequested || !listener.IsListening) break;
            }
        }
    }

    private async Task<int> AcceptAsync(HttpListenerRequest request, CancellationToken token)
    {
        if (request.HttpMethod != "POST") return 405;
        string? name = request.Url?.AbsolutePath switch
        {
            "/v1/logs" => "resourceLogs",
            "/v1/traces" => "resourceSpans",
            "/v1/metrics" => "resourceMetrics",
            _ => null
        };
        if (name == null) return 404;
        var encoding = request.Headers["Content-Encoding"];
        if (encoding is not (null or "gzip" or "identity") ||
            !string.Equals(request.ContentType?.Split(';')[0].Trim(), "application/json", StringComparison.OrdinalIgnoreCase)) return 415;
        const int limit = 1_048_576;
        if (request.ContentLength64 > limit) return 413;
        using var gzip = encoding == "gzip" ? new GZipStream(request.InputStream, CompressionMode.Decompress) : null;
        var input = gzip ?? request.InputStream;
        using var bytes = new MemoryStream();
        var block = new byte[16384];
        while (await input.ReadAsync(block, token).ConfigureAwait(false) is var n && n > 0)
        {
            if (bytes.Length + n > limit) return 413;
            bytes.Write(block, 0, n);
        }
        var data = bytes.ToArray();
        using var doc = JsonDocument.Parse(data);
        if (!doc.RootElement.TryGetProperty(name, out var items) || items.ValueKind != JsonValueKind.Array) return 400;
        return queue.Writer.TryWrite(data) ? 200 : 429;
    }

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel();
        listener.Close();
        await loop.ConfigureAwait(false);
        lifetime.Dispose();
    }
}
