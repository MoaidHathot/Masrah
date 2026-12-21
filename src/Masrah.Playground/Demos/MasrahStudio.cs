using System.ComponentModel.DataAnnotations;
using System.Numerics;
using Masrah.Creative;
using Masrah.Export;
using Masrah.Imaging.Stb;
using Masrah.Workspaces;
using static Masrah.Playground.Showroom;

namespace Masrah.Playground;

/// <summary>Keyframe editor. Timeline, preview and exports all sample the same animation document.</summary>
public sealed class MasrahStudio : Scene, IControlInput
{
    private sealed class Properties
    {
        [Range(-160, 480)] public double X { get; set; }
        [Range(-180, 360)] public double Y { get; set; }
        [Range(1, 240)] public double Size { get; set; }
        [Range(-360, 360)] public double Degrees { get; set; }
        [Range(0, 1)] public double Opacity { get; set; }
        [Range(0, 3)] public double Glow { get; set; }
        public Rgb Color { get; set; }
        public bool Visible { get; set; }
        public Pose Read() => new((float)X, (float)Y, (float)Size, float.DegreesToRadians((float)Degrees), (float)Opacity, (float)Glow);
        public void Set(Pose p, AnimationLayer layer)
        {
            X = p.X; Y = p.Y; Size = p.Size; Degrees = float.RadiansToDegrees(p.Angle);
            Opacity = p.Opacity; Glow = p.Glow; Color = layer.Color; Visible = layer.Visible;
        }
    }
    private readonly Properties model = new();
    private readonly PropertyGrid inspector;
    private readonly TextField path = new();
    private readonly List<string> history = [];
    private readonly Stack<string> redo = [];
    private readonly Operation<(string File, string Json, int Tick), AnimationClip?> io = new(FileJob);
    private readonly CommandMap commands;
    private readonly CommandPalette palette;
    private AnimationClip? clip;
    private ReorderList<AnimationLayer>? layers;
    private AnimationLayer? editing;
    private Pose lastPose;
    private int lastFrame = -1;
    private double tick;
    private bool playing, pending, prompt, effect, grabbing, rename, help, snap, full;
    private float speed = 1;
    private Vector2? dragOrigin;
    private bool changedPosition;
    private Pose? copied;
    private int? moveKey;
    private int preset;
    private PixelMode mode;
    private string status = "Click an object to select it. Drag to move and auto-key. H shows the shortcuts.";
    private readonly EffectStack grade = new EffectStack().Bloom(intensity: .45f).Vignette(.28f);
    public AnimationClip Clip => clip ??= Initial();
    public int Tick => Math.Clamp((int)Math.Round(tick), 0, Clip.Frames);
    public int Selected => Math.Max(0, layers?.SelectedIndex ?? 0);
    private AnimationLayer Layer => Clip.Layers[Math.Min(Selected, Clip.Layers.Count - 1)];
    public bool Editing => prompt;
    public bool CapturesInput => prompt || help;
    public bool PreviewSequence { get; set; }

    public MasrahStudio()
    {
        inspector = PropertyGrid.For(model, "layer");
        commands = new(
            Command.Create("play", "Play / pause", Toggle).Shortcut("P"),
            Command.Create("add", "Add star", () => Add(Shape.Star)).Shortcut("A"),
            Command.Create("disc", "Add disc", () => Add(Shape.Disc)).Shortcut("D"),
            Command.Create("box", "Add rectangle", () => Add(Shape.Box)).Shortcut("B"),
            Command.Create("triangle", "Add triangle", () => Add(Shape.Triangle)).Shortcut("T"),
            Command.Create("ring", "Add ring", () => Add(Shape.Ring)).Shortcut("O"),
            Command.Create("diamond", "Add diamond", () => Add(Shape.Diamond)).Shortcut("Z"),
            Command.Create("duplicate", "Duplicate layer", Duplicate).Shortcut("Y"),
            Command.Create("rename", "Rename layer", Rename).Shortcut("R"),
            Command.Create("eye", "Hide / show layer", Visibility).Shortcut("I"),
            Command.Create("snap", "Snap to grid", () => snap = !snap).Shortcut("G"),
            Command.Create("full", "Focus preview", () => full = !full).Shortcut("F5"),
            Command.Create("curve", "Change easing", Curve).Shortcut("E"),
            Command.Create("preset", "Next starter scene", Starter).Shortcut("N"),
            Command.Create("prev", "Previous key", () => SeekKey(-1)).Shortcut("J"),
            Command.Create("next", "Next key", () => SeekKey(1)).Shortcut("L"),
            Command.Create("copy", "Copy pose", () => { copied = Layer.Sample(Tick); status = "Pose copied. W pastes it at the playhead."; }).Shortcut("C"),
            Command.Create("paste", "Paste pose", Paste).Shortcut("W").When(() => copied != null),
            Command.Create("speed", "Playback speed", () => speed = speed == 2 ? .5f : speed * 2).Shortcut("S"),
            Command.Create("guide", "Shortcuts", () => help = true).Shortcut("H"),
            Command.Create("key", "Set keyframe", Keyframe).Shortcut("K"),
            Command.Create("remove", "Remove keyframe", RemoveKey).Shortcut("Delete"),
            Command.Create("delete", "Delete layer", DeleteLayer).Shortcut("Ctrl+D"),
            Command.Create("undo", "Undo", Undo).Shortcut("Ctrl+Z"),
            Command.Create("redo", "Redo", Redo).Shortcut("Ctrl+Y"),
            Command.Create("mode", "Rendering mode", () => mode = (PixelMode)(((int)mode + 1) % Enum.GetValues<PixelMode>().Length)).Shortcut("M"),
            Command.Create("effect", "Preview grading", () => effect = !effect).Shortcut("V"),
            Command.Create("file", "Save / open / export", OpenFile).Shortcut("F6"),
            Command.Create("help", "Commands", OpenMenu).Shortcut("F3"));
        palette = commands.Palette("studio-commands");
    }
    private static AnimationClip Initial()
    {
        var project = new AnimationClip { Background = Rgb.Hex(0x1f1851), Horizon = Rgb.Hex(0xff7487) };
        project.Add("Sun", Shape.Disc, Rgb.Hex(0xffac5f)).At(0, new(104, 66, 32, Glow: .8f))
            .At(60, new(224, 95, 40, Glow: 1.4f)).At(120, new(104, 66, 32, Glow: .8f));
        project.Add("Ridgeline", Shape.Triangle, Rgb.Hex(0x7e5ebe)).At(0, new(224, 141, 100));
        project.Add("Summit", Shape.Triangle, Rgb.Hex(0x423b91)).At(0, new(128, 156, 90));
        project.Add("Foothills", Shape.Triangle, Rgb.Hex(0x124461)).At(0, new(33, 160, 81));
        project.Add("Water", Shape.Box, Rgb.Hex(0x084b72)).At(0, new(150, 337, 204, Opacity: .84f));
        project.Add("Venus", Shape.Star, Rgb.Hex(0x82f5f1)).At(0, new(170, 29, 9, Glow: .5f))
            .At(60, new(155, 40, 12, 3, Glow: 1)).At(120, new(170, 29, 9, MathF.Tau, Glow: .5f));
        return project;
    }
    public override void Enter() => Bind();
    public override void Leave() { io.Cancel(); job = null; prompt = pending = playing = help = false; palette.Close(); }
    private void Starter()
    {
        Remember();
        preset = (preset + 1) % 3;
        clip = preset == 0 ? Initial() : new AnimationClip();
        if (preset == 1)
        {
            clip.Horizon = Rgb.Hex(0x311944);
            clip.Add("Corona", Shape.Ring, Iris).At(0, new(160, 90, 48, Glow: .45f))
                .At(60, new(160, 90, 66, Glow: .2f)).At(120, new(160, 90, 48, Glow: .45f));
            clip.Add("Core", Shape.Diamond, Mint).At(0, new(160, 90, 22, Glow: .7f)).At(120, new(160, 90, 22, MathF.Tau, Glow: .7f)).Curve = KeyCurve.Linear;
            var moon = clip.Add("Satellite", Shape.Star, Gold);
            for (var i = 0; i <= 12; i++)
            {
                var (sine, cosine) = MathF.SinCos(i * MathF.Tau / 12);
                moon.At(i * 10, new(160 + cosine * 103, 90 + sine * 62, 11, i * MathF.PI / 3, Glow: 1.2f));
            }
            moon.Curve = KeyCurve.Linear;
        }
        else if (preset == 2) clip.Add("My star", Shape.Star, Rgb.Cyan).At(0, new(160, 90, 24));
        Bind();
        tick = 0; playing = false;
        status = "Starter scene loaded. Ctrl+Z restores the previous project.";
    }
    private void Duplicate()
    {
        if (Clip.Layers.Count >= 128) return;
        Remember();
        var source = Layer;
        var copy = Clip.Add(source.Name + " copy", source.Shape, source.Color);
        copy.Curve = source.Curve; copy.Image = source.Image;
        foreach (var (at, p) in source.Keys) copy.At(at, p with { X = p.X + 12, Y = p.Y + 6 });
        selectAfterDraw = Clip.Layers.Count - 1;
        playing = false;
        status = "Duplicated layer with all keyframes.";
    }
    private void Rename()
    {
        rename = prompt = true;
        playing = false;
        path.Set(Layer.Name); path.SelectAll();
    }
    private void Visibility() { Remember(); Layer.Visible = !Layer.Visible; editing = null; }
    private void Curve()
    {
        Remember(); Layer.Curve = (KeyCurve)(((int)Layer.Curve + 1) % 4);
        status = $"Easing: {Layer.Curve}  /  Applies to the selected layer.";
    }
    private void SeekKey(int direction)
    {
        playing = false;
        tick = direction < 0 ? Layer.Keys.Keys.LastOrDefault(k => k < Tick, 0) : Layer.Keys.Keys.FirstOrDefault(k => k > Tick, Clip.Frames);
    }
    private void Paste()
    {
        if (copied is not { } p) return;
        Remember(); Layer.At(Tick, p); playing = false; editing = null;
        status = $"Pasted pose at frame {Tick}.";
    }
    private void Bind(int select = 0)
    {
        layers = new("layers", Clip.Layers, x => x.Visible ? x.Name : "- " + x.Name);
        layers.Invoked += _ => playing = false;
        layers.Reordering += (_, _) => Remember();
        selectAfterDraw = Math.Clamp(select, 0, Clip.Layers.Count - 1);
        editing = null;
    }
    private int? selectAfterDraw;
    private void OpenMenu() => palette.Open();
    private void Toggle()
    {
        if (Stage.Paused) { status = "Reduced motion: use arrows or drag the playhead."; return; }
        playing = !playing;
    }
    private void OpenFile()
    {
        if (io.IsRunning) return;
        rename = false;
        playing = false;
        prompt = true;
        path.Set("animation.json");
        path.SelectAll();
    }
    private void Remember()
    {
        var previous = Clip.Save();
        if (history.Count == 0 || history[^1] != previous) history.Add(previous);
        while (history.Count > 1 && (history.Count > 24 || history.Sum(x => (long)x.Length) > 8000000)) history.RemoveAt(0);
        redo.Clear();
    }
    private void Undo()
    {
        if (history.Count == 0) return;
        redo.Push(Clip.Save());
        clip = AnimationClip.Load(history[^1]);
        history.RemoveAt(history.Count - 1);
        Bind(Selected);
        playing = false;
    }
    private void Redo()
    {
        if (!redo.TryPop(out var next)) return;
        history.Add(Clip.Save());
        clip = AnimationClip.Load(next);
        Bind(Selected);
    }
    private void Add(Shape shape)
    {
        if (Clip.Layers.Count >= 128) return;
        Remember();
        Clip.Add($"{shape} {Clip.Layers.Count + 1}", shape, Rgb.Cyan).At(Tick, new(160, 90, 20, Glow: .4f));
        selectAfterDraw = Clip.Layers.Count - 1;
        playing = false;
        status = "Layer added. Drag it to set its position.";
    }
    private void DeleteLayer()
    {
        if (Clip.Layers.Count == 1) return;
        Remember();
        Clip.Layers.Remove(Layer);
        Bind(Selected);
    }
    private void Keyframe()
    {
        Remember();
        playing = false;
        Layer.At(Tick, Layer.Sample(Tick));
        status = $"Keyframe set at {Tick}";
    }
    private void RemoveKey() { Remember(); Layer.Keys.Remove(Tick); editing = null; }
    public override void OnKey(KeyInput key)
    {
        if (key.Shift && key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.UpArrow or ConsoleKey.DownArrow)
        {
            Remember(); playing = false;
            var pose = Layer.Sample(Tick);
            var step = snap ? 10 : 1;
            var dx = key.Key == ConsoleKey.LeftArrow ? -step : key.Key == ConsoleKey.RightArrow ? step : 0;
            var dy = key.Key == ConsoleKey.UpArrow ? -step : key.Key == ConsoleKey.DownArrow ? step : 0;
            Layer.At(Tick, pose with { X = pose.X + dx, Y = pose.Y + dy });
            editing = null;
            return;
        }
        if (key.Key is ConsoleKey.LeftArrow or ConsoleKey.RightArrow or ConsoleKey.Home or ConsoleKey.End)
        {
            playing = false;
            tick = key.Key switch { ConsoleKey.Home => 0, ConsoleKey.End => Clip.Frames, _ => Math.Clamp(Tick + (key.Key == ConsoleKey.LeftArrow ? -1 : 1), 0, Clip.Frames) };
        }
    }
    public bool Handle(InputEvent input, ControlContext context)
    {
        if (help)
        {
            if (input is KeyInput { Key: ConsoleKey.H or ConsoleKey.Escape or ConsoleKey.Enter } or MouseInput { Kind: MouseKind.Press }) help = false;
            return true;
        }
        if (!prompt) return false;
        if (input is KeyInput { Key: ConsoleKey.Escape }) prompt = false;
        else if (input is KeyInput { Key: ConsoleKey.Enter } && rename)
        {
            if (!string.IsNullOrWhiteSpace(path.Text))
            {
                Remember(); Layer.Name = DisplayText.Truncate(path.Text.Trim(), 32); status = "Layer renamed.";
            }
            prompt = false;
        }
        else if (input is KeyInput { Key: ConsoleKey.Enter }) { prompt = false; pending = path.Text.Length > 0; }
        else if (input is KeyInput or PasteInput) ((IControlInput)path).Handle(input, context);
        return true;
    }
    private static Task<AnimationClip?> FileJob((string File, string Json, int Tick) request, IProgress<double> progress, CancellationToken token) =>
        Task.Run<AnimationClip?>(() =>
        {
            var (file, json, frameIndex) = request;
            var doc = AnimationClip.Load(json);
            var ext = Path.GetExtension(file).ToLowerInvariant();
            if (File.Exists(file))
            {
                if (new FileInfo(file).Length > 16000000) throw new IOException("Import exceeds 16 MB.");
                if (ext == ".json")
                {
                    var imported = AnimationClip.Load(File.ReadAllText(file));
                    if (imported.Layers.Count == 0) throw new IOException("A Studio project needs at least one layer.");
                    return imported;
                }
                if (ext is not (".jpg" or ".jpeg" or ".png" or ".gif")) throw new IOException("Choose a new output path.");
                var image = StbImage.TryDecode(File.ReadAllBytes(file)) ?? throw new IOException("Could not decode image.");
                if (doc.Layers.Count >= 128) throw new IOException("Too many layers.");
                doc.Add(Path.GetFileName(file), Shape.Photo, Rgb.White).At(0, new(160, 90, 60)).Image = image.Resize(320, 180);
                return doc;
            }
            if (ext is not (".json" or ".cs" or ".gif" or ".png")) throw new IOException("Use .json, .cs, .png or .gif for output.");
            using var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write);
            if (ext == ".png")
            {
                var surface = new PixelSurface(480, 135);
                doc.Paint(new Drawing2D(surface), frameIndex);
                Png.Write(stream, surface.Raster());
            }
            else if (ext == ".gif")
            {
                using var gif = new GifWriter(stream, 320, 180);
                var surface = new PixelSurface(160, 45);
                var drawing = new Drawing2D(surface);
                for (var i = 0; i < doc.Frames; i++)
                {
                    token.ThrowIfCancellationRequested();
                    doc.Paint(drawing, i);
                    gif.Write(surface.Raster(), TimeSpan.FromSeconds(1d / doc.Fps));
                    progress.Report((double)(i + 1) / doc.Frames);
                }
            }
            else { using var text = new StreamWriter(stream); text.Write(ext == ".cs" ? doc.GenerateCSharp() : json); }
            return null;
        }, token);

    private Task? job;
    private void FileDialog(Frame f)
    {
        if (pending)
        {
            pending = false;
            if (!Stage.Live) { status = "File operations require a live session."; return; }
            job = io.Start((path.Text, Clip.Save(), Tick), f);
        }
        if (job != null)
        {
            if (io.IsRunning) status = $"Processing {io.Progress ?? 0:P0}";
            else
            {
                job = null;
                if (io.Error != null) status = io.Error.Message;
                else if (io.Result is { Layers.Count: > 0 } result)
                { Remember(); clip = result; Bind(result.Layers.Count - 1); tick = 0; status = "Project loaded."; }
                else status = "Wrote " + path.Text;
                f.Wake();
            }
        }
        if (help)
        {
            var guide = f.Bounds.Center(73, 16);
            f.Input.Register("studio-help", guide, this);
            f.Canvas.Dim(f.Bounds, .72);
            var helpBox = Card(f, guide, "QUICK START    /    H or Esc closes", Mint);
            string[] tips = ["1   Click an object or select it in Layers.","2   Scrub to a new frame. Drag the object to set a key.","3   Press P to play. E changes how the keys blend.",
                "", "A star   B box   D disc   T triangle   O ring   Z diamond", "Y duplicate    R rename    I visibility    Ctrl+D delete layer",
                "K key   Delete remove key   C copy pose   W paste   J / L seek", "G snap 10px    Shift+arrows nudge    S speed    F5 preview",
                "Drag a diamond on the timeline to retime a key.","N starter scene    Ctrl+Z undo    Ctrl+Y redo", "F6 open, save or export PNG, GIF, JSON, C#", "F3 searches every command. Tab moves between panels."];
            for (var i = 0; i < tips.Length; i++) f.Text(helpBox.Row(i), tips[i], i < 3 ? Gold : Rgb.White);
            return;
        }
        if (!prompt) return;
        var box = f.Bounds.Center(76, 9);
        f.Input.Register("path", box, this);
        f.Canvas.Dim(f.Bounds, .66);
        var area = f.Panel(box, rename ? " RENAME / Enter accept   Esc cancel " : " FILE / Enter accept   Esc cancel ");
        f.Text(area, rename ? "New layer name" : "Existing: open JSON or import a photo. New: .json .cs .gif .png");
        var start = path.FirstVisible(area.Width);
        f.Canvas.Fill(area.Row(2), path.SelectionLength > 0 ? Iris : Ink);
        f.Text(area.Row(2), path.Text[start..], path.SelectionLength > 0 ? Ink : Mint);
        if (path.SelectionLength == 0) f.Canvas.SetBackground(area.X + DisplayText.Width(path.Text[start..path.Cursor]), area.Y + 2, Gold);
        f.Text(area.Row(4), rename ? "Enter confirms. Undo with Ctrl+Z." : "GIF = animation     PNG = frame     C# = code     JSON = project", Muted);
    }

    private void Tools(Frame f, Rect strip)
    {
        var x = strip.X;
        void Tool(string id, string title, Rgb ink, bool active = false)
        {
            var width = title.Length + 2;
            if (x + width > strip.Right) return;
            var command = commands[id];
            var key = "tool-" + id;
            if (Chip(f, new(x, strip.Y, width, 1), key, title, ink, active, command.CanExecute))
            {
                f.Input.Focus("preview");
                command.TryExecute();
                f.Wake();
            }
            f.Tooltip(key, command.Label + "   " + command.Gesture);
            x += width + 1;
        }
        Tool("play", playing ? "P Pause" : "P Play", Mint, playing);
        Tool("key", "K Key", Gold);
        Tool("add", "+ Star", Iris);
        Tool("file", "F6 File", Ice);
        Tool("guide", "H Help", Mint);
        Tool("undo", "Undo", Muted);
        Tool("redo", "Redo", Muted);
        Tool("snap", "G Snap", Gold, snap);
        Tool("full", "F5 Focus", Iris, full);
        Tool("help", "F3 Commands", Mint);
        Tool("preset", "N Scenes", Rose);
    }
    private void DrawLayers(Frame f, Rect left)
    {
        var panel = Card(f, left, "LAYERS", Iris);
        var footer = panel.Height >= 14 ? 7 : 0;
        f.Widget(layers!, panel.Row(0, panel.Height - footer));
        if (footer == 0) return;
        var y = panel.Height - footer;
        foreach (var id in new[] { "duplicate", "rename", "eye", "delete" })
        {
            var command = commands[id];
            var label = id switch { "duplicate" => "Y  Duplicate", "rename" => "R  Rename", "eye" => "I  Visibility", _ => "Ctrl+D  Delete" };
            if (Chip(f, panel.Row(++y), "edit-" + id, label, id == "delete" ? Rose : Ice))
            { f.Input.Focus("preview"); command.TryExecute(); f.Wake(); }
        }
        f.Text(panel.Row(y + 2), "Drag to reorder", Muted);
    }
    private void Manipulate(Frame f, Rect area, Drawing2D graphics)
    {
        var drag = f.Input.Drag("preview");
        if (drag.Pressed)
        {
            dragOrigin = null;
            changedPosition = false;
            playing = false;
            var point = graphics.FromCell(drag.StartX - area.X, drag.StartY - area.Y);
            for (var i = Clip.Layers.Count - 1; i >= 0; i--)
            {
                var item = Clip.Layers[i];
                if (!item.Contains(point, tick)) continue;
                layers!.SelectedIndex = i;
                var pose = item.Sample(tick);
                dragOrigin = new Vector2(pose.X, pose.Y) - point;
                status = $"Selected {item.Name}. Shift+arrows nudge   Y duplicate   R rename   G snap.";
                f.Wake();
                break;
            }
        }
        if (dragOrigin is not { } offset || !(drag.Dragging || drag.Released)) return;
        if (drag.X != drag.StartX || drag.Y != drag.StartY || changedPosition)
        {
            if (!changedPosition) Remember();
            changedPosition = true;
            var at = graphics.FromCell(drag.X - area.X, drag.Y - area.Y) + offset;
            if (snap) at = new Vector2(MathF.Round(at.X / 10), MathF.Round(at.Y / 10)) * 10;
            at = Vector2.Clamp(at, new(-160, -180), new(480, 360));
            Layer.At(Tick, Layer.Sample(tick) with { X = at.X, Y = at.Y });
            status = $"Auto-key   {Layer.Name}   X {at.X:F0}   Y {at.Y:F0}    /    frame {Tick}";
            editing = null;
        }
        if (drag.Released) dragOrigin = null;
    }
    private void Timeline(Frame f)
    {
        var timeline = f.Bounds.Row(f.Bounds.Height - 7, 3).Inset(2, 0);
        var scrub = f.Draggable("timeline", timeline);
        int At(int n) => timeline.X + n * (timeline.Width - 1) / Clip.Frames;
        if (scrub.Pressed)
        {
            moveKey = null;
            if (scrub.StartY == timeline.Y + 1)
                foreach (var key in Layer.Keys.Keys) if (At(key) == scrub.StartX) { moveKey = key; break; }
        }
        if (scrub.Dragging || scrub.Released)
        {
            playing = false;
            var target = (int)Math.Round(Math.Clamp((double)(scrub.X - timeline.X) / (timeline.Width - 1), 0, 1) * Clip.Frames);
            if (moveKey is int original && scrub.StartX == scrub.X) target = original;
            if (target != tick) { tick = target; f.Wake(); }
            if (scrub.Released && moveKey is int from && from != target)
            {
                if (Layer.Keys.ContainsKey(target)) status = "A key already exists there. Choose another frame.";
                else if (Layer.Keys.TryGetValue(from, out var pose))
                {
                    Remember(); Layer.Keys.Remove(from); Layer.At(target, pose); editing = null; f.Wake();
                    status = $"Keyframe moved from {from} to {target}.";
                }
            }
        }
        f.Text(timeline, $"{(playing ? "PLAY" : "HOLD")}   {Tick:D3}/{Clip.Frames}   {Layer.Name}   {Layer.Curve}   {speed:0.0}x   {mode}   {Clip.Fps} FPS", Gold, CellStyle.Bold);
        var c = f.Canvas;
        c.HorizontalLine(timeline.X, timeline.Y + 1, timeline.Width, Line);
        c.HorizontalLine(timeline.X, timeline.Y + 1, At(Tick) - timeline.X, Iris, c.Ascii ? '=' : '━');
        for (var i = 0; i <= 10; i++) c.Set(At(Clip.Frames * i / 10), timeline.Y + 1, '|', Muted);
        foreach (var key in Layer.Keys.Keys) c.Set(At(key), timeline.Y + 1, c.Ascii ? '*' : '◆', key == Tick ? Gold : Mint);
        c.Set(At(Tick), timeline.Y + 2, '^', Gold);
    }
    public override void Draw(Frame f)
    {
        f.UseCommands(commands);
        var c = f.Canvas;
        var t = f.Theme;
        Head(f, "MASRAH STUDIO", "MOTION EDITOR   /   AUTO-KEY", Iris);
        if (c.Width < 40 || c.Height < 16) { f.Text(f.Bounds.Row(2), "Resize to 40 x 16"); return; }
        if (f.Snapshot || PreviewSequence) tick = f.Seconds * Clip.Fps % Clip.Frames;
        else if (playing && !f.Paused) { tick = (tick + f.Delta.TotalSeconds * Clip.Fps * speed) % Clip.Frames; f.RequestNextFrame("Timeline"); }
        var work = f.Bounds.Row(4, c.Height - 12);
        var (left, rest) = work.SplitLeft(c.Width >= 70 && !full ? 21 : 0);
        var (preview, side) = rest.SplitLeft(rest.Width >= 72 && !full ? rest.Width - 32 : rest.Width);
        f.Draggable("preview", preview);
        if (f.Input.Activated("preview") && !f.Input.Drag("preview").Pressed) Toggle();
        Tools(f, f.Bounds.Row(2).Inset(1, 0));
        if (!left.IsEmpty) DrawLayers(f, left);
        if (selectAfterDraw is int selected)
        {
            if (layers!.Count != Clip.Layers.Count) layers.Refresh();
            layers.SelectedIndex = selected;
            selectAfterDraw = null;
            f.Wake();
        }
        var area = Card(f, preview, "PREVIEW", Mint);
        var art = f.Artwork(area, level: mode == PixelMode.Quadrants ? null : Quality.Cells, fallback: mode, still: !playing && !grabbing);
        var surface = art.Surface;
        var graphics = new Drawing2D(art);
        graphics.ViewBox(0, 0, 320, 180);
        Manipulate(f, area, graphics);
        var layer = Layer;
        var pose = layer.Sample(tick);
        if (editing != layer || lastFrame != Tick || playing)
        {
            editing = layer; lastFrame = Tick;
            model.Set(pose, layer);
            lastPose = model.Read();
        }
        else if (lastPose != model.Read() || model.Color != layer.Color || model.Visible != layer.Visible)
        {
            if (!grabbing) Remember();
            lastPose = model.Read();
            layer.At(Tick, lastPose);
            layer.Color = model.Color;
            layer.Visible = model.Visible;
        }
        grabbing = f.Input.PointerOwner != null;
        Clip.Paint(graphics, tick);
        if (effect) grade.Apply(surface);
        art.Present();
        if (!playing && !full && layer.Visible)
        {
            var mid = graphics.ToPixel(new(pose.X, pose.Y));
            var edge = graphics.ToPixel(new(pose.X + pose.Size, pose.Y + pose.Size)) - mid;
            for (var sign = -1; sign <= 1; sign += 2)
            {
                var at = mid + sign * edge;
                var x = area.X + (int)MathF.Floor(at.X / art.Samples.Width);
                var y = area.Y + (int)MathF.Floor(at.Y / art.Samples.Height);
                if (area.Contains(x, y)) c.Set(x, y, sign < 0 ? '[' : ']', Mint, Ink);
            }
        }
        if (!side.IsEmpty)
        {
            var pane = Card(f, side, "INSPECTOR", Ice);
            f.Text(pane, layer.Name, Rgb.White, CellStyle.Bold);
            f.Widget(inspector, pane.Below(2));
            if (pane.Height >= 19)
            {
                if (Chip(f, pane.Row(15), "blend", $"E  Easing: {layer.Curve}", Iris)) { Curve(); f.Wake(); }
                f.Text(pane.Row(17), "Drag keys to change timing", Muted);
                f.Text(pane.Row(18), "C copy pose   W paste", Muted);
            }
        }
        Timeline(f);
        Status(f, status, " Arrows scrub   J/L keys   E ease   S speed   M mode   V grade   Ctrl+Z/Y undo/redo   H help");
        FileDialog(f);
        f.Center(palette);
    }
}
