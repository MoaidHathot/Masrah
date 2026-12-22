namespace Masrah;

/// <summary>Format independent spans of console text without owning a terminal or moving its cursor.</summary>
public readonly struct AnsiText(ColorMode colors)
{
    public ColorMode Colors { get; } = colors;

    /// <summary>Use the final live settings. Non-interactive and redirected output is plain text.</summary>
    public AnsiText(TerminalCapabilities display, bool outputRedirected = false)
        : this(display.Interactive && !outputRedirected ? display.Colors : ColorMode.None) { }

    /// <summary>Sanitize text, retaining line breaks. Styled spans end with an SGR reset.
    /// In plain mode no control sequences are emitted, including for bold text.</summary>
    public string Style(string text, Rgb? foreground = null, CellStyle style = CellStyle.None, Rgb? background = null)
    {
        var clean = DisplayText.Sanitize(text, keepNewLines: true);
        if (Colors == ColorMode.None || clean.Length == 0 ||
            (foreground is null && background is null && style == CellStyle.None)) return clean;

        using var prefix = new Utf8Buffer(64, pooled: true);
        if ((style & CellStyle.Bold) != 0) prefix.Append("\x1b[1m"u8);
        if ((style & CellStyle.Dim) != 0) prefix.Append("\x1b[2m"u8);
        if ((style & CellStyle.Italic) != 0) prefix.Append("\x1b[3m"u8);
        if ((style & CellStyle.Underline) != 0) prefix.Append("\x1b[4m"u8);
        if ((style & CellStyle.Strikethrough) != 0) prefix.Append("\x1b[9m"u8);
        if ((style & CellStyle.Reverse) != 0) prefix.Append("\x1b[7m"u8);
        if (foreground is { } ink) prefix.AppendColor(Colors, ink, background: false);
        if ((style & CellStyle.DefaultBackground) != 0) prefix.Append("\x1b[49m"u8);
        else if (background is { } paper) prefix.AppendColor(Colors, paper, background: true);
        return string.Concat(prefix.ToString(), clean, "\x1b[0m");
    }
}
