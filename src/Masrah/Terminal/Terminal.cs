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
    private TerminalSession session;
    private readonly DisplayOptions options;
    private readonly TerminalReports reports = new();
    private readonly Stream output;
    private readonly bool probe;
    private (int Width, int Height) lastSize;
    private int revision = -1;

    public TerminalCapabilities Capabilities { get; private set; }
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
        Input = new TerminalInput(reports) { ExtendedReports = options.ExtendedReports || options.EnhancedKeyboard };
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
        Terminal? terminal = null;
        try
        {
            if (!TerminalSession.TryOpen(true, !options.NoMouse, out session))
            {
                Volatile.Write(ref leased, 0);
                return null;
            }
            terminal = new Terminal(session, options, capabilities);
            terminal.Poll(0);
            return terminal;
        }
        catch
        {
            if (terminal != null) terminal.Dispose();
            else
            {
                try { session?.Dispose(); }
                finally { Release(); }
            }
            throw;
        }
    }

    /// <summary>Pump input on the owner thread. Returns true for a resize or new capability report.</summary>
    public bool Poll(double now)
    {
        Input.Pump(now);
        var size = TerminalSession.Size();
        var resized = size != lastSize;
        if (lastSize.Width == 0 && Input.ExtendedReports)
        {
            Input.ExpectReports(now + .35);
            Console.Write(TerminalReports.CapabilityQuery);
            if (options.ExtendedReports && probe && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("TMUX"))
                && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("STY"))) Console.Write(TerminalReports.GraphicsQuery);
        }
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
        // Respect an explicit negative report. Only toggle a mode that is reset
        // and changeable; never reset a synchronized update owned by an outer host.
        if (reports.Mode(2026) is { } sync)
        {
            Writer.SynchronizedUpdates = sync == 2;
            if (Capabilities.SynchronizedUpdates != Writer.SynchronizedUpdates)
                Capabilities = Capabilities with { SynchronizedUpdates = Writer.SynchronizedUpdates };
        }
        if (options.EnhancedKeyboard && !reports.KeyboardEnabled && reports.KittyKeyboardFlags.HasValue)
            Console.Write(reports.EnableKeyboard());
        if (options.Image == "auto" && reports.KittyGraphics is bool supported)
        {
            if (supported) Writer.Protocol = ImageProtocol.Kitty;
            else if (Writer.Protocol == ImageProtocol.Kitty) Writer.Protocol = ImageProtocol.Sixel;
        }
        return true;
    }

    public RenderStats Present(Canvas canvas)
    {
        var update = Writer.RenderUtf8(canvas);
        if (Writer.EmittedNativeImage) session.RestoreSixelMode = Writer.RestoreSixelMode;
        if (!update.IsEmpty) output.Write(update);
        return Writer.Stats;
    }

    /// <summary>Temporarily restore the shell while running an external interaction on the owner loop.</summary>
    public void Suspend(Action whileSuspended)
    {
        ArgumentNullException.ThrowIfNull(whileSuspended);
        ObjectDisposedException.ThrowIf(disposed, this);
        try { if (reports.KeyboardEnabled) Console.Write(reports.RestoreKeyboard()); }
        finally { session.Dispose(); }
        try { whileSuspended(); }
        finally
        {
            if (!disposed)
            {
                if (!TerminalSession.TryOpen(true, !options.NoMouse, out session)) throw new IOException("Could not resume terminal session.");
                lastSize = default; revision = -1; Writer.Invalidate();
                Poll(0);
            }
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try
        {
            try { if (reports.KeyboardEnabled) Console.Write(reports.RestoreKeyboard()); }
            finally { try { output.Dispose(); } finally { session.Dispose(); } }
        }
        finally { Volatile.Write(ref leased, 0); }
    }
}
