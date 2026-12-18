namespace Masrah.Workspaces;

/// <summary>Bounded log. Append on the UI loop, e.g. via Feed.Drain. Filters store sequence IDs, not copies.</summary>
public sealed class LogViewer : ListControl
{
    private readonly string[] ring;
    private readonly long[] matches;
    private long sequence;
    private int first, length;
    private string query = "";
    public bool Follow { get; set; } = true;
    public string? Selected => SelectedIndex >= 0 ? Line(SelectedIndex) : null;
    public LogViewer(string id, int capacity = 10000, int height = 12) : base(id, height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        ring = new string[capacity];
        matches = new long[capacity];
    }
    private string Line(int i) => ring[matches[(first + i) % ring.Length] % ring.Length];
    private void Index(long id)
    {
        if (!ring[id % ring.Length].Contains(query, StringComparison.OrdinalIgnoreCase)) return;
        matches[(first + length++) % ring.Length] = id;
    }
    public void Append(string text)
    {
        if (length > 0 && matches[first] <= sequence - ring.Length)
        {
            first = (first + 1) % ring.Length;
            length--;
            SelectedIndex--;
        }
        ring[sequence % ring.Length] = DisplayText.Sanitize(text);
        Index(sequence++);
        SetCount(length);
        if (Follow) SelectedIndex = Count - 1;
    }
    public void Filter(string term)
    {
        query = term;
        first = length = 0;
        for (var i = Math.Max(0, sequence - ring.Length); i < sequence; i++) Index(i);
        SetCount(length);
        SelectedIndex = Follow ? Count - 1 : 0;
    }
    public bool FindNext(string term)
    {
        for (var i = 1; i <= Count; i++)
        {
            var target = (SelectedIndex + i) % Count;
            if (!Line(target).Contains(term, StringComparison.OrdinalIgnoreCase)) continue;
            SelectedIndex = target;
            Follow = false;
            return true;
        }
        return false;
    }
    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (!base.Handle(input, context)) return false;
        Follow = SelectedIndex == Count - 1;
        return true;
    }
    protected override void DrawRow(Frame f, Rect row, int index, Rgb ink) => f.Text(row, Line(index), ink);
}
