namespace Masrah.Reactive;

/// <summary>Synchronous subscriptions for the UI owner thread. Post worker results to the stage first.</summary>
public static class State
{
    [ThreadStatic] private static HashSet<Source>? tracking;
    [ThreadStatic] private static HashSet<Action>? pending;

    public static Signal<T> Create<T>(T initial, int history = 0) => new(initial, history);
    public static Computed<T> Compute<T>(Func<T> read) => new(read);
    public static Computed<T[]> Where<T>(Func<IEnumerable<T>> source, Func<T, bool> match) =>
        Compute(() => source().Where(match).ToArray());

    public static void Batch(Action edit)
    {
        if (pending != null) { edit(); return; }
        var actions = pending = [];
        try { edit(); }
        finally
        {
            pending = null;
            foreach (var action in actions) action();
        }
    }

    internal static void Dispatch(Action action)
    {
        if (pending == null) action();
        else pending.Add(action);
    }

    internal static void Read(Source source) => tracking?.Add(source);
    internal static void Track(HashSet<Source> sources, Action read, Action changed)
    {
        foreach (var source in sources) source.Invalidated -= changed;
        sources.Clear();
        var outer = tracking;
        tracking = sources;
        try { read(); }
        finally
        {
            tracking = outer;
            foreach (var source in sources) source.Invalidated += changed;
        }
    }

    public static Observation Observe(Stage stage) => new(stage.Invalidate);
}

public sealed class Observation(Action invalidate) : IDisposable
{
    private readonly HashSet<Source> sources = [];
    private bool disposed;
    private void Changed() => State.Dispatch(Notify);
    private void Notify() { if (!disposed) invalidate(); }
    public void Track(Action draw)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        State.Track(sources, draw, Changed);
    }
    public void Dispose()
    {
        disposed = true;
        foreach (var source in sources) source.Invalidated -= Changed;
        sources.Clear();
    }
}

public abstract class Source
{
    internal event Action? Invalidated;
    protected void Changed() => State.Batch(() => Invalidated?.Invoke());
}

public sealed class Signal<T> : Source
{
    private readonly int capacity;
    private readonly List<T> undo = [], redo = [];
    private T current;
    internal Signal(T value, int history)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(history);
        (current, capacity) = (value, history);
    }
    public T Value
    {
        get { State.Read(this); return current; }
        set
        {
            if (EqualityComparer<T>.Default.Equals(current, value)) return;
            if (capacity > 0)
            {
                if (undo.Count == capacity) undo.RemoveAt(0);
                undo.Add(current);
                redo.Clear();
            }
            current = value;
            Changed();
        }
    }
    public bool Undo() => Move(undo, redo);
    public bool Redo() => Move(redo, undo);
    private bool Move(List<T> from, List<T> to)
    {
        if (from.Count == 0) return false;
        to.Add(current);
        current = from[^1];
        from.RemoveAt(from.Count - 1);
        Changed();
        return true;
    }
}

public sealed class Computed<T>(Func<T> read) : Source, IDisposable
{
    private readonly HashSet<Source> sources = [];
    private T current = default!;
    private bool dirty = true, computing, disposed;
    public T Value
    {
        get
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (computing) throw new InvalidOperationException("Circular computation.");
            State.Read(this);
            if (dirty)
            {
                computing = true;
                try { State.Track(sources, () => current = read(), Invalidate); dirty = false; }
                finally { computing = false; }
            }
            return current;
        }
    }
    private void Invalidate()
    {
        if (dirty) return;
        dirty = true;
        Changed();
    }
    public void Dispose()
    {
        disposed = true;
        foreach (var source in sources) source.Invalidated -= Invalidate;
        sources.Clear();
    }
}
