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
    private readonly List<(string Gesture, ShortcutKey[] Keys)> alternatives = [];
    public int Priority { get; private set; }
    public Command WithPriority(int priority) { Priority = priority; return this; }
    public Command Alternate(string shortcut)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortcut);
        alternatives.Add((shortcut, shortcut.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ShortcutKey.Parse).ToArray()));
        return this;
    }
    internal int Bindings => alternatives.Count + 1;
    internal ShortcutKey[] Binding(int i) => i == 0 ? Keys : alternatives[i - 1].Keys;
    public string? Hint(Func<string, bool>? forwarded = null)
    {
        if (Gesture is { Length: > 0 } main && forwarded?.Invoke(main) != false) return main;
        foreach (var other in alternatives) if (forwarded?.Invoke(other.Gesture) != false) return other.Gesture;
        return null;
    }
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
    internal readonly Command[] Prioritized;
    private readonly List<ShortcutKey> prefix = [];
    private double expires;
    private string? owner;
    public IReadOnlyList<Command> Commands => items;
    public CommandMap(params Command[] commands)
    {
        items = commands.ToArray();
        Prioritized = items.OrderByDescending(c => c.Priority).ToArray();
        if (items.Select(c => c.Id).Distinct(StringComparer.Ordinal).Count() != items.Length)
            throw new ArgumentException("Command IDs must be unique.", nameof(commands));
    }
    public Command this[string id] => items.First(c => c.Id == id);
    public string Help() => string.Join(Environment.NewLine, items.Select(c => $"{c.Gesture,-18}{c.Label}"));
    public CommandPalette Palette(string id) => new(id, items);
    public Menu Menu(string id) => new(id, items);
    public IEnumerable<Command> Complete(string prefix, string? group = null) => items.Where(c =>
        (c.Group == null || c.Group == group) && c.CanExecute && (c.Id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
        c.Label.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))).OrderByDescending(c => c.Priority);

    public IEnumerable<(string First, string Second)> Conflicts()
    {
        for (int i = 0; i < items.Length; i++)
        for (int j = i + 1; j < items.Length; j++)
        {
            var first = items[i]; var second = items[j];
            if (first.Group != second.Group) continue;
            bool conflict = false;
            for (int a = 0; !conflict && a < first.Bindings; a++)
            for (int b = 0; !conflict && b < second.Bindings; b++)
            {
                var one = first.Binding(a); var two = second.Binding(b);
                int n = Math.Min(one.Length, two.Length);
                conflict = n > 0 && one.AsSpan(0, n).SequenceEqual(two.AsSpan(0, n));
            }
            if (conflict) yield return (first.Id, second.Id);
        }
    }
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
            for (int binding = 0; binding < command.Bindings; binding++)
            {
                var keys = command.Binding(binding);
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
    /// <summary>Highest priority first; skip a long entry instead of losing all later hints.</summary>
    public void CommandBar(Rect row, CommandMap map, Func<string, bool>? forwarded = null, string id = "commands")
    {
        int x = row.X;
        foreach (var cmd in map.Prioritized)
        {
            if (!cmd.CanExecute || cmd.Group != null && cmd.Group != Input.FocusedGroup) continue;
            var gesture = cmd.Hint(forwarded);
            if (gesture == null) continue;
            var label = $"{gesture} {cmd.Label}";
            int w = DisplayText.Width(label);
            if (x + w > row.Right) continue;
            var slot = new Rect(x, row.Y, w, 1).Intersect(row);
            var name = $"{id}:{cmd.Id}";
            var state = Control(name, slot);
            Input.Describe(name, "Button", label);
            cmd.Bind(this);
            if (state.Activated) cmd.TryExecute();
            Text(slot, label, state.Hovered || state.Focused ? Theme.Accent : Theme.Primary);
            x += w + 2;
        }
    }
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
