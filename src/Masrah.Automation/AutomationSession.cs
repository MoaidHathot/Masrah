using System.Text.Json;
using Masrah.Testing;

namespace Masrah.Automation;

public sealed record AutomationPolicy(bool AllowInput = false, bool ExposeValues = false, bool ExposeScreen = false,
    Func<SemanticNode, bool>? AllowTarget = null);

public sealed record Selector(string? Id = null, Role? Role = null, string? Label = null, string? Within = null, int? Nth = null);

/// <summary>Single-owner local development session. The supplied stage is exclusively driven by this session.</summary>
public sealed class AutomationSession : IAsyncDisposable
{
    private readonly StageTest test;
    private readonly AutomationPolicy policy;
    private readonly SemaphoreSlim gate = new(1, 1);
    private bool closed;
    public AutomationSession(Stage stage, AutomationPolicy? permissions = null, int width = 100, int height = 30)
    {
        if (stage.Live) throw new ArgumentException("Supply a fresh, dedicated stage.", nameof(stage));
        ValidateSize(width, height);
        policy = permissions ?? new();
        test = StageTest.Create(stage).WithValues(policy.ExposeValues).WithSize(width, height);
        test.Timeout = TimeSpan.Zero;
        test.Render();
    }
    private static void ValidateSize(int w, int h)
    {
        if (w is < 1 or > 512 || h is < 1 or > 256) throw new ArgumentException("Expected 1..512 columns and 1..256 rows.");
    }
    private Locator Locate(Selector selector)
    {
        var result = test.Locate(selector.Role, selector.Label, selector.Id);
        if (selector.Within != null) result = result.Within(test.GetById(selector.Within));
        return selector.Nth is int index ? result.Nth(index) : result;
    }
    private object Public(SemanticNode node) => new
    {
        node.Id,
        node.ParentId,
        Role = node.Role.ToString(),
        node.Label,
        State = node.State.ToString(),
        node.Bounds,
        Actions = node.Actions.ToString(),
        Value = policy.ExposeValues && !node.Is(SemanticState.Sensitive) ? node.Value : null,
        Description = node.Description
    };
    private string Describe() => JsonSerializer.Serialize(test.Tree.Nodes.Where(n => n.Visible).Select(Public));
    private async Task<string> Run(Func<Task<string>> action, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (test.Stage.NeedsRedraw && !test.Stage.QuitRequested) test.Render();
            return await action().ConfigureAwait(false);
        }
        finally { gate.Release(); }
    }
    public Task<string> TreeAsync(CancellationToken token = default) => Run(() => Task.FromResult(Describe()), token);
    public Task<string> ScreenAsync(CancellationToken token = default) => Run(() =>
    {
        if (!policy.ExposeScreen || test.Tree.HasSensitiveContent) throw new InvalidOperationException("Screen access is disabled or contains protected controls.");
        return Task.FromResult(test.Text);
    }, token);
    public Task<string> WaitForAsync(Selector selector, int milliseconds = 2000, CancellationToken token = default) => Run(async () =>
    {
        if (milliseconds is < 0 or > 30000) throw new ArgumentOutOfRangeException(nameof(milliseconds));
        var node = await Locate(selector).WaitForAsync(timeout: milliseconds.Milliseconds(), token: token).ConfigureAwait(false);
        return JsonSerializer.Serialize(Public(node));
    }, token);
    public Task<string> ActAsync(string action, Selector selector, string? value = null, CancellationToken token = default) => Run(() =>
    {
        if (!policy.AllowInput || test.Stage.QuitRequested) throw new InvalidOperationException("This session does not accept input.");
        if (value?.Length > 16384) throw new ArgumentException("Input too long.");
        var target = Locate(selector);
        var node = target.Node;
        if (node.Is(SemanticState.Sensitive) || node.Is(SemanticState.Disabled) || policy.AllowTarget?.Invoke(node) == false)
            throw new InvalidOperationException("This control is not available for interaction.");
        switch (action)
        {
            case "click": target.Click(); break;
            case "fill": target.Fill(value ?? ""); break;
            case "type":
                if ((node.Actions & SemanticAction.Edit) == 0) throw new InvalidOperationException("Target must be editable.");
                target.Focus(); test.Paste(value ?? ""); break;
            case "check": target.Check(); break;
            case "uncheck": target.Uncheck(); break;
            case "select": target.Select(); break;
            case "press":
                var key = ShortcutKey.Parse(value ?? "");
                target.Press(key.Key, key.Modifiers); break;
            default: throw new ArgumentException("Unknown action.");
        }
        return Task.FromResult(Describe());
    }, token);
    public Task<string> ResizeAsync(int columns, int rows, CancellationToken token = default) => Run(() =>
    {
        if (!policy.AllowInput) throw new InvalidOperationException("Resize is disabled.");
        ValidateSize(columns, rows); test.WithSize(columns, rows).Render(); return Task.FromResult(Describe());
    }, token);
    public async ValueTask DisposeAsync()
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try { if (!closed) { closed = true; test.Stage.EndSession(); } }
        finally { gate.Release(); }
    }
}
