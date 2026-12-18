using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;

namespace Masrah.Workspaces;

/// <summary>Build once. Public non-indexed writable properties become ordinary bound controls.</summary>
public sealed class PropertyGrid : IWidget
{
    private readonly List<FormField> fields = [];
    private int offset;
    public int Width => 38;
    public int Height { get; private set; }
    public IReadOnlyList<FormField> Fields => fields;
    public PropertyGrid Add(FormField field)
    {
        fields.Add(field);
        Height += field.Height;
        return this;
    }
    public static PropertyGrid For<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicProperties)] T>(T model,
        string id = "properties") where T : class
    {
        ArgumentNullException.ThrowIfNull(model);
        var grid = new PropertyGrid();
        foreach (var p in typeof(T).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.SetMethod?.IsPublic != true || p.GetMethod?.IsPublic != true || p.GetIndexParameters().Length != 0
                || p.GetCustomAttribute<BrowsableAttribute>()?.Browsable == false || p.GetCustomAttribute<ReadOnlyAttribute>()?.IsReadOnly == true) continue;
            var label = p.GetCustomAttribute<DisplayNameAttribute>()?.DisplayName ?? p.Name;
            var range = p.GetCustomAttribute<RangeAttribute>();
            var key = $"{id}.{p.Name}";
            var type = p.PropertyType;
            if (type == typeof(bool)) grid.Add(new Toggle(key).Label(label).Bind(() => (bool)p.GetValue(model)!, v => p.SetValue(model, v)));
            else if (type == typeof(string)) grid.Add(TextInput.Create(key).Label(label).Bind(() => (string?)p.GetValue(model) ?? "", v => p.SetValue(model, v)));
            else if (type == typeof(Rgb)) grid.Add(new ColorPicker(key).Label(label).Bind(() => (Rgb)p.GetValue(model)!, v => p.SetValue(model, v)));
            else if (type == typeof(int)) grid.Add(new NumberInput<int>(key, range == null ? int.MinValue : Convert.ToInt32(range.Minimum),
                range == null ? int.MaxValue : Convert.ToInt32(range.Maximum), 1).Label(label).Bind(() => (int)p.GetValue(model)!, v => p.SetValue(model, v)));
            else if (type == typeof(double) || type == typeof(float))
            {
                double Read() => Convert.ToDouble(p.GetValue(model));
                void Set(double value) => p.SetValue(model, Convert.ChangeType(value, type));
                if (range is null) grid.Add(new NumberInput<double>(key, -double.MaxValue, double.MaxValue, .1).Label(label).Bind(Read, Set));
                else
                {
                    var min = Convert.ToDouble(range.Minimum);
                    var max = Convert.ToDouble(range.Maximum);
                    grid.Add(new Slider(key, min, max, (max - min) / 100).Label(label).Bind(Read, Set));
                }
            }
            else if (type.IsEnum && Enum.IsDefined(type, p.GetValue(model)!))
                grid.Add(new Select(key).Options(Enum.GetNames(type)).Label(label).Bind(() => p.GetValue(model)!.ToString()!, v => p.SetValue(model, Enum.Parse(type, v))));
        }
        return grid;
    }
    public void Draw(Frame frame, Rect area)
    {
        var y = 0;
        foreach (var field in fields)
        {
            if (field.Id == frame.Input.Focused) offset = Math.Clamp(offset, Math.Max(0, y + Math.Min(area.Height, field.Height) - area.Height), y);
            y += field.Height;
        }
        offset = Math.Min(offset, Math.Max(0, Height - area.Height));
        y = area.Y - offset;
        foreach (var field in fields)
        {
            var slot = new Rect(area.X, y, area.Width, field.Height);
            if (slot.Intersect(frame.Canvas.Clip).IsEmpty)
            {
                if (field.CanFocus) frame.Input.Register(field.Id, slot, field);
            }
            else frame.Widget(field, slot);
            y += field.Height;
        }
    }
}
