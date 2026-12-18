namespace Masrah;

public sealed record Theme(string Name, Rgb Background, Rgb Surface, Rgb Primary, Rgb Secondary,
    Rgb Accent, Rgb Text, Rgb Muted, Rgb Success, Rgb Warning, Rgb Danger)
{
    public Theme(string name, Rgb background, Rgb surface, Rgb primary, Rgb secondary, Rgb accent, Rgb text, Rgb muted)
        : this(name, background, surface, primary, secondary, accent, text, muted,
            Rgb.Hex(0x6BF2A8), Rgb.Hex(0xFFD36E), Rgb.Hex(0xFF6B81))
    { }

    public static IReadOnlyList<Theme> All { get; } =
    [
        new("MATINEE", Rgb.Hex(0x090B17), Rgb.Hex(0x111528), Rgb.Hex(0x5EF0E0), Rgb.Hex(0xA58BFF),
            Rgb.Hex(0xFF8FD0), Rgb.Hex(0xEEF2FF), Rgb.Hex(0x8E9BC0), Rgb.Hex(0x6BF2A8), Rgb.Hex(0xFFD36E), Rgb.Hex(0xFF6B81)),
        new("POPCORN", Rgb.Hex(0x150D0B), Rgb.Hex(0x221613), Rgb.Hex(0xFFD36E), Rgb.Hex(0xFF6B6B),
            Rgb.Hex(0xFFB38A), Rgb.Hex(0xFFF6EA), Rgb.Hex(0xC2A495), Rgb.Hex(0x9BE38F), Rgb.Hex(0xFFE08A), Rgb.Hex(0xFF5A5A)),
        new("SYNTHWAVE", Rgb.Hex(0x0E0718), Rgb.Hex(0x1A0D29), Rgb.Hex(0xFF4FD8), Rgb.Hex(0x4FC3FF),
            Rgb.Hex(0xFFA14F), Rgb.Hex(0xFCEFFF), Rgb.Hex(0xA98DC4), Rgb.Hex(0x6CF5C2), Rgb.Hex(0xFFD15C), Rgb.Hex(0xFF5C8A)),
        new("NOIR", Rgb.Hex(0x0A0C0F), Rgb.Hex(0x14181D), Rgb.Hex(0xDDE6EE), Rgb.Hex(0x6FE3C1),
            Rgb.Hex(0xF5C451), Rgb.Hex(0xF4F7FA), Rgb.Hex(0x8B98A5), Rgb.Hex(0x6FE3A1), Rgb.Hex(0xF5C451), Rgb.Hex(0xFF7A7A)),
        new("AURORA", Rgb.Hex(0x080C18), Rgb.Hex(0x0F1628), Rgb.Hex(0x69F5D6),
            Rgb.Hex(0xAC94FF), Rgb.Hex(0xF99BD0), Rgb.Hex(0xEEF3FF), Rgb.Hex(0x94A7C6)),
        new("EMBER", Rgb.Hex(0x140C15), Rgb.Hex(0x211522), Rgb.Hex(0xFFBF7B),
            Rgb.Hex(0xFF779D), Rgb.Hex(0xD5A1FF), Rgb.Hex(0xFFF3EB), Rgb.Hex(0xC0A2B6)),
        new("GLACIER", Rgb.Hex(0x07121C), Rgb.Hex(0x0C2030), Rgb.Hex(0x82DCFF),
            Rgb.Hex(0x81A7FF), Rgb.Hex(0xADFFE0), Rgb.Hex(0xEDFAFF), Rgb.Hex(0x91B6CA))
    ];

    public Rgb Panel => Rgb.Lerp(Surface, Background, 0.35);

    public static int IndexOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return 0;
        for (var i = 0; i < All.Count; i++)
            if (All[i].Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    public static Theme Blend(Theme from, Theme to, double amount) => new(to.Name,
        Rgb.Lerp(from.Background, to.Background, amount), Rgb.Lerp(from.Surface, to.Surface, amount),
        Rgb.Lerp(from.Primary, to.Primary, amount), Rgb.Lerp(from.Secondary, to.Secondary, amount),
        Rgb.Lerp(from.Accent, to.Accent, amount), Rgb.Lerp(from.Text, to.Text, amount),
        Rgb.Lerp(from.Muted, to.Muted, amount), Rgb.Lerp(from.Success, to.Success, amount),
        Rgb.Lerp(from.Warning, to.Warning, amount), Rgb.Lerp(from.Danger, to.Danger, amount));

    // A looping three-stop gradient through the palette's signature colors.
    public Rgb Spectrum(double position)
    {
        // Keep the rounding of (position % 1 + 1) % 1, including negatives,
        // without two floating-point remainder calls per sample.
        position = position - Math.Truncate(position) + 1;
        position -= Math.Floor(position);
        return position switch
        {
            < 1.0 / 3 => Rgb.Lerp(Primary, Secondary, position * 3),
            < 2.0 / 3 => Rgb.Lerp(Secondary, Accent, (position - 1.0 / 3) * 3),
            _ => Rgb.Lerp(Accent, Primary, (position - 2.0 / 3) * 3)
        };
    }
}

public static class Themes
{
    public static Theme HighContrast { get; } = new("HIGH CONTRAST", Rgb.Black, Rgb.Hex(0x171717), Rgb.Hex(0xffff00),
        Rgb.White, Rgb.Hex(0x00ffff), Rgb.White, Rgb.Hex(0xd0d0d0), Rgb.Hex(0x66ffbb), Rgb.Hex(0xffef77), Rgb.Hex(0xff91a8));
    public static Theme ColorSafe { get; } = new("COLOR SAFE", Rgb.Hex(0x06131e), Rgb.Hex(0x162c42), Rgb.Hex(0x56b4e9),
        Rgb.Hex(0xe69f00), Rgb.Hex(0xcc79a7), Rgb.White, Rgb.Hex(0xc4cddd), Rgb.Hex(0x5fdbbb), Rgb.Hex(0xf0e442), Rgb.Hex(0xff9451));
    public static Theme Matinee => Theme.All[0];
    public static Theme Popcorn => Theme.All[1];
    public static Theme Synthwave => Theme.All[2];
    public static Theme Noir => Theme.All[3];
    public static Theme Aurora => Theme.All[4];
    public static Theme Ember => Theme.All[5];
    public static Theme Glacier => Theme.All[6];
}
