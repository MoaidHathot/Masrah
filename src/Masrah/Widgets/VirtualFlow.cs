namespace Masrah;

public readonly record struct FlowAnchor(int Index, int Row, int Height, int ScreenRow);
public readonly record struct FlowItem(int Index, int Y, int Height);

/// <summary>Variable-height virtual list. An indexed prefix sum stores corrections to the
/// estimate. Changing width invalidates measurements without touching every item.</summary>
public sealed class VirtualFlow<T>
{
    private readonly Func<int, T> get;
    private readonly Func<T, int, int> measure;
    private long[] tree = [];
    private int[] stamps = [], known = [], measured = [];
    private int generation = 1, width, height, background;
    private readonly int estimate;
    private readonly List<FlowItem> visible = [];
    private WheelAccumulator wheel;
    private FlowAnchor? pending;
    public int Count { get; private set; }
    public int MeasuredCount { get; private set; }
    public long Offset { get; private set; }
    public int Overscan { get; set; } = 4;
    public long TotalHeight => StartOf(Count);
    public long Maximum => Math.Max(0, TotalHeight - height);
    public int Width => width;
    public int Height => height;
    public bool PinEnd { get; set; }
    public VirtualFlow(int count, Func<int, T> item, Func<T, int, int> measure, int estimatedHeight = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(estimatedHeight);
        get = item; this.measure = measure; estimate = estimatedHeight;
        Reset(count);
    }
    public void Reset(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Count = count;
        if (tree.Length <= count)
        {
            tree = new long[checked(count + 1)]; stamps = new int[tree.Length];
            known = new int[count]; measured = new int[count];
        }
        ResetMeasurements(); Offset = 0; pending = null;
    }
    public void Remeasure() { pending ??= Capture(); ResetMeasurements(); }
    /// <summary>Append estimates without discarding previous measurements. Capacity grows geometrically.</summary>
    public void Append(int additional = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(additional);
        bool end = PinEnd && Offset == Maximum;
        int next = checked(Count + additional);
        if (next > known.Length)
        {
            int size = Math.Max(next, Math.Max(8, checked(known.Length * 2)));
            var oldHeights = known; var oldMeasured = measured;
            tree = new long[size + 1]; stamps = new int[size + 1]; known = new int[size]; measured = new int[size];
            MeasuredCount = 0;
            for (int i = 0; i < Count; i++) if (oldMeasured[i] == generation) SetHeight(i, oldHeights[i]);
        }
        Count = next;
        if (end) ScrollTo(Maximum);
    }
    private void ResetMeasurements()
    {
        generation++; background = MeasuredCount = 0;
        if (generation == 0) { Array.Clear(stamps); Array.Clear(measured); generation = 1; }
    }
    public long StartOf(int index)
    {
        if ((uint)index > Count) throw new ArgumentOutOfRangeException(nameof(index));
        long sum = (long)index * estimate;
        for (int i = index; i != 0; i &= i - 1) if (stamps[i] == generation) sum += tree[i];
        return sum;
    }
    public int HeightOf(int index) => (uint)index >= Count ? throw new ArgumentOutOfRangeException(nameof(index)) :
        measured[index] == generation ? known[index] : estimate;
    public int IndexAt(long row)
    {
        if (Count == 0) return -1;
        int index = 0;
        for (int step = 1 << System.Numerics.BitOperations.Log2((uint)Count); step != 0; step >>= 1)
        {
            int next = index + step;
            if (next > Count) continue;
            long rows = (long)step * estimate + (stamps[next] == generation ? tree[next] : 0);
            if (rows > row) continue;
            row -= rows; index = next;
        }
        return Math.Min(index, Count - 1);
    }
    public FlowAnchor Capture(int screenRow = 0)
    {
        long row = Math.Clamp(Offset + screenRow, 0, Math.Max(0, TotalHeight - 1));
        int i = IndexAt(row);
        return i < 0 ? default : new(i, (int)(row - StartOf(i)), HeightOf(i), screenRow);
    }
    public void Restore(FlowAnchor anchor)
    {
        if (Count == 0) return;
        int i = Math.Clamp(anchor.Index, 0, Count - 1);
        int row = (int)Math.Clamp((long)anchor.Row * HeightOf(i) / Math.Max(1, anchor.Height), 0, HeightOf(i) - 1);
        ScrollTo(StartOf(i) + row - anchor.ScreenRow);
    }
    public ContentAnchor<TKey> Capture<TKey>(Func<T, TKey> identify, int screenRow = 0)
    {
        if (Count == 0) throw new InvalidOperationException("Cannot anchor an empty collection.");
        var a = Capture(screenRow);
        return new(identify(get(a.Index)), (a.Row + .5) / a.Height, a.ScreenRow);
    }
    public bool Restore<TKey>(ContentAnchor<TKey> anchor, Func<TKey, int> locate)
    {
        int i = locate(anchor.Key);
        if ((uint)i >= Count || !double.IsFinite(anchor.Fraction)) return false;
        int h = HeightOf(i);
        var a = new FlowAnchor(i, (int)Math.Clamp(anchor.Fraction * h, 0, h - 1), h, anchor.ScreenRow);
        Restore(a);
        pending = new(i, (int)(Math.Clamp(anchor.Fraction, 0, 1) * 1_000_000), 1_000_000, a.ScreenRow);
        return true;
    }
    public void ScrollTo(long row) { pending = null; Offset = Math.Clamp(row, 0, Maximum); }
    public void ScrollToItem(int item, int screenRow = 0)
    {
        int h = HeightOf(item);
        ScrollTo(StartOf(item) - screenRow);
        // Keep a requested index even if the estimated end currently clamps it away.
        pending = new(item, 0, h, screenRow);
    }
    public void ScrollBy(int rows) => ScrollTo(Offset + rows);
    public void Scroll(MouseInput e) => ScrollBy(wheel.Consume(-e.WheelDelta));

    private void SetHeight(int index, int rows)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rows);
        int delta = rows - HeightOf(index);
        if (measured[index] != generation) MeasuredCount++;
        known[index] = rows; measured[index] = generation;
        if (delta == 0) return;
        for (int i = index + 1; i < tree.Length; i += i & -i)
        {
            if (stamps[i] != generation) { stamps[i] = generation; tree[i] = 0; }
            tree[i] += delta;
        }
    }
    /// <summary>Apply a measurement from a background worker on the UI thread. Discard stale
    /// width/revision results in the host before calling. Pass a re-mapped index after insertion.</summary>
    public void UpdateHeight(int index, int rows, int screenRow = 0)
    {
        var anchor = Capture(screenRow); bool end = PinEnd && Offset == Maximum;
        SetHeight(index, rows);
        if (end) ScrollTo(Maximum); else Restore(anchor);
    }
    public void Invalidate(int index) => UpdateHeight(index, Math.Max(1, measure(get(index), width)));
    private void Ensure(int i)
    {
        if (measured[i] != generation) SetHeight(i, Math.Max(1, measure(get(i), width)));
    }
    public int MeasureMore(int budget)
    {
        if (width <= 0 || budget <= 0 || MeasuredCount == Count) return 0;
        var anchor = Capture(); bool end = PinEnd && Offset == Maximum;
        int before = MeasuredCount;
        while (background < Count && budget-- > 0) Ensure(background++);
        if (end) ScrollTo(Maximum); else Restore(anchor);
        return MeasuredCount - before;
    }
    /// <summary>Items are relative to the viewport. Borrowed until the next Measure call.</summary>
    public IReadOnlyList<FlowItem> Measure(int columns, int rows)
    {
        visible.Clear();
        if (columns <= 0 || rows <= 0 || Count == 0) return visible;
        var anchor = pending ?? Capture(); pending = null;
        bool end = PinEnd && Offset == Maximum;
        if (width != columns) { width = columns; ResetMeasurements(); }
        height = rows;
        int margin = Math.Clamp(Overscan, 0, 4096);
        Ensure(anchor.Index);
        for (int i = Math.Max(0, anchor.Index - margin); i < anchor.Index; i++) Ensure(i);
        if (end) ScrollTo(Maximum); else Restore(anchor);
        // A shrinking estimate at the bottom can reveal previously unseen rows above.
        // Each pass either measures a new item or stabilizes the anchor.
        while (true)
        {
            int first = IndexAt(Offset), y = (int)(StartOf(first) - Offset), i = first;
            for (; i < Count && y < height; i++)
            {
                Ensure(i);
                int h = HeightOf(i);
                visible.Add(new(i, y, h));
                y = (int)Math.Min((long)y + h, int.MaxValue);
            }
            for (int j = i; j < Count && j - i < margin; j++) Ensure(j);
            long old = Offset;
            if (end) ScrollTo(Maximum); else Restore(anchor);
            if (Offset == old) return visible;
            visible.Clear();
        }
    }
    public void Draw(Frame frame, Rect viewport, Action<Frame, Rect, T> paint)
    {
        Measure(viewport.Width, viewport.Height);
        DrawMeasured(frame, viewport, paint);
    }
    /// <summary>Paint the last measured window at a different screen origin.</summary>
    public void DrawMeasured(Frame frame, Rect viewport, Action<Frame, Rect, T> paint)
    {
        frame.Canvas.PushClip(viewport);
        try
        {
            foreach (var item in visible)
            {
                var bounds = new Rect(viewport.X, viewport.Y + item.Y, viewport.Width, item.Height);
                frame.Canvas.PushClip(bounds);
                try { paint(frame, bounds, get(item.Index)); }
                finally { frame.Canvas.PopClip(); }
            }
        }
        finally { frame.Canvas.PopClip(); }
    }
}
