namespace Masrah.Creative;

/// <summary>Slides use the regular widget/input pipeline, including keyboard, links and image fallback.</summary>
public sealed class Presentation : Scene
{
    private sealed record SlideInfo(Action<Frame, Rect> Draw, string Notes, TimeSpan? Duration);
    private readonly List<SlideInfo> slides = [];
    private Canvas? last, incoming;
    private bool changed = true, transition;
    private double since;
    public int Index { get; private set; }
    public bool ShowNotes { get; set; }
    public Transition? Effect { get; set; } = Transitions.Crossfade(350.Milliseconds());
    public static Presentation Create() => new();
    public Presentation Slide(Action<Frame, Rect> draw, string notes = "", TimeSpan? duration = null)
    {
        if (duration <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        slides.Add(new(draw, notes, duration));
        return this;
    }
    public Presentation Title(string text, string notes = "", TimeSpan? duration = null)
    {
        var title = BigText.Create(text).Gradient(Rgb.Cyan, Rgb.Purple);
        return Slide((f, body) => f.Widget(title, body.Center(title.Width, title.Height)), notes, duration);
    }
    public Presentation Markdown(string source, string notes = "", TimeSpan? duration = null)
    {
        var view = new MarkdownView("slide-" + slides.Count, source);
        return Slide((f, body) => f.Widget(view, body), notes, duration);
    }
    public Presentation Code(string source, Func<string, Rgb>? lineColor = null, string notes = "")
    {
        var lines = source.ReplaceLineEndings("\n").Split('\n');
        return Slide((f, body) =>
        {
            for (var i = 0; i < Math.Min(lines.Length, body.Height); i++)
            {
                var line = lines[i];
                f.Text(body.Row(i), line, lineColor?.Invoke(line) ?? (line.TrimStart().StartsWith("//", StringComparison.Ordinal) ? f.Theme.Muted : f.Theme.Primary));
            }
        }, notes);
    }
    public Presentation Image(RgbImage image, string notes = "") => Slide((f, body) => f.Image(body, image), notes);
    public Task<int> RunAsync(CancellationToken token = default) => Stage.Create().WithMouse().AddScene(this).RunAsync(token);
    public void Go(int index)
    {
        if ((uint)index >= slides.Count || Index == index) return;
        Index = index;
        changed = true;
        Stage?.Invalidate();
    }
    public override void OnKey(KeyInput key)
    {
        switch (key.Key)
        {
            case ConsoleKey.RightArrow or ConsoleKey.PageDown or ConsoleKey.Spacebar: Go(Index + 1); break;
            case ConsoleKey.LeftArrow or ConsoleKey.PageUp: Go(Index - 1); break;
            case ConsoleKey.Home: Go(0); break;
            case ConsoleKey.End: Go(slides.Count - 1); break;
            case ConsoleKey.N: ShowNotes = !ShowNotes; break;
        }
    }
    public override void Draw(Frame f)
    {
        if (slides.Count == 0) throw new InvalidOperationException("Add at least one slide.");
        if (changed)
        {
            since = f.Seconds;
            changed = false;
            transition = last != null;
        }
        if (f.Resized) { last = incoming = null; transition = false; }
        var slide = slides[Index];
        var body = f.Bounds.Inset(2, 1);
        slide.Draw(f, body.Row(0, Math.Max(0, body.Height - (ShowNotes ? 2 : 0))));
        if (ShowNotes) f.Text(body.Row(body.Height - 1), slide.Notes, f.Theme.Accent);
        f.Text(f.Bounds.Row(f.Bounds.Height - 1), $" {Index + 1}/{slides.Count}    Left/Right slide    N notes", f.Theme.Muted);
        var elapsed = f.Seconds - since;
        if (slide.Duration is { } time && Index + 1 < slides.Count)
        {
            if (elapsed >= time.TotalSeconds) Go(Index + 1);
            else if (!f.Paused) f.RedrawAfter(TimeSpan.FromSeconds((time.TotalSeconds - elapsed) / Stage.Speed));
        }
        if (Effect is not { } effect || f.Snapshot || f.ReducedMotion || effect.Duration <= TimeSpan.Zero) { transition = false; return; }
        last ??= new Canvas(f.Bounds.Width, f.Bounds.Height) { Ascii = f.Canvas.Ascii };
        if (transition && elapsed < effect.Duration.TotalSeconds)
        {
            incoming ??= new Canvas(last.Width, last.Height) { Ascii = last.Ascii };
            f.Canvas.FlattenImages();
            incoming.Clear(f.Theme.Background);
            incoming.Blit(f.Canvas);
            effect.Compose(f.Canvas, last, incoming, elapsed / effect.Duration.TotalSeconds, f.Theme, f.Seconds);
            f.RequestNextFrame();
        }
        else
        {
            transition = false;
            last.Clear(f.Theme.Background);
            last.Blit(f.Canvas);
        }
    }
}
