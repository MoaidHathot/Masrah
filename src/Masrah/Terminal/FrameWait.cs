namespace Masrah;

/// <summary>Single-consumer wait for a custom terminal loop. Wake coalesces producer notifications.
/// During animation the native timer checks for work at most eight milliseconds apart.</summary>
public sealed class FrameWait : IDisposable
{
    private readonly FrameTimer? timer = FrameTimer.TryCreate();
    private readonly SemaphoreSlim signal = new(0, 1);

    public void Wake()
    {
        lock (signal)
            if (signal.CurrentCount == 0) signal.Release();
    }

    public async ValueTask WaitAsync(FramePacer pacer, double now, bool animated, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (animated && pacer.IsDue(now)) return;
        if (animated && timer != null)
        {
            if (!signal.Wait(0)) await timer.WaitAsync(pacer.NextFrame - now, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
        else await signal.WaitAsync(pacer.PollDelay(now, animated), cancellationToken).ConfigureAwait(false);
    }

    public void Dispose() { timer?.Dispose(); signal.Dispose(); }
}
