namespace Masrah;

public enum Retention { Disposable, Variant, Normal, Visible }
public readonly record struct CacheStats(long Bytes, int Count, long Hits, long Misses, long Evictions);

/// <summary>Coordinate unrelated caches using byte weights supplied by their owners.
/// Entries are evicted by retention tier, then least recent use. No global cache.</summary>
public sealed class ResourceBudget
{
    internal sealed record Entry(long Cost, Action Remove);
    private readonly LinkedList<Entry>[] queues = [new(), new(), new(), new()];
    internal readonly object Gate = new();
    private readonly long[] totals = new long[4];
    private long bytes;
    public long Used { get { lock (Gate) return bytes; } }
    public long Capacity { get; }
    public ResourceBudget(long capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        Capacity = capacity;
    }
    internal bool CanAdmit(long cost, Retention priority)
    {
        if ((uint)priority >= queues.Length) throw new ArgumentOutOfRangeException(nameof(priority));
        long available = Capacity;
        for (int i = (int)priority + 1; i < totals.Length; i++) available -= totals[i];
        return cost <= available;
    }
    internal LinkedListNode<Entry> Track(long cost, Action remove, Retention priority)
    {
        var queue = queues[(int)priority];
        while (bytes > Capacity - cost)
        {
            foreach (var q in queues)
                if (q.First is { } node) { Drop(node); node.Value.Remove(); break; }
        }
        bytes += cost; totals[(int)priority] += cost;
        return queue.AddLast(new Entry(cost, remove));
    }
    internal void Touch(LinkedListNode<Entry> node, Retention? priority)
    {
        if (priority.HasValue && (uint)priority.Value >= queues.Length) throw new ArgumentOutOfRangeException(nameof(priority));
        var q = priority.HasValue ? queues[(int)priority] : node.List!;
        if (node == q.Last) return;
        if (node.List != q)
        {
            totals[Array.IndexOf(queues, node.List)] -= node.Value.Cost;
            totals[(int)priority!.Value] += node.Value.Cost;
        }
        node.List!.Remove(node); q.AddLast(node);
    }
    internal void Drop(LinkedListNode<Entry> node)
    {
        totals[Array.IndexOf(queues, node.List)] -= node.Value.Cost;
        node.List!.Remove(node); bytes -= node.Value.Cost;
    }
}

/// <summary>Thread-safe cache for immutable resources. The caller owns the lifetime of
/// any explicitly disposable objects; removal drops only the cache reference.</summary>
public sealed class ResourceCache<TKey, TValue>(ResourceBudget budget) where TKey : notnull
{
    private readonly Dictionary<TKey, (TValue Item, LinkedListNode<ResourceBudget.Entry> Ticket)> items = [];
    private long used, hits, misses, evictions;
    public CacheStats Stats { get { lock (budget.Gate) return new(used, items.Count, hits, misses, evictions); } }
    public bool TryGet(TKey key, out TValue value, Retention? priority = null)
    {
        lock (budget.Gate)
        {
            if (items.TryGetValue(key, out var item))
            {
                budget.Touch(item.Ticket, priority); hits++; value = item.Item; return true;
            }
            misses++; value = default!; return false;
        }
    }
    public bool Put(TKey key, TValue value, long bytes, Retention priority = Retention.Normal)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(bytes);
        if (bytes > budget.Capacity) return false;
        lock (budget.Gate)
        {
            if (!budget.CanAdmit(bytes, priority)) return false;
            Remove(key);
            var ticket = budget.Track(bytes, () => { items.Remove(key); used -= bytes; evictions++; }, priority);
            items.Add(key, (value, ticket)); used += bytes; return true;
        }
    }
    public void Remove(TKey key)
    {
        lock (budget.Gate)
            if (items.Remove(key, out var entry)) { budget.Drop(entry.Ticket); used -= entry.Ticket.Value.Cost; }
    }
    public void Clear()
    {
        lock (budget.Gate)
        {
            foreach (var item in items.Values) budget.Drop(item.Ticket);
            items.Clear(); used = 0;
        }
    }
}
