using System.Diagnostics;
using Masrah;
using Masrah.Playground;

// Keep this driver compatible with 39f3520. Use identical binaries under
// each Playground, in separate processes, for paired before/after runs.
foreach (var name in args.Length > 0 ? args : ["station", "forms", "prism", "train", "acre", "soundings"])
{
    var stage = new Gallery().Create(Options.Parse([name]));
    var writer = new AnsiWriter();
    var samples = new double[7];
    long allocated = 0, size = 0;
    const int frames = 120;
    var tick = 0;
    for (var pass = -2; pass < samples.Length; pass++)
    {
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var start = Stopwatch.GetTimestamp();
        for (var i = 0; i < frames; i++)
        {
            var canvas = stage.RenderAt(120, 40, TimeSpan.FromSeconds(tick++ / 60.0));
            var n = writer.RenderUtf8(canvas).Length;
            if (pass >= 0) size += n;
        }
        if (pass < 0) continue;
        samples[pass] = Stopwatch.GetElapsedTime(start).TotalMicroseconds / frames;
        allocated += GC.GetAllocatedBytesForCurrentThread() - bytes;
    }
    Array.Sort(samples);
    Console.WriteLine($"{name,-12} median {samples[3],8:F1} us, {allocated / frames / samples.Length,6} UI bytes/frame, {size,10} total wire bytes");
}
