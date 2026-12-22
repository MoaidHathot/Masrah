namespace Masrah;

/// <summary>A reusable, stateful widget. Create once per screen, with a stable ID.</summary>
public abstract class Control : IWidget, IControlInput
{
    protected Control(string id)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        Id = id;
    }

    public string Id { get; }
    public bool Enabled { get; set; } = true;
    public Theme? Palette { get; set; }
    public virtual int Width => 36;
    public virtual int Height => 1;
    public virtual bool Editing => false;
    public virtual bool CapturesInput => false;
    public virtual bool CapturesPointer => false;
    public virtual bool AcceptsTab => false;
    public virtual bool HandlesCopy => false;
    public virtual bool Sensitive => false;
    public virtual bool CanFocus => Enabled;
    public abstract void Draw(Frame frame, Rect area);
    public virtual bool Handle(InputEvent input, ControlContext context) => false;

    protected ControlState Register(Frame f, Rect area) => f.Control(Id, area, this, CanFocus);
    protected static bool Click(InputEvent e) => e is MouseInput { Kind: MouseKind.Press, Button: 0 };
    protected static bool Activate(InputEvent e) => Click(e) || e is KeyInput { Key: ConsoleKey.Enter or ConsoleKey.Spacebar };

    protected (Rgb Ink, Rgb Paper) Colors(Frame f, ControlState state, bool selected = false)
    {
        var t = Palette ?? f.Theme;
        if (!CanFocus) return (t.Muted, t.Panel);
        if (selected) return (t.Background, state.Focused ? t.Primary : t.Secondary);
        if (state.Focused || state.Hovered) return (t.Primary, t.Surface);
        return (t.Text, t.Panel);
    }
}

public abstract class FormField(string id) : Control(id)
{
    public string Caption { get; protected set; } = id;
    public string? Error { get; internal set; }
    public abstract object? UntypedValue { get; }
    public abstract ValueTask<string?> CheckAsync(CancellationToken token = default);
    internal int Revision { get; set; }
    internal virtual void RefreshBinding() { }
    internal virtual void DrawBound(Frame frame, Rect area) => Draw(frame, area);
}

/// <summary>Shared two-way binding and validation. Rules return null for success.</summary>
public abstract class FormField<T, TSelf>(string id, T initial) : FormField(id) where TSelf : FormField<T, TSelf>
{
    private T value = initial;
    private Func<T>? read;
    private Action<T>? write;
    private List<Func<T, CancellationToken, ValueTask<string?>>>? validators;
    public sealed override object? UntypedValue => Value;
    public T Value
    {
        get => value;
        set => SetValue(value, true);
    }

    protected virtual T Normalize(T next) => next;
    protected virtual bool IsEmpty(T item) => item is null or false || item is string text && string.IsNullOrWhiteSpace(text);

    private void SetValue(T next, bool publish)
    {
        next = Normalize(next);
        if (EqualityComparer<T>.Default.Equals(value, next)) return;
        value = next;
        Revision++;
        Error = null;
        if (publish) write?.Invoke(value);
    }

    public TSelf Label(string label) { Caption = label; return (TSelf)this; }
    public TSelf Bind(Func<T> get, Action<T> set)
    {
        read = get;
        write = set;
        RefreshBinding();
        return (TSelf)this;
    }

    internal override void RefreshBinding()
    {
        if (read is not null) SetValue(read(), false);
    }

    public TSelf Required(string? message = null) => Validate(v => IsEmpty(v) ? message ?? $"{Caption} is required" : null);
    public TSelf Validate(Func<T, string?> rule) => ValidateAsync((v, _) => ValueTask.FromResult(rule(v)));
    public TSelf ValidateAsync(Func<T, CancellationToken, ValueTask<string?>> rule)
    {
        (validators ??= []).Add(rule);
        return (TSelf)this;
    }

    public override async ValueTask<string?> CheckAsync(CancellationToken token = default)
    {
        if (validators is null) return null;
        var snapshot = Value;
        foreach (var rule in validators)
        {
            token.ThrowIfCancellationRequested();
            var error = await rule(snapshot, token).ConfigureAwait(false);
            if (!string.IsNullOrEmpty(error)) return error;
        }
        return null;
    }

    public sealed override void Draw(Frame frame, Rect area)
    {
        RefreshBinding();
        DrawField(frame, area);
    }

    internal sealed override void DrawBound(Frame frame, Rect area) => DrawField(frame, area);

    protected abstract void DrawField(Frame frame, Rect area);
}

public sealed class TextInput : FormField<string, TextInput>
{
    private readonly TextField editor;
    private string placeholder = "";
    public override int Height { get; }
    public override bool Editing => true;
    public bool IsMultiline => editor.Multiline;
    public bool IsPassword => editor.Masked;
    public override bool Sensitive => IsPassword;
    public override bool CapturesPointer => true;

    private TextInput(string id, int maxLength, int rows, bool masked) : base(id, "")
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        Height = checked(rows + 3);
        editor = new TextField(maxLength, rows > 1) { Masked = masked };
    }

    public static TextInput Create(string id, int maxLength = 2048) => new(id, maxLength, 1, false);
    public static TextInput Password(string id, int maxLength = 256) => new(id, maxLength, 1, true);
    public static TextInput Multiline(string id, int rows = 4, int maxLength = 16384)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 2);
        return new(id, maxLength, rows, false);
    }
    public TextInput Placeholder(string text) { placeholder = text; return this; }
    public TextInput ValidateUrl(string? error = null) => Validate(text => string.IsNullOrWhiteSpace(text) ||
        Uri.TryCreate(text, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.Host.Length > 0
        ? null : error ?? "Enter an HTTP or HTTPS URL");

    protected override string Normalize(string next)
    {
        if (next != editor.Text) editor.Set(next);
        return editor.Text;
    }

    public override bool Handle(InputEvent input, ControlContext context)
    {
        if (!((IControlInput)editor).Handle(input, context)) return false;
        Value = editor.Text;
        return true;
    }

    protected override void DrawField(Frame f, Rect area) => f.DrawField(Id, area, editor, Caption, placeholder,
        Error is null, CanFocus, this, Palette ?? f.Theme);
}

public sealed class Button : Control
{
    private Func<Task>? action;
    private Task? pending;
    private Button(string id, string label, bool primary) : base(id) => (Label, IsPrimary) = (label, primary);
    public static Button Create(string id, string label) => new(id, label, false);
    public static Button Primary(string label, string id = "submit") => new(id, label, true);
    public string Label { get; set; }
    public bool IsPrimary { get; }
    public override int Height => 3;
    public override bool CanFocus => Enabled && pending is null;
    public Button OnClick(Action click) => OnClick(() => { click(); return Task.CompletedTask; });
    public Button OnClick(Func<Task> click) { action = click; return this; }
    internal Task InvokeAsync() => action?.Invoke() ?? Task.CompletedTask;
    internal bool Paint(Frame f, Rect area, bool enabled) => f.DrawButton(Id, area, Label, enabled && CanFocus, Palette ?? f.Theme);

    public override void Draw(Frame frame, Rect area)
    {
        if (Paint(frame, area, true)) pending = InvokeAsync();
        if (pending is null) return;
        if (pending.IsCompleted)
        {
            var completed = pending;
            pending = null;
            completed.GetAwaiter().GetResult();
        }
        frame.RedrawAfter(TimeSpan.FromMilliseconds(25));
    }
}
