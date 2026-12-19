using System.Collections.ObjectModel;

namespace Masrah;

/// <summary>A submission snapshot, keyed by control ID. Disabled fields are omitted.</summary>
public sealed class FormValues : ReadOnlyDictionary<string, object?>
{
    internal FormValues(IEnumerable<FormField> fields) : base(fields.Where(x => x.Enabled)
        .ToDictionary(x => x.Id, x => x.UntypedValue, StringComparer.Ordinal))
    { }
    public T Get<T>(string id) => (T)this[id]!;
    public string Text(string id) => Get<string>(id);
    public bool Flag(string id) => Get<bool>(id);
}

public static class MasrahForm
{
    public static Form Create(string title) => Form.Create(title);
}

/// <summary>Reusable form. Validation begins on submit and results are applied by the UI loop.</summary>
public sealed class Form : IWidget
{
    private readonly string title;
    private readonly List<IWidget> children = [];
    private readonly List<FormField> fields = [];
    private readonly HashSet<string> ids = new(StringComparer.Ordinal);
    private Button? primary;
    private Func<FormValues, CancellationToken, Task>? action;
    private Attempt? pending;
    private int offset;
    private bool submit;
    private FormField? invalid;
    private Form(string title) => this.title = title;
    public static Form Create(string title = "") => new(title);
    public int Width { get; private set; } = 56;
    public int Height { get; private set; } = 3;
    public bool Busy => pending is { Cancelled: false };
    public string? Error { get; private set; }
    public FormValues? Result { get; private set; }
    public event Action<FormValues>? Submitted;

    public Form WithWidth(int columns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        Width = columns;
        return this;
    }

    public Form Add(IWidget widget)
    {
        ArgumentNullException.ThrowIfNull(widget);
        if (Busy) throw new InvalidOperationException("Cannot change a form during submission.");
        if (widget is Button { IsPrimary: true } && primary is not null)
            throw new ArgumentException("A form can have only one primary button.", nameof(widget));
        if (widget is Control c && !ids.Add(c.Id)) throw new ArgumentException($"Duplicate form field: {c.Id}", nameof(widget));
        if (widget is FormField field) fields.Add(field);
        if (widget is Button { IsPrimary: true } button) primary = button;
        children.Add(widget);
        Height = checked(Height + widget.Height + 1);
        return this;
    }

    public Form Text(string id, string label, bool required = false, string placeholder = "")
    {
        var field = TextInput.Create(id).Label(label).Placeholder(placeholder);
        return Add(required ? field.Required() : field);
    }
    public Form Password(string id, string label) => Add(TextInput.Password(id).Label(label));
    public Form Multiline(string id, string label, int rows = 4) => Add(TextInput.Multiline(id, rows).Label(label));
    public Form Select(string id, string label, IEnumerable<string> options) => Add(Masrah.Select.Create(id).Label(label).Options(options));
    public Form Confirm(string id, string label) => Add(Checkbox.Create(id).Label(label));
    public Form OnSubmitAsync(Func<FormValues, CancellationToken, Task> callback) { action = callback; return this; }
    public Form SubmitButton(string label, string id = "submit") => Add(Button.Primary(label, id));
    public void Submit() => submit = true;
    public void Cancel()
    {
        submit = false;
        var attempt = pending;
        pending = null;
        attempt?.Cancel();
    }

    /// <summary>Run as a standalone prompt. Escape, cancellation or redirected I/O returns null.</summary>
    public async Task<FormValues?> SubmitAsync(string label = "Submit", CancellationToken cancellationToken = default)
    {
        if (primary is null) SubmitButton(label);
        Result = null;
        try
        {
            await Stage.Create().WithMouse().Draw(f =>
            {
                f.Center(this);
                if (Result is not null) f.Quit();
            }).RunAsync(cancellationToken).ConfigureAwait(false);
            return Result;
        }
        finally { Cancel(); }
    }

    public void Draw(Frame f, Rect area)
    {
        using var region = f.Semantics?.Group($"$form:{f.Semantics.Nodes.Count}", title, area, Role.Form,
            Busy ? SemanticState.Busy : SemanticState.None);
        foreach (var field in fields)
        {
            field.RefreshBinding();
            if (field is TextInput && field.Enabled && f.Input.Activated(field.Id)) submit = true;
        }
        if (primary is not null && f.Input.Activated(primary.Id)) submit = true;
        if (invalid is not null && (invalid.Error is null || !invalid.Enabled))
        {
            invalid = null;
            Error = null;
        }
        if (pending is not null || submit) Pump(f);

        var body = f.Panel(area, title);
        var viewport = body.Row(0, body.Height - 1);
        var y = 0;
        foreach (var child in children)
        {
            if (child is Control c && c.Id == f.Input.Focused)
            {
                offset = Math.Clamp(offset, Math.Max(0, y + Math.Min(child.Height, viewport.Height) - viewport.Height), y);
                break;
            }
            y += child.Height + 1;
        }
        offset = Math.Min(offset, Math.Max(0, Height - 3 - viewport.Height));
        y = viewport.Y - offset;
        f.Canvas.PushClip(viewport);
        try
        {
            foreach (var child in children)
            {
                var slot = new Rect(viewport.X, y, viewport.Width, Math.Min(child.Height, viewport.Height));
                y += child.Height + 1;
                // Keep offscreen fields in tab order, but never create offscreen hit regions.
                if (slot.Intersect(f.Canvas.Clip).IsEmpty)
                {
                    if (child is Control { CanFocus: true } c && (child != primary || !Busy)) f.Input.Register(c.Id, slot, c);
                    continue;
                }
                if (child is Button { IsPrimary: true } button) button.Paint(f, slot, !Busy);
                else if (child is FormField field) field.DrawBound(f, slot);
                else f.Widget(child, slot);
            }
        }
        finally { f.Canvas.PopClip(); }
        var status = body.Row(body.Height - 1);
        if (Error is not null) f.Text(status, Error, f.Theme.Danger);
        else if (Busy) f.Text(status, pending!.Command is null ? "Validating..." : "Submitting...", f.Theme.Accent);
    }

    private void Pump(Frame f)
    {
        if (pending is { Cancelled: true }) Cancel();
        var start = submit && !Busy && primary?.Enabled != false;
        submit = false;
        if (start)
        {
            invalid = null;
            Result = null;
            Error = null;
            foreach (var field in fields) field.Error = null;
            pending = new Attempt(fields, f.SceneToken);
        }
        if (pending is not { } attempt) return;
        if (attempt.Cancelled || attempt.Command is null && attempt.IsStale(fields)) { Cancel(); return; }
        try
        {
            if (attempt.Command is null)
            {
                if (!attempt.Checks.IsCompleted) { f.RedrawAfter(25.Milliseconds()); return; }
                var errors = attempt.Checks.GetAwaiter().GetResult();
                for (var i = 0; i < fields.Count; i++)
                {
                    fields[i].Error = errors[i];
                    if (errors[i] is not null) invalid ??= fields[i];
                }
                if (invalid is not null)
                {
                    Error = invalid.Error;
                    f.Input.Focus(invalid.Id);
                    Finish(attempt);
                    return;
                }
                attempt.Command = primary?.InvokeAsync() ?? Task.CompletedTask;
            }
            if (pending != attempt) return;
            if (!attempt.Command.IsCompleted) { f.RedrawAfter(25.Milliseconds()); return; }
            attempt.Command.GetAwaiter().GetResult();
            if (!attempt.ActionStarted && action is not null)
            {
                attempt.ActionStarted = true;
                attempt.Command = action(attempt.Values, attempt.Token);
                if (pending != attempt) return;
                if (!attempt.Command.IsCompleted) { f.RedrawAfter(25.Milliseconds()); return; }
                attempt.Command.GetAwaiter().GetResult();
            }
        }
        catch (Exception ex)
        {
            Error = ex is OperationCanceledException ? null : ex.Message;
            Finish(attempt);
            return;
        }
        Finish(attempt);
        Result = attempt.Values;
        Submitted?.Invoke(Result);
    }

    private void Finish(Attempt attempt)
    {
        pending = null;
        attempt.Dispose();
    }

    // Capture values and revisions together. Tasks never update focus, draw or publish
    // results off the UI loop; a late completion cannot submit an edited form.
    private sealed class Attempt : IDisposable
    {
        private readonly CancellationTokenSource source;
        private readonly int[] revisions;
        public FormValues Values { get; }
        public CancellationToken Token => source.Token;
        public bool Cancelled => source.IsCancellationRequested;
        public Task<string?[]> Checks { get; }
        public Task? Command { get; set; }
        public bool ActionStarted { get; set; }

        public Attempt(List<FormField> fields, CancellationToken lifetime)
        {
            source = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            Values = new(fields);
            revisions = new int[fields.Count];
            var checks = new Task<string?>[fields.Count];
            for (var i = 0; i < fields.Count; i++)
            {
                var field = fields[i];
                revisions[i] = field.Revision;
                checks[i] = field.Enabled ? Check(field, Token) : Task.FromResult<string?>(null);
            }
            Checks = Task.WhenAll(checks);
        }

        private static async Task<string?> Check(FormField field, CancellationToken token) =>
            await field.CheckAsync(token).ConfigureAwait(false);

        public bool IsStale(List<FormField> fields)
        {
            for (var i = 0; i < fields.Count; i++)
                if (fields[i].Revision != revisions[i] || fields[i].Enabled != Values.ContainsKey(fields[i].Id)) return true;
            return false;
        }

        public void Cancel()
        {
            source.Cancel();
            _ = ObserveAsync(Command ?? Checks);
            Dispose();
        }
        private static async Task ObserveAsync(Task task) => await task.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        public void Dispose() => source.Dispose();
    }
}
