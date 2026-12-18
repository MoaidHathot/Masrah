using System.Text.Json;

namespace Masrah.Testing;

public sealed partial class StageTest
{
    private sealed record Snapshot(int Width, int Height, Cell[] Cells);
    public void ExpectIdle()
    {
        _ = Canvas;
        Render();
        if (Stage.Animating || Stage.NeedsRedraw || Stats.BytesWritten != 0)
            throw new InvalidOperationException($"Frame not idle: animated={Stage.Animating}, invalidated={Stage.NeedsRedraw}, {Stats.BytesWritten} bytes.");
    }
    public void ExpectChangedCellsBelow(int threshold)
    {
        _ = Canvas;
        if (Stats.ChangedCells >= threshold) throw new InvalidOperationException($"Changed {Stats.ChangedCells} cells; expected fewer than {threshold}.");
    }
    public void ExpectNoOverflow()
    {
        var canvas = Canvas;
        for (var i = 0; i < Stage.Input.ControlCount; i++)
        {
            var control = Stage.Input.Inspect(i);
            if (control.Area.Intersect(canvas.Bounds) != control.Area)
                throw new InvalidOperationException($"{control.Id} extends outside the viewport: {control.Area}.");
        }
        for (var i = 0; i < canvas.Cells.Length; i++)
        {
            if (!canvas.Cells[i].IsContinuation) continue;
            var previous = i == 0 ? default : canvas.Cells[i - 1];
            var glyph = previous.Cluster ?? previous.Glyph.ToString();
            if (i % width == 0 || previous.IsContinuation || (canvas.WidthPolicy?.Invoke(glyph) ?? DisplayText.GraphemeWidth(glyph)) != 2)
                throw new InvalidOperationException($"Orphaned continuation at {i % width},{i / width}.");
        }
    }
    public void ExpectNoOverlappingControls()
    {
        var hits = Canvas.Hotspots;
        for (var i = 0; i < hits.Count; i++)
            for (var j = 0; j < i; j++)
                if (hits[i].Id != hits[j].Id && !hits[i].Area.Intersect(hits[j].Area).IsEmpty)
                    throw new InvalidOperationException($"{hits[i].Id} overlaps {hits[j].Id}.");
    }

    /// <summary>Exact cell comparison, including style and link metadata. Write baselines only with update:true.
    /// Native images are flattened to portable cells. Differences produce a PNG in the baseline directory.</summary>
    public void ExpectSnapshot(string path, bool update = false)
    {
        var actual = new Canvas(width, height) { Ascii = Canvas.Ascii };
        actual.Blit(Canvas);
        var snapshot = new Snapshot(width, height, actual.Cells);
        if (update)
        {
            using var file = File.Create(path);
            JsonSerializer.Serialize(file, snapshot);
            return;
        }
        using var input = File.OpenRead(path);
        var expected = JsonSerializer.Deserialize<Snapshot>(input) ?? throw new InvalidDataException("Missing snapshot.");
        if (expected.Width != width || expected.Height != height || expected.Cells.Length != actual.Cells.Length)
            throw new InvalidOperationException($"Snapshot size: expected {expected.Width}x{expected.Height}, received {width}x{height}.");
        if (expected.Cells.AsSpan().SequenceEqual(actual.Cells)) return;
        // Three bands per cell: old background, new background, change marker.
        var rgb = new byte[width * height * 9];
        var changed = 0;
        var first = -1;
        for (var i = 0; i < expected.Cells.Length; i++)
        {
            var a = expected.Cells[i];
            var b = actual.Cells[i];
            var delta = a != b;
            if (delta && changed++ == 0) first = i;
            var pixel = (i / width * width * 3 + i % width) * 3;
            Put(pixel, a.Glyph == ' ' ? a.Background : a.Foreground);
            Put(pixel + width * 3, b.Glyph == ' ' ? b.Background : b.Foreground);
            Put(pixel + width * 6, delta ? Rgb.Hex(0xff2866) : b.Background);
        }
        using (var file = File.Create(path + ".diff.png")) Png.Write(file, new RgbImage(width, height * 3, rgb));
        throw new InvalidOperationException($"Snapshot mismatch at {first % width},{first / width} ({changed} cells). See {path}.diff.png");

        void Put(int p, Rgb color) => (rgb[p], rgb[p + 1], rgb[p + 2]) = (color.R, color.G, color.B);
    }
}
