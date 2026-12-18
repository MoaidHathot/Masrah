using System.Threading.Channels;

namespace Masrah;

/// <summary>A latest-request-wins operation. Start/retry on the UI loop; read the immutable
/// State once per draw. Completion and progress invalidate without queuing every sample.</summary>
public sealed class Operation<TRequest, TResult>(Func<TRequest, IProgress<double>, CancellationToken, Task<TResult>> work,
    TimeProvider? timeProvider = null) : IDisposable
{
    public sealed record Snapshot(bool Running, double? Progress = null, TResult? Result = default,
        Exception? Error = null, bool Cancelled = false);

    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private sealed class Run(Action? wake, CancellationToken scene) : IProgress<double>
    {
        public readonly CancellationTokenSource Source = CancellationTokenSource.CreateLinkedTokenSource(scene);
        public volatile Snapshot State = new(true);
        public void Report(double value)
        {
            if (!double.IsFinite(value)) return;
            var before = State;
            if (before.Running && ReferenceEquals(Interlocked.CompareExchange(ref State,
                before with { Progress = Math.Clamp(value, 0, 1) }, before), before)) wake?.Invoke();
        }
        public void Finish(Snapshot value)
        {
            var before = State;
            while (before.Running)
            {
                var found = Interlocked.CompareExchange(ref State, value, before);
                if (ReferenceEquals(found, before)) { wake?.Invoke(); return; }
                before = found;
            }
        }
        public void Stop()
        {
            if (!State.Running) return;
            try { Source.Cancel(); }
            catch (ObjectDisposedException) { } // completion won the race
        }
    }

    private static readonly Snapshot Idle = new(false);
    private Run? current;
    private TimeSpan debounce, throttle;
    private long lastStart = long.MinValue;
    private TRequest request = default!;
    private CancellationToken lifetime;
    private Action? notify;
    private bool disposed;
    public Snapshot State => current?.State ?? Idle;
    public bool IsRunning => State.Running;
    public TResult? Result => State.Result;
    public Exception? Error => State.Error;
    public double? Progress => State.Progress;
    public Operation<TRequest, TResult> Debounce(TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.Zero);
        debounce = interval;
        return this;
    }
    public Operation<TRequest, TResult> Throttle(TimeSpan interval)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(interval, TimeSpan.Zero);
        throttle = interval;
        return this;
    }
    public Task Start(TRequest input, Frame frame) => Start(input, frame.SceneToken, frame.Wake);
    public Task Start(TRequest input, CancellationToken token = default, Action? invalidate = null)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var prior = current;
        (request, lifetime, notify) = (input, token, invalidate);
        var run = current = new(invalidate, token);
        prior?.Stop();
        invalidate?.Invoke();
        return Complete(input, run);
    }
    private async Task Complete(TRequest input, Run run)
    {
        using var source = run.Source;
        var token = source.Token;
        using var registration = token.Register(static state => ((Run)state!).Finish(new(false, Cancelled: true)), run);
        try
        {
            var delay = debounce;
            var start = Interlocked.Read(ref lastStart);
            if (start != long.MinValue && throttle - clock.GetElapsedTime(start) is var rest && rest > delay) delay = rest;
            if (delay > TimeSpan.Zero) await Task.Delay(delay, clock, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            Interlocked.Exchange(ref lastStart, clock.GetTimestamp());
            var result = await work(input, run, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            run.Finish(new(false, 1, result));
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { run.Finish(new(false, Cancelled: true)); }
        catch (Exception error) { run.Finish(new(false, Error: error)); }
    }
    public Task Retry() => current is null ? throw new InvalidOperationException("Start the operation first.") : Start(request, lifetime, notify);
    public void Cancel() => current?.Stop();
    public void Dispose() { disposed = true; Cancel(); }
}

/// <summary>Bounded, lossless stream bridge. Drain on the UI loop, optionally in batches.</summary>
public sealed class Feed<T>(int capacity = 256)
{
    private readonly Channel<T> channel = Channel.CreateBounded<T>(capacity);
    private Action? wake;
    public async Task PumpAsync(IAsyncEnumerable<T> source, Action invalidate, CancellationToken token = default)
    {
        wake = invalidate;
        await foreach (var item in source.WithCancellation(token).ConfigureAwait(false))
        {
            await channel.Writer.WriteAsync(item, token).ConfigureAwait(false);
            invalidate();
        }
    }
    public int Drain(Action<T> consume, int limit = 128)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);
        var count = 0;
        while (count < limit && channel.Reader.TryRead(out var item)) { consume(item); count++; }
        if (channel.Reader.TryPeek(out _)) wake?.Invoke();
        return count;
    }
}
