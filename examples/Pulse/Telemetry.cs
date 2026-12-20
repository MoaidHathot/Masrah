using System.Globalization;
using System.Text.Json;
using Masrah;

// The Collector file exporter writes one OTLP JSON envelope per line. Keep a bounded tail,
// tolerate an incomplete last record, and consume a bounded amount of work per refresh.
internal sealed class Telemetry(string? path, OtlpReceiver? receiver)
{
    private long offset;
    private bool skipping;
    public List<string> Events { get; } = [];
    private readonly Dictionary<string, List<double>> metrics = [];
    public IReadOnlyDictionary<string, List<double>> Metrics => metrics;
    public int Invalid { get; private set; }

    public void Refresh()
    {
        if (receiver != null)
        {
            for (int i = 0; i < 4 && receiver.TryRead(out var data); i++)
            {
                using var message = JsonDocument.Parse(data);
                try { Read(message.RootElement); }
                catch (InvalidOperationException) { Invalid++; }
            }
            return;
        }
        if (path == null) return;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (offset > file.Length) { offset = 0; skipping = false; }
        file.Position = offset;
        var buffer = new byte[Math.Min(1_048_576, file.Length - offset)];
        if (buffer.Length == 0) return;
        int count = file.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        int start = 0;
        if (skipping)
        {
            int end = Array.IndexOf(buffer, (byte)'\n', 0, count);
            if (end < 0) { offset += count; return; }
            skipping = false;
            start = end + 1;
        }
        while (start < count)
        {
            int end = Array.IndexOf(buffer, (byte)'\n', start, count - start);
            if (end < 0 && count == 1_048_576) break;
            int length = (end < 0 ? count : end) - start;
            if (length > 0)
            {
                try
                {
                    using var envelope = JsonDocument.Parse(buffer.AsMemory(start, length));
                    Read(envelope.RootElement);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
                {
                    if (end < 0) break;
                    Invalid++;
                }
            }
            start = end < 0 ? count : end + 1;
        }
        if (start == 0 && count == 1_048_576) { Invalid++; start = count; skipping = true; }
        offset += start;
    }

    private static IEnumerable<JsonElement> Items(JsonElement item, string key) =>
        item.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Array ? value.EnumerateArray() : [];
    private static string Field(JsonElement item, string key) => item.TryGetProperty(key, out var value) ? value.ToString() : "";
    private void Add(string line)
    {
        if (Events.Count == 600) Events.RemoveAt(0);
        Events.Add(DisplayText.Sanitize(line[..Math.Min(2048, line.Length)]));
    }

    private void Read(JsonElement envelope)
    {
        foreach (var resource in Items(envelope, "resourceLogs"))
            foreach (var scope in Items(resource, "scopeLogs"))
                foreach (var entry in Items(scope, "logRecords"))
                {
                    string body = entry.TryGetProperty("body", out var message) && message.ValueKind == JsonValueKind.Object
                        ? Field(message, "stringValue") : Field(entry, "body");
                    Add($"{Field(entry, "severityText")}  {body}  {Field(entry, "attributes")}");
                }
        foreach (var resource in Items(envelope, "resourceSpans"))
            foreach (var scope in Items(resource, "scopeSpans"))
                foreach (var span in Items(scope, "spans"))
                {
                    long.TryParse(Field(span, "startTimeUnixNano"), out var start);
                    long.TryParse(Field(span, "endTimeUnixNano"), out var end);
                    Add($"{(end - start) / 1e6:F2} ms  {Field(span, "name")}  {Field(span, "status")}");
                }
        foreach (var resource in Items(envelope, "resourceMetrics"))
            foreach (var scope in Items(resource, "scopeMetrics"))
                foreach (var metric in Items(scope, "metrics"))
                {
                    if (!metric.TryGetProperty("gauge", out var data) && !metric.TryGetProperty("sum", out data) && !metric.TryGetProperty("histogram", out data)) continue;
                    var metricName = Field(metric, "name");
                    if (metricName.Length is 0 or > 256) continue;
                    foreach (var point in Items(data, "dataPoints"))
                    {
                        string value = point.TryGetProperty("asDouble", out var number) ? number.ToString() : Field(point, "asInt");
                        bool mean = false;
                        if (!double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sample))
                        {
                            if (!double.TryParse(Field(point, "sum"), NumberStyles.Float, CultureInfo.InvariantCulture, out var sum) ||
                                !long.TryParse(Field(point, "count"), out var n) || n <= 0) continue;
                            sample = sum / n; mean = true;
                        }
                        if (!double.IsFinite(sample)) continue;
                        var key = DisplayText.Sanitize(metricName + (mean ? " mean " : " ") + Field(point, "attributes"));
                        if (key.Length > 512) continue;
                        if (!metrics.TryGetValue(key, out var series))
                        {
                            if (metrics.Count == 128) continue;
                            metrics.Add(key, series = []);
                        }
                        if (series.Count == 600) series.RemoveAt(0);
                        series.Add(sample);
                    }
                }
        if (envelope.TryGetProperty("Message", out var log)) Add($"{Field(envelope, "LogLevel")}  {log}");
    }
}
