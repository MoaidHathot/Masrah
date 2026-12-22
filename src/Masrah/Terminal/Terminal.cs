using System.Diagnostics;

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
    private DisplayOptions options;
    private readonly TerminalReports reports = new();
    private readonly Stream output;
    private bool probe;
    private (int Width, int Height) lastSize;
    private (int Width, int Height) physical;
    private int revision = -1;

    public TerminalCapabilities Capabilities { get; private set; }
    public AnsiWriter Writer { get; }
    public TerminalInput Input { get; }
    public (int Width, int Height) Size => lastSize;
    public ImageProtocol? ActiveImageProtocol { get; private set; }
    public bool NativeImages => ActiveImageProtocol.HasValue;
    public TerminalReports Reports => reports;
    public TerminalGeometry Geometry => reports.Geometry(physical.Width, physical.Height, options);
    public (int Width, int Height) PhysicalSize => physical;

    private Terminal(TerminalSession session, DisplayOptions options, TerminalCapabilities capabilities)
    {
        this.session = session;
        this.options = options;
        Capabilities = capabilities;
        Writer = new AnsiWriter(capabilities.Colors, capabilities.Hyperlinks, capabilities.SynchronizedUpdates)
        { Protocol = NativeImageProtocol.Select(options, Environment.GetEnvironmentVariable) };
        Input = new TerminalInput(reports) { ExtendedReports = options.ExtendedReports || options.EnhancedKeyboard, CoalescePointer = options.CoalescePointer };
        Writer.AllowScrollRegions = options.ScrollRegions;
        output = Console.OpenStandardOutput();
        probe = ShouldProbe(options, capabilities);
    }

    private static bool ShouldProbe(DisplayOptions display, TerminalCapabilities caps) =>
        caps.Colors != ColorMode.None && !caps.Ascii && display.Image != "blocks" &&
        (display.Image != "auto" || display.AutomaticImages != ImageProtocols.None);

    public static Terminal Open(DisplayOptions? options = null) => TryOpen(options)
        ?? throw new InvalidOperationException("Interactive ANSI input and output are required. Use Stage.RenderAt for snapshots.");

    public static Terminal? TryOpen(DisplayOptions? options = null)
    {
        options ??= new DisplayOptions(NoMouse: true);
        if (options.Viewport == null || options.CellSize is { IsValid: false } || options.Fps is < 1 or > 240)
            throw new ArgumentOutOfRangeException(nameof(options));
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

    /// <summary>Apply display settings between frames on the owner loop. The caller owns pacing.
    /// Returns true when a fresh canvas should be drawn. Keyboard negotiation is session-scoped.</summary>
    public bool Reconfigure(DisplayOptions value, double now)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentNullException.ThrowIfNull(value);
        if (value == options) return false;
        if (value.Plain || value.CellSize is { IsValid: false } || value.Viewport is null || value.Fps is < 1 or > 240 ||
            value.EnhancedKeyboard != options.EnhancedKeyboard || value.ExtendedReports != options.ExtendedReports)
            throw new ArgumentException("Invalid live display settings or changed session mode.", nameof(value));
        if (value == options with { Fps = value.Fps })
        {
            options = value;
            return false;
        }
        var caps = TerminalCapabilities.Detect(value);
        if (!caps.Interactive) throw new InvalidOperationException("Interactive terminal no longer available.");
        if (value.NoMouse != options.NoMouse)
            Console.Write(value.NoMouse ? "\x1b[?1006l\x1b[?1003l\x1b[?1000l" : TerminalSession.InputOn);
        var wasProbing = probe;
        Input.CoalescePointer = value.CoalescePointer;
        Writer.AllowScrollRegions = value.ScrollRegions;
        probe = ShouldProbe(value, caps);
        var query = probe && (!wasProbing || options.Image != value.Image || options.CellSize != value.CellSize ||
            options.AutomaticImages != value.AutomaticImages);
        options = value;
        Capabilities = caps;
        Writer.Configure(caps, NativeImageProtocol.Select(value, Environment.GetEnvironmentVariable));
        revision = -1;
        Refresh(now, query);
        return true;
    }

    /// <summary>Pump input on the owner thread. Returns true for a resize or new capability report.</summary>
    public bool Poll(double now)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        Input.Pump(now);
        return Refresh(now, lastSize.Width == 0);
    }

    private bool Refresh(double now, bool query)
    {
        // CSI 14 t measures the entire window, including the auto-wrap guard column
        // and cells beyond the application's configured allocation budget.
        var next = TerminalSession.PhysicalSize();
        var size = options.Viewport.Measure(next.Width, next.Height);
        var resized = size != lastSize || next != physical;
        physical = next;
        if (lastSize.Width == 0 && options.ProbeTextSizing && !options.Ascii && size.Width >= 6 && size.Height >= 2)
        {
            reports.TextSizing = new();
            Console.Write(TextSizingProbe.Query);
        }
        if (query && Input.ExtendedReports)
        {
            Input.ExpectReports(now + .35);
            Console.Write(TerminalReports.CapabilityQuery);
            if (options.ExtendedReports && probe && NativeImageProtocol.ProbeKitty(options, Environment.GetEnvironmentVariable))
                Console.Write(TerminalReports.GraphicsQuery);
        }
        if ((resized || query) && probe)
        {
            Input.ExpectReports(now + 0.35);
            reports.ExpectSizeReply();
            Console.Write(query ? TerminalReports.Query : TerminalReports.SizeQuery);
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
        ActiveImageProtocol = NativeImageProtocol.Resolve(options, Capabilities, reports, Environment.GetEnvironmentVariable);
        if (ActiveImageProtocol is { } protocol) Writer.Protocol = protocol;
        return true;
    }

    public RenderStats Present(Canvas canvas) => PresentTimed(canvas, Stopwatch.GetTimestamp()).Output;

    /// <summary>For custom owner loops: pass Stopwatch.GetTimestamp() from just before drawing
    /// to include drawing, encoding and synchronous output in the next quality observation.</summary>
    public FrameTiming PresentTimed(Canvas canvas, long startedAt)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var encoding = Stopwatch.GetTimestamp();
        var update = Writer.RenderUtf8(canvas);
        if (Writer.EmittedNativeImage) session.RestoreSixelMode = Writer.RestoreSixelMode;
        var writing = Stopwatch.GetTimestamp();
        if (!update.IsEmpty) output.Write(update);
        var done = Stopwatch.GetTimestamp();
        return new(Stopwatch.GetElapsedTime(startedAt, encoding), Stopwatch.GetElapsedTime(encoding, writing),
            Stopwatch.GetElapsedTime(writing, done), Writer.Stats);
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
