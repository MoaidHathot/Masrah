using System.Globalization;

namespace Masrah;

/// <summary>Immutable, line-indexed snapshot. Offsets are UTF-16 units, lines start at zero.
/// Unchanged pieces, including the backing strings, are shared by revisions.</summary>
public sealed class TextSnapshot
{
    // Persistent AVL rope. Leaves address a slice rather than copying a portion of the
    // original document. Line lookups scan at most one short leaf after the tree walk.
    private sealed class Node
    {
        private const int Chunk = 1024;
        internal readonly Node? Left, Right;
        internal readonly string? Data;
        internal readonly int Offset, Length, Breaks, Height;
        private Node(string value, int start, int count)
        {
            Data = value; Offset = start; Length = count; Height = 1;
            Breaks = value.AsSpan(start, count).Count('\n');
        }
        private Node(Node left, Node right)
        {
            Left = left; Right = right; Length = checked(left.Length + right.Length);
            Breaks = left.Breaks + right.Breaks; Height = 1 + Math.Max(left.Height, right.Height);
        }
        public static Node? Build(string text, int at, int length)
        {
            if (length == 0) return null;
            if (length <= Chunk) return new(text, at, length);
            int mid = length / 2;
            return new(Build(text, at, mid)!, Build(text, at + mid, length - mid)!);
        }
        private static Node Balance(Node a, Node b)
        {
            if (a.Height > b.Height + 1)
            {
                var l = a.Left!; var r = a.Right!;
                return l.Height >= r.Height ? new(l, new(r, b)) : new(new(l, r.Left!), new(r.Right!, b));
            }
            if (b.Height > a.Height + 1)
            {
                var l = b.Left!; var r = b.Right!;
                return r.Height >= l.Height ? new(new(a, l), r) : new(new(a, l.Left!), new(l.Right!, r));
            }
            return new(a, b);
        }
        public static Node? Join(Node? a, Node? b)
        {
            if (a == null) return b;
            if (b == null) return a;
            if (a.Height > b.Height + 1) return Balance(a.Left!, Join(a.Right, b)!);
            if (b.Height > a.Height + 1) return Balance(Join(a, b.Left)!, b.Right!);
            if (a.Data != null && b.Data != null && a.Length + b.Length <= 128)
            {
                // Bound fragmentation from typing one character at a time.
                string text = string.Concat(a.Data.AsSpan(a.Offset, a.Length), b.Data.AsSpan(b.Offset, b.Length));
                return new(text, 0, text.Length);
            }
            return new(a, b);
        }
        public static (Node? Left, Node? Right) Split(Node? n, int index)
        {
            if (index == 0) return (null, n);
            if (index == n!.Length) return (n, null);
            if (n.Data != null) return (new(n.Data, n.Offset, index), new(n.Data, n.Offset + index, n.Length - index));
            if (index < n.Left!.Length)
            {
                var (first, rest) = Split(n.Left, index);
                return (first, Join(rest, n.Right));
            }
            var (tail, last) = Split(n.Right, index - n.Left.Length);
            return (Join(n.Left, tail), last);
        }
        public void Copy(int start, Span<char> target)
        {
            if (Data != null) { Data.AsSpan(Offset + start, target.Length).CopyTo(target); return; }
            int first = Math.Clamp(Left!.Length - start, 0, target.Length);
            if (first > 0) Left.Copy(start, target[..first]);
            if (first < target.Length) Right!.Copy(Math.Max(0, start - Left.Length), target[first..]);
        }
    }

    private readonly Node? root;
    public int Length => root?.Length ?? 0;
    public int LineCount => (root?.Breaks ?? 0) + 1;
    public TextSnapshot(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        root = Node.Build(text, 0, text.Length);
    }
    private TextSnapshot(Node? root) => this.root = root;
    public string GetText(int start, int length)
    {
        if ((uint)start > Length || (uint)length > Length - start) throw new ArgumentOutOfRangeException(nameof(start));
        if (length == 0) return "";
        return string.Create(length, (root, start), static (span, state) => state.root!.Copy(state.start, span));
    }
    public override string ToString() => GetText(0, Length);
    public char this[int offset]
    {
        get
        {
            if ((uint)offset >= Length) throw new ArgumentOutOfRangeException(nameof(offset));
            var node = root!;
            while (node.Data == null)
            {
                if (offset < node.Left!.Length) node = node.Left;
                else { offset -= node.Left.Length; node = node.Right!; }
            }
            return node.Data[node.Offset + offset];
        }
    }
    public int LineAt(int offset)
    {
        if ((uint)offset > Length) throw new ArgumentOutOfRangeException(nameof(offset));
        if (offset == Length) return LineCount - 1;
        int line = 0;
        var n = root!;
        while (n.Data == null)
        {
            if (offset < n.Left!.Length) n = n.Left;
            else { offset -= n.Left.Length; line += n.Left.Breaks; n = n.Right!; }
        }
        return line + n.Data.AsSpan(n.Offset, offset).Count('\n');
    }
    public int LineStart(int line)
    {
        if ((uint)line >= LineCount) throw new ArgumentOutOfRangeException(nameof(line));
        if (line == 0) return 0;
        var n = root!;
        int start = 0;
        while (n.Data == null)
        {
            if (line <= n.Left!.Breaks) n = n.Left;
            else { start += n.Left.Length; line -= n.Left.Breaks; n = n.Right!; }
        }
        var data = n.Data.AsSpan(n.Offset, n.Length);
        int i = 0;
        while (line-- > 0) i += data[i..].IndexOf('\n') + 1;
        return start + i;
    }
    public int LineEnd(int line) => line == LineCount - 1 ? Length : LineStart(line + 1) - 1;
    public string GetLine(int line)
    {
        int start = LineStart(line);
        return GetText(start, LineEnd(line) - start);
    }
    public IEnumerable<string> GetLines(int start, int count)
    {
        for (int i = start; i < LineCount && i - start < count; i++) yield return GetLine(i);
    }
    public int Boundary(int offset, bool forward = false)
    {
        offset = Math.Clamp(offset, 0, Length);
        if (offset == 0 || offset == Length || this[offset] == '\n' || this[offset - 1] == '\n' || this[offset] <= 127 && this[offset - 1] <= 127) return offset;
        int line = LineAt(offset), start = LineStart(line);
        var text = GetLine(line);
        for (int i = 0; i < text.Length;)
        {
            int next = i + StringInfo.GetNextTextElementLength(text.AsSpan(i));
            if (start + next == offset) return offset;
            if (start + next > offset) return start + (forward ? next : i);
            i = next;
        }
        return offset;
    }
    internal TextSnapshot Replace(TextEdit edit)
    {
        var (a, tail) = Node.Split(root, edit.Offset);
        var (_, b) = Node.Split(tail, edit.Length);
        return new TextSnapshot(Node.Join(Node.Join(a, Node.Build(edit.Text, 0, edit.Text.Length)), b));
    }
}

public readonly record struct TextEdit(int Offset, int Length, string Text);
public readonly record struct BufferChange(TextSnapshot Before, TextSnapshot After, int Offset, int Removed, int Inserted)
{
    internal (int Start, int Old, int New)[]? Parts { get; init; }
    public int Map(int position)
    {
        if (Parts == null) return position < Offset ? position : position <= Offset + Removed ? Offset + Inserted : position - Removed + Inserted;
        int delta = 0;
        foreach (var part in Parts)
        {
            if (position < part.Start) break;
            if (position < part.Start + part.Old) return part.Start + delta + part.New;
            delta += part.New - part.Old;
        }
        return position + delta;
    }
    internal BufferChange Reverse()
    {
        var reverse = new BufferChange(After, Before, Offset, Inserted, Removed);
        if (Parts == null) return reverse;
        var parts = new (int, int, int)[Parts.Length]; int delta = 0;
        for (int i = 0; i < Parts.Length; i++)
        {
            var (start, old, next) = Parts[i];
            parts[i] = (start + delta, next, old); delta += next - old;
        }
        return reverse with { Parts = parts };
    }
}

/// <summary>Owner-thread edits with immutable snapshots for readers and workers. Batch edit
/// offsets refer to the original snapshot. One Apply is one undo unit.</summary>
public sealed class TextBuffer
{
    private readonly List<BufferChange> undo = [], redo = [];
    private string? text;
    public TextSnapshot Snapshot { get; private set; }
    public int Length => Snapshot.Length;
    public int Capacity { get; }
    public long Revision { get; private set; }
    public string Text => text ??= Snapshot.ToString();
    public event Action<BufferChange>? Changed;
    public TextBuffer(string value = "", int capacity = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > capacity) throw new ArgumentOutOfRangeException(nameof(capacity));
        Capacity = capacity; Snapshot = new(value); text = value;
    }
    public void Insert(int start, string value) => Replace(start, 0, value);
    public void Delete(int start, int length) => Replace(start, length, "");
    public void Replace(int start, int length, string value) => Apply(new TextEdit(start, length, value));
    public void Apply(params ReadOnlySpan<TextEdit> edits)
    {
        if (edits.IsEmpty) return;
        int end = 0;
        long nextLength = Length;
        foreach (var edit in edits)
        {
            ArgumentNullException.ThrowIfNull(edit.Text);
            if (edit.Offset < end || edit.Offset > Length || (uint)edit.Length > Length - edit.Offset)
                throw new ArgumentException("Edits must be sorted, disjoint and within the snapshot.", nameof(edits));
            end = edit.Offset + edit.Length;
            if (Snapshot.Boundary(edit.Offset) != edit.Offset || Snapshot.Boundary(end) != end)
                throw new ArgumentException("An edit cannot split a grapheme.", nameof(edits));
            nextLength += edit.Text.Length - edit.Length;
        }
        if (nextLength > Capacity) throw new ArgumentOutOfRangeException(nameof(edits));
        var next = Snapshot;
        for (int i = edits.Length - 1; i >= 0; i--) next = next.Replace(edits[i]);
        int start = edits[0].Offset, removed = end - start;
        var change = new BufferChange(Snapshot, next, start, removed, removed + (next.Length - Length));
        if (edits.Length > 1)
        {
            var parts = new (int, int, int)[edits.Length];
            for (int i = 0; i < parts.Length; i++) parts[i] = (edits[i].Offset, edits[i].Length, edits[i].Text.Length);
            change = change with { Parts = parts };
        }
        if (undo.Count == 128) undo.RemoveAt(0);
        undo.Add(change); redo.Clear(); Publish(change);
    }
    private void Publish(BufferChange change)
    {
        Snapshot = change.After; text = null; Revision++; Changed?.Invoke(change);
    }
    public bool Undo()
    {
        if (undo.Count == 0) return false;
        var change = undo[^1]; undo.RemoveAt(undo.Count - 1); redo.Add(change);
        Publish(change.Reverse());
        return true;
    }
    public bool Redo()
    {
        if (redo.Count == 0) return false;
        var change = redo[^1]; redo.RemoveAt(redo.Count - 1); undo.Add(change); Publish(change);
        return true;
    }
}
