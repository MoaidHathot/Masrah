using Masrah;
using Masrah.Examples;
using System.Text;

try
{
    var directory = Environment.CurrentDirectory;
    var demo = false;
    var ascii = false;
    var limit = 150;
    var snapshot = Console.IsOutputRedirected;
    for (var i = 0; i < args.Length; i++)
    {
        switch (args[i])
        {
            case "--demo": demo = true; break;
            case "--repo" when i + 1 < args.Length: directory = args[++i]; break;
            case "--limit" when i + 1 < args.Length: limit = int.Parse(args[++i]); break;
            case "--ascii": ascii = true; break;
            case "--snapshot": snapshot = true; break;
            case "--help" or "-h":
                Console.WriteLine("Patchwork   [--repo directory] [--limit 1..1000] [--demo] [--ascii] [--snapshot]\nPress ? for keys. Reads committed Git history only.");
                return 0;
            default: throw new ArgumentException($"Unexpected option: {args[i]}");
        }
    }
    var app = demo ? new Patchwork() : await Patchwork.OpenAsync(new GitRepository(directory, limit));
    var stage = Stage.Create().WithDisplay(new(Ascii: ascii, NoMouse: false)).WithMotion(MotionPolicy.InteractionOnly)
        .EnableDiagnostics().AddScene(app);
    if (!snapshot) return await stage.RunAsync();
    Console.OutputEncoding = new UTF8Encoding(false);
    Console.WriteLine(stage.RenderAt(120, 40, TimeSpan.Zero, snapshot: true).ToPlainText());
    return 0;
}
catch (Exception e) when (e is IOException or ArgumentException or FormatException or OverflowException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Patchwork: {DisplayText.Sanitize(e.Message)}\nRun in a Git repository, specify --repo, or try --demo.");
    return 2;
}
