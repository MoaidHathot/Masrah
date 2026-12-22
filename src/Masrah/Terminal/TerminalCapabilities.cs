namespace Masrah;

public enum ColorMode { None, Ansi16, Ansi256, TrueColor }

public sealed record DisplayOptions(string Color = "auto", string Image = "auto", bool Ascii = false,
    bool NoMotion = false, bool Plain = false, bool NoMouse = true, CellPixels? CellSize = null, int Fps = 60)
{
    public bool ExtendedReports { get; init; }
    public bool ProbeTextSizing { get; init; }
    public bool CoalescePointer { get; init; }
    public bool ScrollRegions { get; init; }
    public bool EnhancedKeyboard { get; init; }
    /// <summary>Apply the ASCII fallback to chrome and artwork, retaining Unicode content in Text.</summary>
    public bool AsciiDecorationsOnly { get; init; }
    public ImageProtocols AutomaticImages { get; init; } = ImageProtocols.All;
    public Viewport Viewport { get; init; } = Viewport.Default;
}

public sealed record TerminalCapabilities(ColorMode Colors, bool Interactive, bool Ascii,
    bool Hyperlinks, bool ReducedMotion, bool SynchronizedUpdates = false)
{
    public static TerminalCapabilities Detect(DisplayOptions options) => Detect(options,
        Console.IsOutputRedirected, Console.IsInputRedirected, OperatingSystem.IsWindows(),
        Environment.GetEnvironmentVariable);

    public static TerminalCapabilities Detect(DisplayOptions options, bool outputRedirected,
        bool inputRedirected, bool windows, Func<string, string?> environment)
    {
        bool Set(string name) => !string.IsNullOrEmpty(environment(name));
        bool Enabled(string name) => Set(name) && environment(name) is not ("0" or "false");
        var term = environment("TERM") ?? "";
        var program = environment("TERM_PROGRAM") ?? "";
        var dumb = term.Equals("dumb", StringComparison.OrdinalIgnoreCase);
        var noColor = options.Plain || Set("NO_COLOR") || dumb || options.Color == "none";
        var knownTrueColor = windows || Set("WT_SESSION") || environment("COLORTERM") is "truecolor" or "24bit"
            || program is "iTerm.app" or "WezTerm" or "vscode" or "ghostty"
            || term.Contains("kitty", StringComparison.OrdinalIgnoreCase) || term.Contains("direct", StringComparison.OrdinalIgnoreCase);
        var colors = noColor ? ColorMode.None : options.Color switch
        {
            "truecolor" => ColorMode.TrueColor,
            "256" => ColorMode.Ansi256,
            "16" => ColorMode.Ansi16,
            _ when outputRedirected || Enabled("CI") => ColorMode.None,
            _ when knownTrueColor => ColorMode.TrueColor,
            _ when term.Contains("256color", StringComparison.OrdinalIgnoreCase) => ColorMode.Ansi256,
            _ => ColorMode.Ansi16
        };
        var hyperlinks = !outputRedirected && (Set("WT_SESSION")
            || program is "iTerm.app" or "WezTerm" or "vscode" or "ghostty"
            || term.Contains("kitty", StringComparison.OrdinalIgnoreCase)
            || term.StartsWith("foot", StringComparison.OrdinalIgnoreCase));
        var interactive = !outputRedirected && !inputRedirected && !dumb && !Enabled("CI") && !options.Plain;
        var synchronized = Set("WT_SESSION") || program is "WezTerm" or "ghostty" or "iTerm.app"
            || term.Contains("kitty", StringComparison.OrdinalIgnoreCase)
            || term.StartsWith("foot", StringComparison.OrdinalIgnoreCase);
        return new TerminalCapabilities(colors, interactive, options.Ascii || term == "linux", hyperlinks,
            options.NoMotion || Enabled("NO_MOTION") || Enabled("REDUCE_MOTION"), synchronized);
    }
}
