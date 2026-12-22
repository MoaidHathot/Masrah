using System.Globalization;
using Masrah;
using Masrah.Examples;
using Masrah.Playground;
using Masrah.Testing;

try
{
    if (Console.IsOutputRedirected) Console.OutputEncoding = new System.Text.UTF8Encoding(false);
    var cli = Options.Parse(args);
    if (cli.Help) { Console.WriteLine(Options.HelpText); return 0; }
    var review = cli.Repository != null && !cli.List ? await Patchwork.OpenAsync(new GitRepository(cli.Repository)) : null;
    var gallery = new Gallery(cli.Film, review);
    if (cli.List) { Console.WriteLine(gallery.List()); return 0; }
    var stage = gallery.Create(cli);
    await using var inspection = cli.DevTools != null ? Inspection.Share(stage, cli.DevTools) : null;
    var caps = TerminalCapabilities.Detect(cli.Display);
    if (cli.Inspect) stage.Diagnostics.Inspecting = true;
    if (cli.ReplayPath != null)
    {
        using var source = File.OpenRead(cli.ReplayPath);
        var replay = Replay.Load(source);
        var test = StageTest.Create(stage);
        replay.Play(test);
        Console.WriteLine(test.Text);
        return 0;
    }
    if (cli.Output != null) { Exporter.Write(stage, cli); return 0; }
    if (cli.Tree)
    {
        stage.WithSemantics().RenderAt(cli.Width, cli.Height, TimeSpan.FromSeconds(cli.Time), snapshot: true);
        stage.Input.Semantics!.Validate();
        Console.Write(stage.Input.Semantics.Outline());
        return 0;
    }
    if (cli.Linear)
    {
        var canvas = stage.WithSemantics().RenderAt(cli.Width, cli.Height, TimeSpan.FromSeconds(cli.Time), snapshot: true);
        var text = string.Join(Environment.NewLine, stage.Input.Semantics!.Announcements());
        Console.WriteLine(text.Length == 0 ? canvas.ToPlainText() : text);
        return 0;
    }
    if (cli.InlineRows > 0) return await stage.RunInlineAsync(cli.InlineRows);
    if (cli.RecordPath != null)
    {
        if (!caps.Interactive || cli.Snapshot) throw new ArgumentException("Recording requires a live interactive terminal.");
        var save = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows()) save.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        using var target = new FileStream(cli.RecordPath, save);
        var recorder = new Replay { RedactText = !cli.RecordText };
        stage.Observer = recorder;
        var code = await stage.RunAsync();
        recorder.Save(target);
        return code;
    }
    if (cli.Snapshot || cli.Frames > 1 || !caps.Interactive)
    {
        Console.OutputEncoding = new System.Text.UTF8Encoding(false);
        var writer = new AnsiWriter(caps.Colors);
        for (var i = 0; i < cli.Frames; i++)
        {
            var time = TimeSpan.FromSeconds(cli.Time + (double)i / cli.Display.Fps);
            var frame = stage.RenderAt(cli.Width, cli.Height, time, snapshot: cli.Frames == 1);
            if (i != 0) Console.Write('\f');
            Console.Write(writer.Snapshot(frame));
        }
        return 0;
    }
    return await stage.RunAsync();
}
catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or System.ComponentModel.Win32Exception or FormatException or NotSupportedException or OverflowException)
{
    Console.Error.WriteLine(DisplayText.Sanitize(e.Message));
    Console.Error.WriteLine("Try masrah --help");
    return 2;
}

namespace Masrah.Playground
{
    public sealed record Options
    {
        public string? Repository { get; private set; }
        public string? MeshPath { get; private set; }
        public string? DocumentPath { get; private set; }
        public int? ReadingWidth { get; private set; }
        public int? ImageRows { get; private set; }
        public string? MeshBuffer { get; private set; }
        public bool Tree { get; private set; }
        public string Demo { get; private set; } = "soundings";
        public Shot View { get; private set; } = Shot.Tour;
        public Quality Detail { get; private set; }
        public AcreStop AcreView { get; private set; } = AcreStop.Tour;
        public int? Level { get; private set; }
        public bool Night { get; private set; }
        public bool Rain { get; private set; }
        public bool Serial { get; private set; }
        public DisplayOptions Display { get; private set; } = new(NoMouse: false);
        public bool Help { get; private set; }
        public bool List { get; private set; }
        public bool Film { get; private set; }
        public bool Snapshot { get; private set; }
        public int Frames { get; private set; } = 1;
        public bool Code { get; private set; }
        public bool XRay { get; private set; }
        public bool Inspect { get; private set; }
        public bool Linear { get; private set; }
        public int InlineRows { get; private set; }
        public string? Output { get; private set; }
        public string? RecordPath { get; private set; }
        public string? DevTools { get; private set; }
        public bool RecordText { get; private set; }
        public string? ReplayPath { get; private set; }
        public int Width { get; private set; } = 120;
        public int Height { get; private set; } = 40;
        public double Time { get; private set; } = 0;
        public double? Duration { get; private set; }

        public const string HelpText = """
            MASRAH / terminal gallery

            masrah [scene] [options]           Default scene: soundings
            --list                             List all scenes
            lumina / atelier / skyport         Commands / controls / responsive workspaces
            studio                             Motion editor: H guide, F3 commands, F6 file
            patchwork [--repo directory]       Git review desk (sample history by default)
            turntable [--mesh file]            Inspect .obj, .stl or .gltf with --buffer file.bin
            markdown [--document file.md]      Folio: / find, V source, i edit, v images, w width
            desk                               Field Desk: F3 logbook, F4 diff, F5 chat, F6 notebook, F7 editor
              --reading-width N --image-rows N   Page cap (0 full), image height (0 automatic)
            --tree                             Dump a semantic frame with roles, bounds and states
            --show-code                        Open the embedded C# source
            --xray                             Inspect changes and UTF-8 bytes
            --inspect                          F12 layout, input and timing inspector
            --devtools name                    Share live frames with local masrah-devtools --attach name
            --probe --keyboard                 Extended capability queries / negotiate enhanced keys
            --linear                           Print semantic labels instead of a screen
            --inline rows                      Keyboard-only region in normal scrollback
            --export path                      New .png .gif .svg .html .cast .ansi file
                                               Studio also supports .cs and .json
            --record path / --replay path      Save input trace / reproduce final frame
            --record-text                      Include ordinary text/shortcuts in a recording
            --film                             20-second Soundings, Acre, train or Prism replay
            --level 1..8                       Starting room for prism
            --view tour|flight|waterline|dive   Soundings camera
            --detail auto|cells|low|medium|high|native   Artwork: adaptive (default) or fixed quality
            --view tour|port|khan|tunnel        Lanterns of Acre camera
            --night  --serial                  Soundings or Acre: moonlight, ordered shader
            --rain                             Soundings: Seattle rain
            --snapshot --width 120 --height 40 --time 0.5
            --frames N                         Export N frames, separated by form feed
            --color auto|truecolor|256|16|none   --image auto|sixel|kitty|iterm|blocks
            --cell-size WxH                     Cell size in pixels if the terminal cannot report it
            --ascii  --no-motion  --no-mouse   --duration seconds  --fps 1..120 (default: 60)

            [ / ] browse  F1 gallery  F2 source  F9 artwork detail  X x-ray  F stats  Space pause
            Detail bar: +/- lower/raise  A auto  H HD/cells  Enter or Esc close
            Soundings: +/- detail  A auto  H HD/cells  1/2/3 camera  T tour  R rain  N aurora
                       G guide  C commands  S pulse  P shader
            Acre: 1/2/3 view  T tour  N night  L lanterns  G postcards  C commands  P shader
            Prism: arrows/Tab select  Space/click turn  H hint  U undo  R reset  Enter next  P hold  I rules
            Train: T theme  R rain  N sunrise  +/- speed     Q / Esc quit
            """;

        public static Options Parse(string[] args)
        {
            var cli = new Options();
            var hasScene = false;
            string? view = null;
            for (var i = 0; i < args.Length; i++)
            {
                var option = args[i];
                string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"Missing value for {option}.");
                int Count(int min, int max) => int.TryParse(Value(), out var value) && value >= min && value <= max
                    ? value : throw new ArgumentException($"{option} must be {min}..{max}.");
                double Seconds(double min) => double.TryParse(Value(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                    out var value) && value >= min && value <= 86400 ? value : throw new ArgumentException($"Invalid {option}.");
                string Choice(params string[] choices)
                {
                    var value = Value().ToLowerInvariant();
                    return choices.Contains(value) ? value : throw new ArgumentException($"Invalid {option}.");
                }
                switch (option)
                {
                    case "--": break;
                    case "--help" or "-h": cli.Help = true; break;
                    case "--list": cli.List = true; break;
                    case "--repo": cli.Repository = Value(); break;
                    case "--tree": cli.Tree = true; break;
                    case "--mesh": cli.MeshPath = Value(); break;
                    case "--document": cli.DocumentPath = Value(); break;
                    case "--reading-width":
                        cli.ReadingWidth = Count(0, int.MaxValue);
                        if (cli.ReadingWidth is > 0 and < 20) throw new ArgumentException("--reading-width must be 0 or at least 20 columns.");
                        break;
                    case "--image-rows": cli.ImageRows = Count(0, 128); break;
                    case "--buffer": cli.MeshBuffer = Value(); break;
                    case "--film": cli.Film = true; break;
                    case "--level": cli.Level = Count(1, RelayBoard.LevelCount); break;
                    case "--view": view = Choice("tour", "flight", "waterline", "dive", "port", "khan", "tunnel"); break;
                    case "--detail": cli.Detail = ArtworkQuality.Parse(Value()); break;
                    case "--night": cli.Night = true; break;
                    case "--rain": cli.Rain = true; break;
                    case "--serial": cli.Serial = true; break;
                    case "--snapshot": cli.Snapshot = true; break;
                    case "--frames": cli.Frames = Count(1, 3600); cli.Snapshot = true; break;
                    case "--xray": cli.XRay = true; break;
                    case "--inspect": cli.Inspect = true; break;
                    case "--devtools": cli.DevTools = Value(); break;
                    case "--probe": cli.Display = cli.Display with { ExtendedReports = true }; break;
                    case "--keyboard": cli.Display = cli.Display with { EnhancedKeyboard = true }; break;
                    case "--inline": cli.InlineRows = Count(1, 160); break;
                    case "--linear": cli.Linear = true; break;
                    case "--export": cli.Output = Value(); break;
                    case "--record": cli.RecordPath = Value(); break;
                    case "--record-text": cli.RecordText = true; break;
                    case "--replay": cli.ReplayPath = Value(); break;
                    case "--show-code": cli.Code = true; break;
                    case "--time": cli.Time = Seconds(0); break;
                    case "--duration": cli.Duration = Seconds(0.1); break;
                    case "--width": cli.Width = Count(10, 400); break;
                    case "--height": cli.Height = Count(4, 160); break;
                    case "--color": cli.Display = cli.Display with { Color = Choice("auto", "truecolor", "256", "16", "none") }; break;
                    case "--image": cli.Display = cli.Display with { Image = Choice("auto", "sixel", "kitty", "iterm", "blocks") }; break;
                    case "--cell-size":
                        if (!CellPixels.TryParse(Value(), out var cell)) throw new ArgumentException("Invalid --cell-size. Use WxH, e.g. 9x21.");
                        cli.Display = cli.Display with { CellSize = cell };
                        break;
                    case "--fps": cli.Display = cli.Display with { Fps = Count(1, 120) }; break;
                    case "--no-mouse": cli.Display = cli.Display with { NoMouse = true }; break;
                    case "--no-motion": cli.Display = cli.Display with { NoMotion = true }; break;
                    case "--ascii": cli.Display = cli.Display with { Ascii = true }; break;
                    case "--plain": cli.Display = cli.Display with { Plain = true }; break;
                    default:
                        if (option.StartsWith('-') || hasScene) throw new ArgumentException($"Unknown option: {option}.");
                        cli.Demo = option.ToLowerInvariant();
                        hasScene = true;
                        break;
                }
            }
            if ((cli.MeshPath != null || cli.MeshBuffer != null) && (cli.Demo != "turntable" || cli.MeshPath == null)) throw new ArgumentException("Use turntable --mesh path.");
            if (cli.RecordText && cli.RecordPath == null) throw new ArgumentException("--record-text requires --record.");
            if (new[] { cli.Output != null, cli.RecordPath != null, cli.ReplayPath != null, cli.Linear, cli.Tree, cli.InlineRows != 0 }.Count(x => x) > 1 ||
                cli.Snapshot && (cli.RecordPath != null || cli.ReplayPath != null || cli.InlineRows > 0))
                throw new ArgumentException("Choose a single output mode.");
            if (cli.Demo == "doctor") cli.Display = cli.Display with { ExtendedReports = true };
            if (cli.Repository != null && cli.Demo != "patchwork") throw new ArgumentException("--repo is for Patchwork.");
            if ((cli.DocumentPath != null || cli.ReadingWidth != null || cli.ImageRows != null) && cli.Demo != "markdown")
                throw new ArgumentException("Use --document, --reading-width and --image-rows with markdown.");
            if (cli.Demo != "soundings" && cli.Rain) throw new ArgumentException("--rain is for Soundings.");
            if (cli.Demo is not ("soundings" or "acre") && (cli.Night || cli.Serial || view != null))
                throw new ArgumentException("--night, --serial and --view are for Soundings or Acre.");
            if (view != null)
            {
                if (cli.Demo == "acre" && Enum.TryParse<AcreStop>(view, true, out var stop)) cli.AcreView = stop;
                else if (cli.Demo == "soundings" && Enum.TryParse<Shot>(view, true, out var shot)) cli.View = shot;
                else throw new ArgumentException($"Unknown view '{view}' for {cli.Demo}.");
            }
            if (cli.Level.HasValue && (cli.Demo != "prism" || cli.Film))
                throw new ArgumentException("--level is for interactive prism rooms.");
            if (cli.Film && cli.Demo is not ("train" or "soundings" or "acre" or "prism")) throw new ArgumentException("--film is for Soundings, Acre, train or Prism.");
            if (cli.Film && view is not (null or "tour")) throw new ArgumentException("--film uses the full tour.");
            if (cli.Film) cli.Duration ??= 20;
            return cli;
        }
    }
}
