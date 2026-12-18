namespace Masrah;

/// <summary>Low-level terminal driver. Dispose to restore the shell, even when a frame throws.</summary>
public sealed class Terminal : IDisposable
{
    private static int leased;
    internal static void Acquire()
    {
        if (Interlocked.Exchange(ref leased, 1) != 0) throw new InvalidOperationException("The terminal is already owned by a live session.");
    }
    internal static void Release() => Volatile.Write(ref leased, 0);
    private bool disposed;
    private readonly TerminalSession session;
    private readonly DisplayOptions options;
    private readonly TerminalReports reports = new();
    private readonly Stream output;
    private readonly bool probe;
    private (int Width, int Height) lastSize;
    private int revision = -1;

    public TerminalCapabilities Capabilities { get; }
    public AnsiWriter Writer { get; }
    public TerminalInput Input { get; }
    public (int Width, int Height) Size => lastSize;
    public bool NativeImages => probe && (Writer.Protocol != ImageProtocol.Sixel || reports.UseSixel(options, Capabilities.Ascii));
    public TerminalReports Reports => reports;

    private Terminal(TerminalSession session, DisplayOptions options, TerminalCapabilities capabilities)
    {
        this.session = session;
        this.options = options;
        Capabilities = capabilities;
        Writer = new AnsiWriter(capabilities.Colors, capabilities.Hyperlinks, capabilities.SynchronizedUpdates)
        { Protocol = NativeImageProtocol.Select(options, Environment.GetEnvironmentVariable) };
        Input = new TerminalInput(reports);
        output = Console.OpenStandardOutput();
        probe = capabilities.Colors != ColorMode.None && !capabilities.Ascii && options.Image != "blocks";
    }

    public static Terminal Open(DisplayOptions? options = null) => TryOpen(options)
        ?? throw new InvalidOperationException("Interactive ANSI input and output are required. Use Stage.RenderAt for snapshots.");

    public static Terminal? TryOpen(DisplayOptions? options = null)
    {
        options ??= new DisplayOptions(NoMouse: true);
        var capabilities = TerminalCapabilities.Detect(options);
        if (!capabilities.Interactive) return null;
        Acquire();
        TerminalSession? session = null;
        try
        {
            if (!TerminalSession.TryOpen(true, !options.NoMouse, out session))
            {
                Volatile.Write(ref leased, 0);
                return null;
            }
            var terminal = new Terminal(session, options, capabilities);
            terminal.Poll(0);
            return terminal;
        }
        catch
        {
            try { session?.Dispose(); }
            finally { Volatile.Write(ref leased, 0); }
            throw;
        }
    }

    /// <summary>Pump input on the owner thread. Returns true for a resize or new capability report.</summary>
    public bool Poll(double now)
    {
        Input.Pump(now);
        var size = TerminalSession.Size();
        var resized = size != lastSize;
        if (resized && probe)
        {
            Input.ExpectReports(now + 0.35);
            reports.ExpectSizeReply();
            Console.Write(lastSize.Width == 0 ? TerminalReports.Query : TerminalReports.SizeQuery);
        }
        lastSize = size;
        if (revision == reports.Revision) return resized;
        revision = reports.Revision;
        Writer.ImagePixels = reports.ImagePixels(options);
        Writer.SixelDisplayMode = reports.SixelDisplayMode;
        return true;
    }

    public RenderStats Present(Canvas canvas)
    {
        var update = Writer.RenderUtf8(canvas);
        if (Writer.EmittedNativeImage) session.RestoreSixelMode = Writer.RestoreSixelMode;
        if (!update.IsEmpty) output.Write(update);
        return Writer.Stats;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            try { output.Dispose(); }
            finally { session.Dispose(); }
        }
        finally { Volatile.Write(ref leased, 0); }
    }
}
