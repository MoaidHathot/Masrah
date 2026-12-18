using Masrah;

return await Starter.Run(args, f =>
{
    var progress = Math.Min(1, f.Elapsed.TotalSeconds / 3);
    f.Text(f.Bounds, progress == 1 ? "Complete" : "Processing...   Esc cancel");
    f.Progress(f.Bounds.Row(1), progress);
    if (progress >= 1) f.Quit(); else f.RedrawAfter(100.Milliseconds());
}, inlineRows: 2);
