namespace Masrah;

/// <summary>Evidence is session-local. A capability report alone never establishes that
/// a user saw correct pixels or that the host forwards a particular key.</summary>
public sealed class Compatibility
{
    public readonly record struct Result(string Feature, string Value, CapabilitySource Source, bool? Verified);
    private readonly Dictionary<string, bool> checks = new(StringComparer.OrdinalIgnoreCase);
    public void Verify(string feature, bool works) => checks[feature] = works;
    public void Observe(InputEvent input)
    {
        if (input is MouseInput mouse)
        {
            Verify("Mouse", true);
            if (mouse.IsWheel && mouse.Modifiers != 0) Verify("Modified wheel", true);
        }
        if (input is KeyInput { Key: ConsoleKey.V, Control: true, Alt: false }) Verify("Ctrl+V", true);
        if (input is KeyInput { Enhanced: true }) Verify("Keyboard", true);
        if (input is PasteInput) Verify("Paste", true);
    }
    public IEnumerable<Result> Inspect(Frame f)
    {
        var r = f.Reports;
        Result Row(string feature, string value, CapabilitySource source) =>
            new(feature, value, source, checks.TryGetValue(feature, out var verified) ? verified : null);
        yield return Row("Color", f.Capabilities.Colors.ToString(), CapabilitySource.Inferred);
        yield return Row("Geometry", FormattableString.Invariant($"{f.Geometry.Width:0.###} × {f.Geometry.Height:0.###}"), f.Display.CellSize.HasValue ? CapabilitySource.Configured : r?.PixelsFresh == true ? CapabilitySource.Reported : CapabilitySource.Unknown);
        yield return Row("Graphics", f.NativeProtocol?.ToString() ?? "blocks", r?.ImageSource(f.Display, f.NativeProtocol) ?? CapabilitySource.Unknown);
        yield return Row("Sixel", r?.Sixel == true ? "yes" : "not advertised", r?.DeviceAttributesReceived == true ? CapabilitySource.Reported : CapabilitySource.Unknown);
        yield return Row("Kitty", r?.KittyGraphics?.ToString() ?? "?", r?.KittyGraphics != null ? CapabilitySource.Reported : CapabilitySource.Unknown);
        yield return Row("Text sizing", r?.TextSizing?.Scale?.ToString() ?? "?", r?.TextSizing?.Scale != null ? CapabilitySource.Reported : CapabilitySource.Unknown);
        yield return Row("Keyboard", r?.KeyboardEnabled == true ? "extended" : "classic", r?.KeyboardSource ?? CapabilitySource.Unknown);
        yield return Row("Mouse", f.Display.NoMouse ? "released" : "captured", CapabilitySource.Configured);
        yield return Row("Modified wheel", "Ctrl+wheel", CapabilitySource.Unknown);
        yield return Row("Ctrl+V", "try shortcut", CapabilitySource.Unknown);
        yield return Row("Paste", "try text", CapabilitySource.Unknown);
        yield return Row("Links", f.Capabilities.Hyperlinks.ToString(), CapabilitySource.Inferred);
        yield return Row("Width", "A界B🙂C", CapabilitySource.Unknown);
    }
}
