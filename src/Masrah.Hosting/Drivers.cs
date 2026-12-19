namespace Masrah.Hosting;

public sealed class ConsoleDriver(int inlineRows = 0) : IConsoleStageDriver
{
    public Task<int> RunAsync(Stage stage, CancellationToken cancellationToken) => inlineRows == 0
        ? stage.RunConsoleAsync(cancellationToken) : stage.RunInlineAsync(inlineRows, cancellationToken);
}

public readonly record struct DriverFrame(TimeSpan Time, int Width, int Height, IReadOnlyList<InputEvent>? Input = null, bool Snapshot = false);

/// <summary>Deterministic batch driver. The presenter borrows the canvas until it returns.</summary>
public sealed class HeadlessDriver(IEnumerable<DriverFrame> frames, Action<Canvas> present) : IStageDriver
{
    public Task<int> RunAsync(Stage stage, CancellationToken cancellationToken)
    {
        foreach (var tick in frames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (stage.QuitRequested) break;
            present(stage.RenderAt(tick.Width, tick.Height, tick.Time, tick.Input, snapshot: tick.Snapshot));
        }
        return Task.FromResult(0);
    }
}

/// <summary>Event-driven browser host. Supply a monotonic time from requestAnimationFrame.
/// All entry points run on the same browser thread. No dependency on a JavaScript runtime.</summary>
public sealed class BrowserDriver(Action<Canvas> paint) : IStageDriver
{
    private readonly List<InputEvent> pending = [];
    private readonly TaskCompletionSource<int> finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Stage? stage;
    private int width, height;
    private bool suspended;
    public bool Running => stage != null && !finished.Task.IsCompleted;
    public void Send(InputEvent input) { if (Running) pending.Add(input); }
    public void Suspend() => suspended = true;
    public void Resume() { suspended = false; stage?.Invalidate(); }
    public void Stop() => finished.TrySetResult(0);
    public bool Tick(TimeSpan now, int columns, int rows)
    {
        if (stage is not { } app || suspended || !Running) return false;
        if (columns == width && rows == height && pending.Count == 0 && !app.NeedsRedraw && !app.Animating &&
            (app.NextWake is not { } due || now < due)) return false;
        (width, height) = (columns, rows);
        try
        {
            var result = app.RenderAt(width, height, now, pending);
            pending.Clear();
            paint(result);
            if (app.QuitRequested) Stop();
            return true;
        }
        catch (Exception e) { finished.TrySetException(e); throw; }
    }
    public async Task<int> RunAsync(Stage application, CancellationToken cancellationToken)
    {
        if (stage != null || finished.Task.IsCompleted) throw new InvalidOperationException("A browser driver can host one stage.");
        stage = application;
        try { return await finished.Task.WaitAsync(cancellationToken).ConfigureAwait(false); }
        finally { stage = null; pending.Clear(); }
    }
}
