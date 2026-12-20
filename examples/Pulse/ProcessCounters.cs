using System.Diagnostics.Tracing;
using System.Globalization;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Tracing;

// Only System.Runtime counters. The event stream is consumed away from the UI loop.
internal sealed class ProcessCounters : IAsyncDisposable
{
    private readonly EventPipeSession session;
    private readonly Task reader;
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly object gate = new();
    private readonly Dictionary<string, double> values = [];

    public ProcessCounters(int pid)
    {
        var provider = new EventPipeProvider("System.Runtime", EventLevel.Informational, 0,
            new Dictionary<string, string> { ["EventCounterIntervalSec"] = "1" });
        session = new DiagnosticsClient(pid).StartEventPipeSession(provider, requestRundown: false, circularBufferMB: 4);
        reader = Task.Run(Read);
    }

    public Task Ready => ready.Task.WaitAsync(TimeSpan.FromSeconds(12));
    public bool Ended => reader.IsCompleted;

    private void Read()
    {
        try
        {
            using var source = new EventPipeEventSource(session.EventStream);
            source.Dynamic.All += e =>
            {
                if (e.ProviderName != "System.Runtime" || e.EventName != "EventCounters" ||
                    e.PayloadValue(0) is not IDictionary<string, object> envelope ||
                    !envelope.TryGetValue("Payload", out var payload) || payload is not IDictionary<string, object> data ||
                    !data.TryGetValue("Name", out var key) || key is not string name) return;
                bool delta = data.TryGetValue("Increment", out var value);
                if (!delta && !data.TryGetValue("Mean", out value)) return;
                double sample = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                if (!double.IsFinite(sample)) return;
                lock (gate)
                {
                    values[name] = delta ? values.GetValueOrDefault(name) + sample : sample;
                    if (values.ContainsKey("gc-heap-size") && values.ContainsKey("threadpool-thread-count") &&
                        values.ContainsKey("alloc-rate")) ready.TrySetResult();
                }
            };
            source.Process();
            ready.TrySetException(new IOException("Process exited before reporting runtime counters."));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            ready.TrySetException(new IOException("EventPipe stream ended: " + ex.Message, ex));
        }
    }

    public Sample Capture(double seconds, double cpu)
    {
        lock (gate)
        {
            double Get(string key) => values.GetValueOrDefault(key);
            return new(DateTimeOffset.UtcNow, seconds, cpu, (long)(Get("gc-heap-size") * 1_000_000),
                (long)Get("alloc-rate"), Get("total-pause-time-by-gc"), (int)Get("gen-0-gc-count"),
                (int)Get("gen-1-gc-count"), (int)Get("gen-2-gc-count"), (int)Get("threadpool-thread-count"),
                (long)Get("threadpool-queue-length"), Environment.ProcessorCount);
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { if (!Ended) session.Stop(); }
        catch (Exception e) when (e is IOException or ServerNotAvailableException) { }
        finally { session.Dispose(); }
        await reader.ConfigureAwait(false);
    }
}
