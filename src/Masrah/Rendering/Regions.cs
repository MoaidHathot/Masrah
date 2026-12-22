using System.Diagnostics;

namespace Masrah;

public enum RedrawCause { Created, Resized, Theme, Revision, Damage, Reused, Explicit }
public readonly record struct RegionProfile(string Id, Rect Bounds, RedrawCause Cause, int PaintedCells, TimeSpan Duration);

public sealed partial class Spotlight
{
    private readonly List<RegionProfile> regions = [];
    public IReadOnlyList<RegionProfile> Regions => regions;
    public int PendingInput { get; internal set; }
    public long CoalescedInput { get; internal set; }
    public TransportStats Transport => Measurement?.Transport ?? default;
    public FrameTiming? PreviousPresentation { get; internal set; }
    public TimeSpan InputTime { get; internal set; }
    public TimeSpan? FirstFrame { get; internal set; }
    public TimeSpan? LastInputToPresent { get; internal set; }
    internal void Record(RegionProfile item) { if (regions.Count < 256) regions.Add(item); }
    public Section Measure(string name) => new(this, name);
    public readonly ref struct Section
    {
        private readonly Spotlight owner;
        private readonly string name;
        private readonly long start;
        internal Section(Spotlight owner, string name)
        {
            this.owner = owner; this.name = name;
            start = owner.Inspecting || owner.Profiling ? Stopwatch.GetTimestamp() : 0;
        }
        public void Dispose()
        {
            if (start != 0) owner.Record(new(name, default, RedrawCause.Explicit, 0, Stopwatch.GetElapsedTime(start)));
        }
    }
}

public sealed partial class Frame
{
    private sealed class RegionState(Canvas pixels)
    {
        public readonly Canvas Pixels = pixels;
        public long Revision;
        public Theme? Theme;
        public (TerminalGeometry Geometry, ImageProtocol? Protocol) Display;
        public Rect? Dirty;
        public bool Opaque;
    }
    private readonly Dictionary<string, RegionState> regions = new(StringComparer.Ordinal);

    /// <summary>Cache local content, not input state. A revision or theme change invalidates
    /// all rows. Paint callbacks may be skipped, so keep effects and control routing outside.</summary>
    public void Region(string id, Rect bounds, long revision, Action<Canvas, Rect> paint)
    {
        if (bounds.IsEmpty || bounds.Intersect(Canvas.Clip).IsEmpty) return;
        ArgumentException.ThrowIfNullOrEmpty(id);
        long start = Diagnostics.Inspecting || Diagnostics.Profiling ? Stopwatch.GetTimestamp() : 0;
        RedrawCause cause;
        if (!regions.TryGetValue(id, out var entry) || entry.Pixels.Width != bounds.Width || entry.Pixels.Height != bounds.Height)
        {
            cause = entry == null ? RedrawCause.Created : RedrawCause.Resized;
            entry = regions[id] = new(new(bounds.Width, bounds.Height));
        }
        else if (entry.Theme != Theme || entry.Display != (Geometry, NativeProtocol) || entry.Pixels.Ascii != Canvas.Ascii || entry.Pixels.AsciiDecorationsOnly != Canvas.AsciiDecorationsOnly ||
            entry.Pixels.Monochrome != Canvas.Monochrome || entry.Pixels.NativeImages != Canvas.NativeImages ||
            entry.Pixels.WidthPolicy != Canvas.WidthPolicy || entry.Pixels.TextTransform != Canvas.TextTransform) cause = RedrawCause.Theme;
        else if (revision != entry.Revision) cause = RedrawCause.Revision;
        else cause = entry.Dirty.HasValue ? RedrawCause.Damage : RedrawCause.Reused;
        var target = entry.Pixels;
        var damage = target.Bounds;
        if (cause != RedrawCause.Reused)
        {
            target.Ascii = Canvas.Ascii; target.AsciiDecorationsOnly = Canvas.AsciiDecorationsOnly;
            target.NativeImages = Canvas.NativeImages; target.Monochrome = Canvas.Monochrome;
            target.WidthPolicy = Canvas.WidthPolicy; target.TextTransform = Canvas.TextTransform;
            if (cause == RedrawCause.Damage && target.Images.Count == 0 && target.Hotspots.Count == 0 && target.SizedRuns.Count == 0)
            {
                // Invalidate full rows: never split a wide grapheme or leave a stale continuation.
                damage = entry.Dirty!.Value;
                target.Cells.AsSpan(damage.Y * target.Width, damage.Height * target.Width).Clear();
            }
            else target.ClearTransparent();
            target.PushClip(damage);
            entry.Dirty = null;
            try { paint(target, damage); }
            catch { regions.Remove(id); throw; }
            finally { target.PopClip(); }
            entry.Opaque = target.Images.Count == 0 && target.SizedRuns.Count == 0 && target.Hotspots.Count == 0;
            if (entry.Opaque)
                foreach (ref readonly var pixel in target.Cells.AsSpan())
                    if (pixel.Glyph == '\0') { entry.Opaque = false; break; }
            entry.Theme = Theme; entry.Revision = revision; entry.Display = (Geometry, NativeProtocol);
        }
        if (entry.Opaque && Canvas.Clip.Intersect(bounds) == bounds)
        {
            Canvas.Occlude(bounds);
            Canvas.PreparePixels(bounds);
            for (int y = 0; y < bounds.Height; y++) target.Row(y).CopyTo(Canvas.Row(y + bounds.Y)[bounds.X..]);
        }
        else Canvas.Blit(target, bounds.X, bounds.Y);
        if (start != 0) Diagnostics.Record(new(id, bounds, cause, cause == RedrawCause.Reused ? 0 : damage.Width * damage.Height, Stopwatch.GetElapsedTime(start)));
    }

    public void InvalidateRegion(string id, Rect? local = null)
    {
        if (!regions.TryGetValue(id, out var entry)) return;
        var bounds = entry.Pixels.Bounds;
        var area = local?.Intersect(bounds) ?? bounds;
        if (area.IsEmpty) return;
        int top = Math.Min(entry.Dirty?.Y ?? area.Y, area.Y), bottom = Math.Max(entry.Dirty?.Bottom ?? area.Bottom, area.Bottom);
        entry.Dirty = new(0, top, bounds.Width, bottom - top);
        Wake();
    }

    public void ReleaseRegion(string id) => regions.Remove(id);
}
