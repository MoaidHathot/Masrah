namespace Masrah;

public readonly record struct ShortcutKey(ConsoleKey Key, ConsoleModifiers Modifiers = 0)
{
    public static ShortcutKey Parse(string value)
    {
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        ConsoleModifiers modifiers = 0;
        foreach (var part in parts.AsSpan(0, parts.Length - 1))
            modifiers |= part.ToUpperInvariant() switch
            {
                "CTRL" or "CONTROL" => ConsoleModifiers.Control,
                "SHIFT" => ConsoleModifiers.Shift,
                "ALT" => ConsoleModifiers.Alt,
                _ => throw new FormatException($"Unknown modifier: {part}")
            };
        var name = parts[^1];
        if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
        if (!Enum.TryParse<ConsoleKey>(name, true, out var key) || !Enum.IsDefined(key) || key == ConsoleKey.None)
            throw new FormatException($"Unknown key: {name}");
        return new(key, modifiers);
    }
}

/// <summary>Shared by menus, palettes, buttons and shortcut maps. Configure once before registration.</summary>
public sealed record Command(string Label, Action Execute)
{
    private Func<bool>? enabled;
    private Operation<int, bool>? operation;
    private CancellationToken token;
    private Action? wake;
    public string Id { get; init; } = Label;
    public string? Group { get; private set; }
    public string? Gesture { get; private set; }
    internal ShortcutKey[] Keys { get; private set; } = [];
    public bool Busy => operation?.IsRunning == true;
    public Exception? Error => operation?.Error;
    public bool CanExecute => !Busy && (enabled?.Invoke() ?? true);
    public static Command Create(string id, string label, Action execute) => new(label, execute) { Id = id };
    public static Command Async(string id, string label, Func<CancellationToken, Task> execute)
    {
        var job = new Operation<int, bool>(async (_, _, ct) => { await execute(ct).ConfigureAwait(false); return true; });
        return new(label, () => _ = job.Start(0)) { Id = id, operation = job };
    }
    public Command When(Func<bool> predicate) { enabled = predicate; return this; }
    public Command InGroup(string name) { Group = name; return this; }
    public Command Shortcut(string? text)
    {
        Keys = string.IsNullOrWhiteSpace(text) ? [] : text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ShortcutKey.Parse).ToArray();
        Gesture = text;
        return this;
    }
    internal void Bind(Frame f)
    {
        if (operation != null) (token, wake) = (f.SceneToken, f.Wake);
    }
    public bool TryExecute()
    {
        if (!CanExecute) return false;
        if (operation is null) Execute();
        else _ = operation.Start(0, token, wake);
        return true;
    }
    public void Cancel() => operation?.Cancel();
}

/// <summary>One map per screen. More specific focus-group bindings win. Exact matches win over longer chords.</summary>
public sealed class CommandMap
{
    private readonly Command[] items;
    private readonly List<ShortcutKey> prefix = [];
    private double expires;
    private string? owner;
    public IReadOnlyList<Command> Commands => items;
    public CommandMap(params Command[] commands)
    {
        items = commands.ToArray();
        if (items.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new ArgumentException("Command IDs must be unique.", nameof(commands));
    }
    public Command this[string id] => items.First(c => c.Id == id);
    public string Help() => string.Join(Environment.NewLine, items.Select(c => $"{c.Gesture,-18}{c.Label}"));
    public CommandPalette Palette(string id) => new(id, items);
    public Menu Menu(string id) => new(id, items);
    internal void Reset() => prefix.Clear();
    internal void Bind(Frame f) { foreach (var item in items) item.Bind(f); }
    internal bool Handle(KeyInput input, FrameInput focus, double now)
    {
        // Preserve typing, but keep non-text actions such as F3 and F6 available
        // after a focused editor has had first refusal.
        if (focus.Editing && !input.Control && !input.Alt && input.Key is not (>= ConsoleKey.F1 and <= ConsoleKey.F24))
        { Reset(); return false; }
        if (now > expires || focus.Focused != owner) Reset();
        owner = focus.Focused;
        var key = new ShortcutKey(input.Key, input.Modifiers);
        while (true)
        {
            Command? exact = null;
            var partial = false;
            foreach (var command in items)
            {
                var keys = command.Keys;
                if (keys.Length <= prefix.Count || keys[prefix.Count] != key || command.Group != null && command.Group != focus.FocusedGroup) continue;
                var i = 0;
                while (i < prefix.Count && keys[i] == prefix[i]) i++;
                if (i != prefix.Count || !command.CanExecute) continue;
                if (keys.Length > i + 1) partial = true;
                else if (exact == null || command.Group != null) exact = command;
            }
            if (exact != null) { Reset(); return exact.TryExecute(); }
            if (partial) { prefix.Add(key); expires = now + 1; return true; }
            if (prefix.Count == 0) return false;
            Reset();
            if (key.Key == ConsoleKey.Escape) return true;
        }
    }
}

public sealed partial class Frame
{
    internal CommandMap? Commands { get; private set; }
    public void UseCommands(CommandMap commands)
    {
        Commands = commands;
        commands.Bind(this);
    }
    public bool Button(string id, Rect area, Command command)
    {
        command.Bind(this);
        return Button(id, area, command.Busy ? command.Label + "..." : command.Label, command.CanExecute) && command.TryExecute();
    }
    public void ShortcutBar(Rect row, CommandMap map, string id = "shortcuts")
    {
        var x = row.X;
        foreach (var command in map.Commands)
        {
            if (command.Group != null && command.Group != Input.FocusedGroup) continue;
            var label = command.Gesture is null ? command.Label : $"{command.Gesture} {command.Label}";
            var width = DisplayText.Width(label);
            if (x + width > row.Right) break;
            var slot = new Rect(x, row.Y, width, 1).Intersect(row);
            var state = Control($"{id}:{command.Id}", slot, enabled: command.CanExecute);
            command.Bind(this);
            if (state.Activated) command.TryExecute();
            Text(slot, label, !command.CanExecute ? Theme.Muted : state.Focused || state.Hovered ? Theme.Accent : Theme.Primary);
            x += width + 2;
        }
    }
}
