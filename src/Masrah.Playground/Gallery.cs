using Masrah.Examples;

namespace Masrah.Playground;

public sealed class Gallery(bool film = false, Patchwork? review = null)
{
    private sealed record Exhibit(string Key, string Name, Func<Scene> Get, Action<Stage> Register)
    {
        public Scene Scene => Get();
    }
    private static Exhibit Show<T>(string key, string name, Func<T> create) where T : Scene
    {
        T? scene = null;
        T Get() => scene ??= create();
        return new(key, name, Get, stage => stage.RegisterScene<T>(Get));
    }
    private readonly Exhibit[] exhibits =
    [
        Show("soundings", "Soundings", () => new Soundings(film: film)),
        Show("train", "Midnight Express", () => new City(film)),
        Show("particles", "Firefly Garden", () => new Particles()),
        Show("plasma", "Chromatic Tide", () => new Plasma()),
        Show("aquarium", "Blue Lagoon", () => new Aquarium()),
        Show("solar-system", "Orbital Atlas", () => new SolarSystem()),
        Show("raytracing", "Glasshouse", () => new Raytracing()),
        Show("dashboard", "Mission Control", () => new Dashboard()),
        Show("widgets", "Box Office", () => new Controls()),
        Show("images", "Travel Journal", () => new Images()),
        Show("transitions", "Encores", () => new Encores()),
        Show("forms", "Reel Club", () => new ScreeningRoom()),
        Show("station", "King Street", () => new Station()),
        Show("acre", "Lanterns of Acre", () => new Acre()),
        Show("prism", "Prism Relay", () => new PrismRelay(film: film)),
        Show("workshop", "Prism Workshop", () => new PrismWorkshop()),
        Show("doctor", "Terminal Diagnostics", () => new Doctor()),
        Show("studio", "Masrah Studio", () => new MasrahStudio()),
        Show("flight", "Flight Deck", () => new FlightDeck()),
        Show("observatory", "Observatory", () => new Observatory()),
        Show("afterglow", "Afterglow", () => new Afterglow()),
        Show("switchyard", "Switchyard", () => new Switchyard()),
        Show("workbench", "Workbench", () => new Workbench()),
        Show("city", "Circuit City", () => new CircuitCity()),
        Show("archive", "The Archive", () => new Archive()),
        Show("backstage", "Backstage", () => new Backstage()),
        Show("lumina", "Lumina", () => new Lumina()),
        Show("atelier", "Nightfall Atelier", () => new Atelier()),
        Show("skyport", "Skyport", () => new Skyport()),
        Show("patchwork", "Patchwork", () => review ?? new Patchwork()),
        Show("turntable", "Turntable", () => new Turntable()),
        Show("markdown", "Folio", () => new Folio()),
        Show("desk", "Field Desk", () => new FieldDesk())
    ];
    private Stage stage = null!;
    private int current;
    private int selection;
    private bool menu;
    private bool source;
    private bool detailBar;
    private int top;
    private int left;
    private string[] lines = [];
    private int sourceWidth;
    private bool pausedBefore;
    private bool inspectedBefore;
    private bool statsBefore;

    public string List() => string.Join(Environment.NewLine, exhibits.Select(e => $"{e.Key,-16} {e.Name}"));

    public Stage Create(Options options)
    {
        current = Array.FindIndex(exhibits, e => e.Key == options.Demo);
        if (current < 0) throw new ArgumentException("Unknown scene. Use --list.");
        if (exhibits[current].Scene is Folio folio)
        {
            if (options.DocumentPath != null) folio.Load(options.DocumentPath, options.ReplayPath == null && options.RecordPath == null && !options.Snapshot);
            folio.Configure(options.ReadingWidth, options.ImageRows);
        }
        if (exhibits[current].Scene is Soundings bay)
            bay.Configure(options.View, options.Night, options.Serial, options.Rain);
        if (exhibits[current].Scene is Acre acre) acre.Configure(options.AcreView, options.Night, options.Serial);
        if (exhibits[current].Scene is PrismRelay relay && options.Level is int level) relay.Load(level);
        if (exhibits[current].Scene is MasrahStudio studio) studio.PreviewSequence = options.Frames > 1 || options.Output != null;
        if (exhibits[current].Scene is Turntable viewer && options.MeshPath != null) viewer.Load(options.MeshPath, options.MeshBuffer);
        stage = Stage.Create().WithThemes(Themes.Aurora, Themes.Synthwave, Themes.Ember, Themes.Glacier)
            .WithDisplay(options.Display with { ProbeTextSizing = options.Demo is "markdown" or "doctor", CoalescePointer = options.Demo is "markdown" or "desk" }).WithAdaptiveQuality(q => q.Level = options.Detail)
            .EnableDiagnostics().Intercept(Handle).Overlay(Overlay);
        foreach (var exhibit in exhibits) exhibit.Register(stage);
        Activate();
        if (options.Duration is { } seconds) stage.WithDuration(TimeSpan.FromSeconds(seconds));
        stage.Diagnostics.XRay = options.XRay;
        if (options.Code) OpenSource();
        return stage;
    }

    private void Visit(int index)
    {
        if (menu) CloseMenu();
        current = (index + exhibits.Length) % exhibits.Length;
        source = false;
        stage.Speed = 1;
        Activate(Transitions.Wipe(450.Milliseconds()));
    }

    private void Activate(Transition? transition = null)
    {
        stage.Quality.Suspended = detailBar = false;
        stage.NavigateTo(exhibits[current].Scene.GetType(), transition);
    }

    private void CloseMenu()
    {
        menu = false;
        stage.Quality.Suspended = false;
        stage.Paused = pausedBefore;
        stage.Diagnostics.ShowStats = statsBefore;
        stage.Diagnostics.XRay = inspectedBefore;
    }

    private void OpenSource()
    {
        var name = exhibits[current].Scene.GetType().Name;
        var assembly = typeof(Gallery).Assembly;
        var prefix = $"Source.{name}.";
        const string shared = "Source.Shared.";
        var illustrated = exhibits[current].Scene is Soundings or Acre;
        var files = assembly.GetManifestResourceNames().Where(n => n.EndsWith(".cs", StringComparison.Ordinal) &&
                (n.StartsWith(prefix, StringComparison.Ordinal) || illustrated && n.StartsWith(shared, StringComparison.Ordinal)
                    || n == "Source.Showroom.cs" && exhibits[current].Scene is Lumina or Atelier or Skyport or MasrahStudio or Turntable))
            .OrderByDescending(n => n.EndsWith($".{name}.cs", StringComparison.Ordinal)).ThenBy(n => n, StringComparer.Ordinal).ToArray();
        if (files.Length == 0) throw new InvalidOperationException($"Missing embedded source: {name}");
        var sourceLines = new List<string>();
        foreach (var file in files)
        {
            using var reader = new StreamReader(assembly.GetManifestResourceStream(file)!);
            var start = file == "Source.Showroom.cs" ? "Source.".Length : file.StartsWith(shared, StringComparison.Ordinal) ? shared.Length : prefix.Length;
            if (files.Length > 1) sourceLines.Add("// " + file[start..]);
            sourceLines.AddRange(reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n'));
        }
        lines = sourceLines.ToArray();
        sourceWidth = lines.Max(l => l.Length);
        source = true;
        left = top = 0;
    }

    private bool Handle(InputEvent input)
    {
        if (!menu && !source && exhibits[current].Scene is Folio active && active.HandleModal(input)) return true;
        if (input is KeyInput { Control: true, Key: ConsoleKey.C }) return false;
        if (menu)
        {
            if (input is KeyInput k)
            {
                switch (k.Key)
                {
                    case ConsoleKey.F1 or ConsoleKey.Escape: CloseMenu(); break;
                    case ConsoleKey.DownArrow or ConsoleKey.Tab: selection = (selection + 1) % exhibits.Length; break;
                    case ConsoleKey.UpArrow: selection = (selection + exhibits.Length - 1) % exhibits.Length; break;
                    case ConsoleKey.Enter: Visit(selection); break;
                    case ConsoleKey.Q: stage.Quit(); break;
                }
            }
            return true;
        }
        if (input is not KeyInput key) return source;
        if (!source && key.Key == ConsoleKey.Escape && exhibits[current].Scene is Folio folio && folio.Close()) return true;
        if (detailBar)
        {
            switch (key.Key)
            {
                case ConsoleKey.Escape or ConsoleKey.Enter or ConsoleKey.F9: detailBar = false; break;
                case ConsoleKey.LeftArrow: stage.Quality.Step(-1); break;
                case ConsoleKey.RightArrow: stage.Quality.Step(1); break;
                case ConsoleKey.Q: stage.Quit(); break;
                default: stage.Quality.Handle(key); break;
            }
            return true;
        }
        var soundings = exhibits[current].Scene as Soundings;
        var acre = exhibits[current].Scene as Acre;
        if (!source && (soundings?.Capturing == true || acre?.Capturing == true) && key.Key is not (ConsoleKey.F1 or ConsoleKey.F2)) return false;
        var interactive = exhibits[current].Scene is Controls or ScreeningRoom or Station or PrismWorkshop or MasrahStudio or Workbench or CircuitCity or Archive or Lumina or Atelier or Skyport or Patchwork or Turntable or Folio or FieldDesk;
        if (key.Key == ConsoleKey.F1 || key.Char == '?' && !interactive)
        {
            menu = stage.Quality.Suspended = true; selection = current; pausedBefore = stage.Paused; stage.Paused = true;
            inspectedBefore = stage.Diagnostics.XRay;
            statsBefore = stage.Diagnostics.ShowStats;
            stage.Diagnostics.XRay = stage.Diagnostics.ShowStats = false;
            return true;
        }
        if (key.Key == ConsoleKey.F2 || key.Char is 'c' or 'C' && !interactive && soundings is null && acre is null)
        {
            if (source) source = false; else OpenSource();
            return true;
        }
        if (source)
        {
            switch (key.Key)
            {
                case ConsoleKey.Escape: source = false; break;
                case ConsoleKey.Q: stage.Quit(); break;
                case ConsoleKey.PageUp: top -= 10; break;
                case ConsoleKey.PageDown: top += 10; break;
                case ConsoleKey.UpArrow: top--; break;
                case ConsoleKey.DownArrow: top++; break;
                case ConsoleKey.LeftArrow: left -= 8; break;
                case ConsoleKey.RightArrow: left += 8; break;
                case ConsoleKey.Home: top = left = 0; break;
            }
            return true;
        }
        if (!film && key is { Key: ConsoleKey.F9, Control: false, Alt: false } && stage.Quality.HasArtwork)
        {
            detailBar = true;
            return true;
        }
        if (interactive) return false;
        if (key.Char is '[' or ']') { Visit(current + (key.Char == '[' ? -1 : 1)); return true; }
        if (soundings is not null) return soundings.Handle(input);
        if (acre is not null) return acre.Handle(input);
        if (exhibits[current].Scene is PrismRelay relay) return relay.Intercept(input);
        if (exhibits[current].Scene is City) return false;
        if (stage.Quality.HasArtwork && stage.Quality.Handle(key, plusMinus: exhibits[current].Scene is not Observatory)) return true;
        switch (key.Key)
        {
            case ConsoleKey.Q: stage.Quit(); return true;
            case ConsoleKey.Spacebar: stage.Paused = !stage.Paused; return true;
            case ConsoleKey.T: stage.NextTheme(); return true;
        }
        return false;
    }

    private void Overlay(Frame f)
    {
        if (film) return;
        var c = f.Canvas;
        var theme = f.Theme;
        if (menu || source) c.Hotspots.Clear();
        if (menu)
        {
            c.FlattenImages();
            c.Dim(c.Bounds, 0.65);
            var box = c.Bounds.Center(55, exhibits.Length + 8);
            var content = f.Panel(box, " MASRAH / GALLERY ", true);
            c.Text(content.X, content.Y, "Choose a scene", theme.Accent, CellStyle.Bold);
            var n = Math.Max(1, content.Height - 4);
            var first = Math.Max(0, selection - n + 1);
            for (var i = first; i < Math.Min(exhibits.Length, first + n); i++)
            {
                var row = content.Y + 2 + i - first;
                var selected = i == selection;
                var bg = selected ? theme.Primary : theme.Panel;
                c.Fill(content.X, row, content.Width, 1, bg);
                c.Text(content.X, row, $" {i + 1:00}   {exhibits[i].Name,-20} {exhibits[i].Key}", selected ? theme.Background : theme.Text,
                    selected ? CellStyle.Bold : CellStyle.None, content.Width, bg);
            }
            f.Text(content.Row(content.Height - 1), "Up/Down select    Enter run    Esc back", theme.Muted);
            return;
        }
        if (source)
        {
            var w = c.Width < 95 ? c.Width : Math.Min(100, c.Width * 3 / 5);
            // Keep the original camera and sample grid. Crop just the visible
            // columns before the opaque panel occludes the right-hand side.
            var (picture, panel) = c.Bounds.SplitLeft(c.Width - w);
            c.FinishArtwork(picture);
            var body = f.Panel(panel, $" {exhibits[current].Scene.GetType().Name}.cs ", true);
            top = Math.Clamp(top, 0, Math.Max(0, lines.Length - body.Height + 1));
            left = Math.Clamp(left, 0, Math.Max(0, sourceWidth - body.Width + 6));
            for (var i = 0; i < body.Height - 1 && i + top < lines.Length; i++)
            {
                var line = lines[i + top];
                var color = line.TrimStart().StartsWith("//", StringComparison.Ordinal) ? theme.Primary : theme.Text;
                c.Text(body.X, body.Y + i, $"{i + top + 1,3}", theme.Muted);
                c.Text(body.X + 5, body.Y + i, line[Math.Min(left, line.Length)..], color, maxWidth: body.Width - 5);
            }
            f.Text(body.Row(body.Height - 1), "Arrows / PgUp / PgDn   Esc close source", theme.Accent);
            return;
        }
        if (detailBar)
        {
            c.Fill(c.Bounds.Row(0), theme.Panel);
            var fps = f.Quality.FramesPerSecond;
            var meter = fps > 0 ? $"  {fps} FPS" : "";
            var hint = c.Width >= 92 ? "  -/+ lower/raise   A auto   H HD/cells   Enter close" : "  -/+  A auto  Esc";
            var message = c.Width >= 58 ? $" F9 DETAIL   {f.Quality.Label()}{meter}{hint}"
                : $" {f.Quality.Label(12)}  -/+  A auto  Esc";
            f.Text(c.Bounds.Row(0), message, theme.Primary, CellStyle.Bold);
            return;
        }
        if (c.Width > 75 && c.Height > 10 && exhibits[current].Scene is not Patchwork)
        {
            bool native = exhibits[current].Scene is Soundings && f.Quality.Level > Quality.Cells;
            var hint = native ? " F1 gallery  F2 source " : f.Quality.HasArtwork
                ? " F1 gallery  F2 source  F9 detail " : $" {current + 1:00}/{exhibits.Length}   F1 gallery   F2 source ";
            var row = native ? c.Height - 1 : exhibits[current].Scene is ScreeningRoom && c.Height < 39 ? c.Height - 2 : 1;
            if (f.Quality.HasArtwork && exhibits[current].Scene is not (Soundings or Acre or City) && c.Width >= 110)
            {
                string status = f.Quality.Label();
                if (f.Quality.FramesPerSecond > 0) status += $"  {f.Quality.FramesPerSecond,3} FPS";
                int start = c.Width - hint.Length - status.Length - 4;
                if (c.Row(row).Slice(start, status.Length + 2).IndexOfAnyExcept(new Cell(' ', default, theme.Background)) < 0
                    || f.Quality.Level > Quality.Cells && c.Images.Exists(image => image.Contains(start, row)))
                    hint += $" {status} ";
            }
            c.Text(c.Width - hint.Length - 2, row, hint, theme.Primary, background: theme.Background);
        }
    }
}
