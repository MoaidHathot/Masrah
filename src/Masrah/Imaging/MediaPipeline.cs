namespace Masrah;

public enum MediaPriority { Visible, Nearby, Background }
public readonly record struct MediaRequest(string Id, int Width, int Height, Rgb Paper, long Revision = 0);
public readonly record struct MediaInfo(int Width, int Height, int Frames = 1)
{
    public double AspectRatio => Width / (double)Height;
}
public interface IMediaDecoder
{
    MediaInfo Probe(byte[] bytes);
    RgbImage Decode(byte[] bytes, MediaRequest request, CancellationToken cancellationToken);
}

/// <summary>Bounded visible-first queue for a single UI. The host supplies asset identity,
/// revision, bytes and access policy. Canceling one consumer does not cancel another.</summary>
public sealed class MediaPipeline : IAsyncDisposable
{
    private sealed class Job(MediaRequest request, Func<CancellationToken, ValueTask<byte[]>> read, MediaPriority priority)
    {
        internal readonly MediaRequest Request = request;
        internal readonly Func<CancellationToken, ValueTask<byte[]>> Read = read;
        internal readonly TaskCompletionSource<RgbImage> Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly CancellationTokenSource Stop = new();
        internal MediaPriority Priority = priority;
        internal LinkedListNode<Job>? Node;
        internal int Waiters;
    }
    private readonly object gate = new();
    private readonly Dictionary<MediaRequest, Job> pending = [];
    private readonly LinkedList<Job>[] queues = [new(), new(), new()];
    private readonly ResourceCache<MediaRequest, RgbImage> cache;
    private readonly IMediaDecoder decoder;
    private readonly int parallelism, capacity;
    private int running;
    private bool disposed;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public int Queued { get { lock (gate) return queues[0].Count + queues[1].Count + queues[2].Count; } }
    public int Running { get { lock (gate) return running; } }
    public CacheStats Stats => cache.Stats;
    public MediaPipeline(IMediaDecoder decoder, ResourceBudget? budget = null, int parallelism = 2, int capacity = 128)
    {
        ArgumentNullException.ThrowIfNull(decoder);
        if (parallelism is < 1 or > 32 || capacity < parallelism) throw new ArgumentOutOfRangeException(nameof(parallelism));
        this.decoder = decoder; this.parallelism = parallelism; this.capacity = capacity;
        cache = new(budget ?? new ResourceBudget(64 * 1024 * 1024));
    }
    public bool TryGet(MediaRequest request, out RgbImage image) => cache.TryGet(request, out image);
    public Task<RgbImage> LoadAsync(MediaRequest request, Func<CancellationToken, ValueTask<byte[]>> read,
        MediaPriority priority = MediaPriority.Visible, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Id); ArgumentNullException.ThrowIfNull(read);
        if (request.Width < 1 || request.Height < 1 || (uint)priority >= queues.Length) throw new ArgumentOutOfRangeException(nameof(request));
        cancellationToken.ThrowIfCancellationRequested();
        Job job;
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (cache.TryGet(request, out var cached)) return Task.FromResult(cached);
            if (pending.TryGetValue(request, out var shared))
            {
                job = shared;
                if (priority < job.Priority)
                {
                    job.Priority = priority;
                    if (job.Node is { } node) { node.List!.Remove(node); queues[(int)priority].AddLast(node); }
                }
            }
            else
            {
                if (pending.Count >= capacity)
                {
                    var victim = queues[^1].Last ?? queues[1].Last;
                    if (victim == null || victim.Value.Priority <= priority) return Task.FromException<RgbImage>(new InvalidOperationException("Media queue full."));
                    Retire(victim.Value);
                }
                job = new(request, read, priority);
                job.Node = queues[(int)priority].AddLast(job);
                pending.Add(request, job);
            }
            job.Waiters++;
            Pump();
        }
        return Wait(job, cancellationToken);
    }
    private void Retire(Job job)
    {
        pending.Remove(job.Request);
        job.Node!.List!.Remove(job.Node); job.Node = null;
        job.Completion.TrySetCanceled(); job.Stop.Dispose();
    }
    private async Task<RgbImage> Wait(Job job, CancellationToken token)
    {
        try { return await job.Completion.Task.WaitAsync(token).ConfigureAwait(false); }
        finally
        {
            bool cancel = false;
            lock (gate)
            {
                if (--job.Waiters == 0 && !job.Completion.Task.IsCompleted)
                {
                    if (job.Node != null) Retire(job);
                    else if (pending.GetValueOrDefault(job.Request) == job) { pending.Remove(job.Request); cancel = true; }
                }
            }
            if (cancel) Stop(job);
        }
    }
    private static void Stop(Job job)
    {
        try { job.Stop.Cancel(); } catch (ObjectDisposedException) { /* raced completion */ }
    }
    private void Pump()
    {
        while (!disposed && running < parallelism)
        {
            var node = queues[0].First ?? queues[1].First ?? queues[2].First;
            if (node == null) return;
            var job = node.Value;
            node.List!.Remove(node); job.Node = null; running++;
            _ = Task.Run(() => Decode(job));
        }
    }
    private async Task Decode(Job job)
    {
        try
        {
            var token = job.Stop.Token;
            token.ThrowIfCancellationRequested();
            var bytes = await job.Read(token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            var image = decoder.Decode(bytes, job.Request, token);
            lock (gate)
            {
                if (disposed || pending.GetValueOrDefault(job.Request) != job) job.Completion.TrySetCanceled();
                else
                {
                    cache.Put(job.Request, image, image.StorageBytes, job.Priority == MediaPriority.Visible ? Retention.Normal : Retention.Variant);
                    job.Completion.TrySetResult(image);
                }
            }
        }
        catch (OperationCanceledException) { job.Completion.TrySetCanceled(); }
        catch (Exception error) { job.Completion.TrySetException(error); }
        finally
        {
            lock (gate)
            {
                if (pending.GetValueOrDefault(job.Request) == job) pending.Remove(job.Request);
                running--; Pump();
                if (disposed && running == 0) closed.TrySetResult();
            }
            job.Stop.Dispose();
        }
    }
    public ValueTask DisposeAsync()
    {
        Job[] jobs;
        lock (gate)
        {
            if (disposed) return new(closed.Task);
            disposed = true;
            foreach (var queue in queues) while (queue.First != null) Retire(queue.First.Value);
            jobs = pending.Values.ToArray(); cache.Clear();
            if (running == 0) closed.TrySetResult();
        }
        foreach (var job in jobs) Stop(job);
        return new(closed.Task);
    }
}

/// <summary>Non-blocking media slot. Draw only requests work and consumes completed results.
/// Keep one slot per visible occurrence. Dispose on removal to cancel obsolete work.</summary>
public sealed class MediaSlot(MediaPipeline pipeline) : IDisposable
{
    private CancellationTokenSource? lifetime;
    private Task<RgbImage>? result;
    private MediaRequest? current;
    private RgbImage? preview;
    public Exception? Error => result?.Exception?.GetBaseException();
    public void Draw(Frame f, Rect area, string id, Func<CancellationToken, ValueTask<byte[]>> read, string placeholder = "Loading…",
        long revision = 0, InteractionQuality? interaction = null)
    {
        if (area.Intersect(f.Canvas.Clip).IsEmpty) { Dispose(); return; }
        double now = f.Elapsed.TotalSeconds;
        var cell = f.Canvas.NativeImages ? f.Geometry : TerminalGeometry.Blocks;
        var pixels = cell.PixelBounds(area);
        bool moving = interaction?.Preview(now) == true;
        if (interaction?.RefineAfter(now) is { } delay) f.RedrawAfter(delay);
        double k = Math.Min(1, Math.Sqrt((interaction?.Budget(now, f.PreviousTiming) ?? 8_388_608) / ((double)pixels.Width * pixels.Height)));
        var request = new MediaRequest(id, Math.Max(1, (int)(pixels.Width * k)), Math.Max(1, (int)(pixels.Height * k)), f.Theme.Background, revision);
        if (current != request || lifetime?.IsCancellationRequested == true)
        {
            var old = current?.Id == id && current?.Revision == revision && current?.Paper == request.Paper ?
                result?.IsCompletedSuccessfully == true ? result.Result : preview : null;
            Dispose(); preview = old; current = request;
            lifetime = CancellationTokenSource.CreateLinkedTokenSource(f.SceneToken);
            result = pipeline.LoadAsync(request, read, cancellationToken: lifetime.Token);
            if (!result.IsCompletedSuccessfully) _ = Wake(result, f.Wake, lifetime.Token);
        }
        var picture = result?.IsCompletedSuccessfully == true ? result.Result : preview;
        if (picture != null)
        {
            var fitted = ImageGeometry.Fit(area, picture.Width, picture.Height,
                f.Canvas.NativeImages ? f.NativeProtocol ?? ImageProtocol.Sixel : null, f.CellSize ?? new(10, 20));
            f.Image(fitted, picture, moving || picture == preview ? ImageFit.FastStretch : ImageFit.Contain);
            if (result?.IsCompletedSuccessfully == true) preview = null;
        }
        else f.Text(area, Error == null ? placeholder : "Image unavailable", f.Theme.Muted);
    }
    private static async Task Wake(Task<RgbImage> task, Action wake, CancellationToken token)
    {
        try { await task.ConfigureAwait(false); } catch (Exception) { /* Error is available to the host. */ }
        if (!token.IsCancellationRequested) wake();
    }
    public void Dispose()
    {
        lifetime?.Cancel(); lifetime?.Dispose(); lifetime = null;
        current = null; result = null; preview = null;
    }
}
