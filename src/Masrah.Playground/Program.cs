using System.Globalization;
using Masrah;
using Masrah.Examples;
using Masrah.Playground;

try
{
    var cli = Options.Parse(args);
    if (cli.Help) { Console.WriteLine(Options.HelpText); return 0; }
    var gallery = new Gallery(cli.Film);
    if (cli.List) { Console.WriteLine(gallery.List()); return 0; }
    var stage = gallery.Create(cli);
    var caps = TerminalCapabilities.Detect(cli.Display);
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
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    Console.Error.WriteLine("Try masrah --help");
    return 2;
}

namespace Masrah.Playground
{
    public sealed record Options
    {
        public string Demo { get; private set; } = "soundings";
        public Shot View { get; private set; } = Shot.Tour;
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
        public int Width { get; private set; } = 120;
        public int Height { get; private set; } = 40;
        public double Time { get; private set; } = 0;
        public double? Duration { get; private set; }

        public const string HelpText = """
            MASRAH / terminal gallery

            masrah [scene] [options]           Default scene: soundings
            --list                             List all scenes
            --show-code                        Open the embedded C# source
            --xray                             Inspect changes and UTF-8 bytes
            --film                             Scripted, 20-second Soundings or train showcase
            --view tour|flight|waterline|dive   Soundings camera
            --night  --rain  --serial          Soundings lighting, weather and ordered shader
            --snapshot --width 120 --height 40 --time 0.5
            --frames N                         Export N frames, separated by form feed
            --color auto|truecolor|256|16|none   --image auto|sixel|blocks
            --ascii  --no-motion  --no-mouse   --duration seconds  --fps 1..120 (default: 60)

            [ / ] browse  F1 gallery  F2 source  X x-ray  F stats  Space pause
            Soundings: 1/2/3 camera  T tour  R rain  N aurora  G guide  C commands  S pulse  P shader
            Train: T theme  R rain  N sunrise  +/- speed     Q / Esc quit
            """;

        public static Options Parse(string[] args)
        {
            var cli = new Options();
            var hasScene = false;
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
                    case "--film": cli.Film = true; break;
                    case "--view": cli.View = Enum.Parse<Shot>(Choice("tour", "flight", "waterline", "dive"), true); break;
                    case "--night": cli.Night = true; break;
                    case "--rain": cli.Rain = true; break;
                    case "--serial": cli.Serial = true; break;
                    case "--snapshot": cli.Snapshot = true; break;
                    case "--frames": cli.Frames = Count(1, 3600); cli.Snapshot = true; break;
                    case "--xray": cli.XRay = true; break;
                    case "--show-code": cli.Code = true; break;
                    case "--time": cli.Time = Seconds(0); break;
                    case "--duration": cli.Duration = Seconds(0.1); break;
                    case "--width": cli.Width = Count(10, 400); break;
                    case "--height": cli.Height = Count(4, 160); break;
                    case "--color": cli.Display = cli.Display with { Color = Choice("auto", "truecolor", "256", "16", "none") }; break;
                    case "--image": cli.Display = cli.Display with { Image = Choice("auto", "sixel", "blocks") }; break;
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
            if (cli.Demo != "soundings" && (cli.Night || cli.Rain || cli.Serial || cli.View != Shot.Tour))
                throw new ArgumentException("--night, --rain, --serial and --view are for Soundings.");
            if (cli.Film && cli.Demo is not ("train" or "soundings")) throw new ArgumentException("--film is for Soundings or train.");
            if (cli.Film && cli.View != Shot.Tour) throw new ArgumentException("--film uses the full tour.");
            if (cli.Film) cli.Duration ??= 20;
            return cli;
        }
    }
}
