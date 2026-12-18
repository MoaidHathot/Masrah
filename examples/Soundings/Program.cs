using System.Globalization;
using Masrah;
using Masrah.Examples;

try
{
    int width = 144, height = 46, fps = 60, frames = 0;
    double start = 0;
    var shot = Shot.Tour;
    bool night = false, serial = false, ascii = false, xray = false, rain = false;
    for (var i = 0; i < args.Length; i++)
    {
        string Next() => ++i < args.Length ? args[i] : throw new ArgumentException("Missing option value.");
        int Number(int min, int max) => int.TryParse(Next(), out var n) && n >= min && n <= max
            ? n : throw new ArgumentException($"Expected a number from {min} to {max}.");
        switch (args[i])
        {
            case "flight": shot = Shot.Flight; break;
            case "waterline": shot = Shot.Waterline; break;
            case "dive": shot = Shot.Dive; break;
            case "--night": night = true; break;
            case "--rain": rain = true; break;
            case "--serial": serial = true; break;
            case "--ascii": ascii = true; break;
            case "--xray": xray = true; break;
            case "--width": width = Number(1, 400); break;
            case "--height": height = Number(1, 160); break;
            case "--fps": fps = Number(1, 120); break;
            case "--frames": frames = Number(1, 3600); break;
            case "--at":
                if (!double.TryParse(Next(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out start)
                    || !double.IsFinite(start) || start > 86400) throw new ArgumentException("Invalid start time.");
                break;
            default: throw new ArgumentException("Soundings [flight|waterline|dive] [--night] [--rain] [--fps N] [--serial] [--ascii] [--xray] [--frames N --at seconds --width W --height H]");
        }
    }

    var app = new Soundings(shot, night, serial, rain).Create(fps, ascii);
    app.Diagnostics.XRay = xray;
    app.Seek(TimeSpan.FromSeconds(start));
    if (frames == 0) return await app.RunAsync();

    // A deterministic stream of real UTF-8 terminal updates for recording.
    var writer = new AnsiWriter();
    using var output = Console.OpenStandardOutput();
    for (var i = 0; i < frames; i++)
    {
        if (i > 0) output.WriteByte(12);
        output.Write(writer.RenderUtf8(app.RenderAt(width, height, TimeSpan.FromSeconds((double)i / fps))));
    }
    return 0;
}
catch (ArgumentException error)
{
    Console.Error.WriteLine(error.Message);
    return 2;
}
