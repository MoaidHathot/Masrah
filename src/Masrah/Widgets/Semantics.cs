using System.Text;

namespace Masrah;

public readonly record struct ControlInfo(string Id, string Role, string Label, Rect Area, bool Focused, bool Sensitive, string? Group);

public sealed partial class FrameInput
{
    private Dictionary<string, (string Role, string Label)>? labels;
    public bool Sensitive => Find(Focused) is var n && n >= 0 && controls[n].Handler?.Sensitive == true;
    public int ControlCount => controls.Count;
    public void Describe(string id, string role, string label)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        (labels ??= new(StringComparer.Ordinal))[id] = (role, label);
    }
    public ControlInfo Inspect(int index)
    {
        var item = controls[index];
        var label = labels?.GetValueOrDefault(item.Id);
        return new(item.Id, label?.Role ?? item.Handler?.GetType().Name ?? "Control",
            label?.Label ?? (item.Handler as FormField)?.Caption ?? item.Id,
            item.Area, Focused == item.Id, item.Handler?.Sensitive == true, item.Group.Name);
    }
    public string LinearText()
    {
        var output = new StringBuilder();
        for (var i = 0; i < controls.Count; i++)
        {
            var item = Inspect(i);
            if (captured != null && item.Id != captured) continue;
            if (item.Focused) output.Append("Focused: ");
            output.Append(DisplayText.Sanitize(item.Role)).Append(": ").Append(DisplayText.Sanitize(item.Label));
            if (item.Sensitive) output.Append(" (protected)");
            output.AppendLine();
        }
        return output.ToString();
    }
}
