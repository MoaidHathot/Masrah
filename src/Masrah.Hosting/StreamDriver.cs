using System.Diagnostics;
using System.Text;

namespace Masrah.Hosting;

/// <summary>Serve a pair of UTF-8 streams supplied by the caller. Writes are backpressured;
/// each session owns a parser, writer and geometry. Streams remain caller-owned by default.</summary>
public class StreamDriver : IStageDriver
{
    private readonly Stream input, output;
    private readonly bool leaveOpen;
    private long viewport;
    private int started;
    public bool AlternateScreen { get; init; }
    public AnsiWriter Writer { get; }
    public TerminalReports Reports { get; } = new();
    public StreamDriver(Stream input, Stream output, int columns = 80, int rows = 24, bool leaveOpen = true, ColorMode colors = ColorMode.TrueColor)
    {
        if (!input.CanRead || !output.CanWrite) throw new ArgumentException("Expected readable input and writable output.");
        this.input = input; this.output = output; this.leaveOpen = leaveOpen;
        Writer = new(colors);
        Resize(columns, rows);
    }
    public void Resize(int columns, int rows)
    {
        if (columns is < 1 or > 1024 || rows is < 1 or > 512) throw new ArgumentOutOfRangeException(nameof(columns));
        Interlocked.Exchange(ref viewport, ((long)columns << 32) | (uint)rows);
    }
    private async Task Control(string text, CancellationToken token)
    {
        await output.WriteAsync(Encoding.UTF8.GetBytes(text), token).ConfigureAwait(false);
        await output.FlushAsync(token).ConfigureAwait(false);
    }
    public async Task<int> RunAsync(Stage stage, CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref started, 1) != 0) throw new InvalidOperationException("Supply a new driver for each connection.");
        var opts = stage.Display;
        var parser = new TerminalInput(Reports) { ExtendedReports = opts.ExtendedReports || opts.EnhancedKeyboard };
        var pacer = new FramePacer(opts.Fps);
        var events = new List<InputEvent>();
        using var reader = new StreamReader(input, Encoding.UTF8, false, 4096, leaveOpen: true);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var token = lifetime.Token;
        var chars = new char[4096];
        Task<int>? read = null;
        long size = 0;
        var clock = Stopwatch.StartNew();
        try
        {
            if (AlternateScreen) await Control(TerminalSession.EnterScreen + (opts.NoMouse ? TerminalSession.PasteOnly : TerminalSession.InputOn), token);
            if (parser.ExtendedReports)
            {
                parser.ExpectReports(.35);
                await Control(TerminalReports.CapabilityQuery, token);
            }
            var eof = false;
            while (!stage.QuitRequested && !eof)
            {
                token.ThrowIfCancellationRequested();
                var now = clock.Elapsed;
                var seconds = now.TotalSeconds;
                events.Clear();
                if (read is { IsCompleted: true })
                {
                    var n = await read.ConfigureAwait(false);
                    read = null;
                    eof = n == 0;
                    for (var i = 0; i < n; i++) parser.Feed(new ConsoleKeyInfo(chars[i], ConsoleKey.None, false, false, false), seconds);
                    if (opts.EnhancedKeyboard && !Reports.KeyboardEnabled && Reports.KittyKeyboardFlags != null)
                        await Control(Reports.EnableKeyboard(), token);
                }
                parser.Expire(eof ? double.PositiveInfinity : seconds);
                while (parser.TryRead(out var item)) events.Add(item);
                var current = Interlocked.Read(ref viewport);
                if (current != size || events.Count > 0 || stage.NeedsRedraw || stage.Animating && pacer.IsDue(seconds) || stage.NextWake <= now)
                {
                    size = current;
                    var canvas = stage.RenderAt((int)(size >> 32), (int)size, now, events);
                    var memory = Writer.RenderMemory(canvas);
                    if (!memory.IsEmpty)
                    {
                        await output.WriteAsync(memory, token).ConfigureAwait(false);
                        await output.FlushAsync(token).ConfigureAwait(false);
                    }
                    pacer.Presented(clock.Elapsed.TotalSeconds);
                }
                if (eof || stage.QuitRequested) break;
                read ??= reader.ReadAsync(chars.AsMemory(), token).AsTask();
                if (!read.IsCompleted) await Task.WhenAny(read, Task.Delay(pacer.PollDelay(clock.Elapsed.TotalSeconds, stage.Animating), token)).ConfigureAwait(false);
            }
            return 0;
        }
        finally
        {
            await lifetime.CancelAsync();
            if (read != null)
            {
                // Observe completion without waiting indefinitely for a caller-owned
                // transport that ignores cancellation of an outstanding read.
                _ = read.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
                    TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            }
            try
            {
                var teardown = Reports.RestoreKeyboard() + (AlternateScreen ? TerminalSession.InputOff + TerminalSession.LeaveScreen : "");
                if (teardown.Length > 0)
                {
                    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await Control(teardown, deadline.Token).ConfigureAwait(false);
                }
            }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException) { }
            finally
            {
                if (!leaveOpen)
                {
                    await input.DisposeAsync().ConfigureAwait(false);
                    if (input != output) await output.DisposeAsync().ConfigureAwait(false);
                }
            }
        }
    }
}

/// <summary>A connected, application-provided duplex terminal channel. Forward peer size notifications to Resize.</summary>
public sealed class RemoteDriver(Stream channel, int columns, int rows, bool leaveOpen = true, ColorMode colors = ColorMode.TrueColor)
    : StreamDriver(channel, channel, columns, rows, leaveOpen, colors);
