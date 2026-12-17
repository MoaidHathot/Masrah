using System.Runtime.InteropServices;
using System.Threading.Tasks.Sources;
using Microsoft.Win32.SafeHandles;

namespace Masrah;

// Windows Task.Delay can round a 1-8 ms poll to an entire 15.6 ms tick.
// Use a session-local, one-shot timer only during animation. The stage has
// exactly one outstanding wait, always awaited before reuse or disposal.
internal sealed class FrameTimer : WaitHandle, IValueTaskSource
{
    private readonly RegisteredWaitHandle registration;
    private ManualResetValueTaskSourceCore<bool> ready = new() { RunContinuationsAsynchronously = true };

    private FrameTimer(SafeWaitHandle timer)
    {
        SafeWaitHandle = timer;
        registration = ThreadPool.UnsafeRegisterWaitForSingleObject(this,
            static (state, _) => ((FrameTimer)state!).Elapsed(), this, Timeout.Infinite, false);
    }

    private void Elapsed() => ready.SetResult(true);

    public static FrameTimer? TryCreate()
    {
        if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17134)) return null;
        const uint highResolution = 0x2;
        const uint synchronizeAndModify = 0x100002;
        var handle = CreateWaitableTimerExW(0, 0, highResolution, synchronizeAndModify);
        if (!handle.IsInvalid) return new FrameTimer(handle);
        handle.Dispose();
        return null;
    }

    public ValueTask WaitAsync(double seconds, CancellationToken token)
    {
        // Negative 100 ns units specify a relative deadline. Keep the same
        // input/cancellation polling bound as the portable path.
        if (seconds <= 0 || token.IsCancellationRequested) return ValueTask.CompletedTask;
        var due = -Math.Max(1L, (long)(Math.Min(seconds, 0.008) * TimeSpan.TicksPerSecond));
        ready.Reset();
        return SetWaitableTimer(SafeWaitHandle, ref due, 0, 0, 0, false)
            ? new ValueTask(this, ready.Version)
            : new ValueTask(Task.Delay((int)Math.Ceiling(-due / (double)TimeSpan.TicksPerMillisecond), token));
    }

    void IValueTaskSource.GetResult(short token) => ready.GetResult(token);
    ValueTaskSourceStatus IValueTaskSource.GetStatus(short token) => ready.GetStatus(token);
    void IValueTaskSource.OnCompleted(Action<object?> continuation, object? state, short token, ValueTaskSourceOnCompletedFlags flags)
        => ready.OnCompleted(continuation, state, token, flags);

    protected override void Dispose(bool disposing)
    {
        if (disposing) registration.Unregister(null);
        base.Dispose(disposing);
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern SafeWaitHandle CreateWaitableTimerExW(nint attributes, nint name, uint flags, uint access);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, ref long dueTime, int period, nint callback, nint state, bool resume);
}
