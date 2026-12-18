namespace Masrah;

public sealed partial class Stage
{
    private sealed record Visit(Scene Scene, string? Focus, Type? Result = null, Action<object?>? Return = null, Action? Cancel = null);
    private readonly Stack<Visit> back = new(), forward = new();
    private string? nextFocus;
    public bool CanGoBack => back.Count != 0;
    public bool CanGoForward => forward.Count != 0;
    /// <summary>Guard history changes and default Esc exit, e.g. open an unsaved edits dialog and return false.</summary>
    public Func<bool>? CanLeave { get; set; }

    public bool Push<T>(Transition? effect = null) where T : Scene => Push(typeof(T), effect, null, null, null);

    /// <summary>Completes on Return; backing out cancels. Await off the UI loop and Post the result.</summary>
    public Task<TResult> PushAsync<T, TResult>(Transition? effect = null) where T : Scene
    {
        var result = new TaskCompletionSource<TResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!Push(typeof(T), effect, typeof(TResult), value => result.TrySetResult((TResult)value!), () => result.TrySetCanceled()))
            result.TrySetCanceled();
        return result.Task;
    }

    private bool Push(Type type, Transition? effect, Type? result, Action<object?>? done, Action? cancel)
    {
        var scene = Resolve(type);
        if (pending != null || current is null || scene == current || CanLeave?.Invoke() == false) return false;
        back.Push(new(current, Input.Focused, result, done, cancel));
        forward.Clear();
        pending = (scene, effect);
        Invalidate();
        return true;
    }

    public bool Back(Transition? effect = null) => Move(back, forward, effect, null, null);
    public bool Forward(Transition? effect = null) => Move(forward, back, effect, null, null);
    public bool Return<T>(T value, Transition? effect = null) => Move(back, forward, effect, typeof(T), value);
    private bool Move(Stack<Visit> from, Stack<Visit> to, Transition? effect, Type? result, object? value)
    {
        if (pending != null || current is null || !from.TryPeek(out var visit)) return false;
        if (result != null && result != visit.Result) throw new InvalidOperationException("Unexpected navigation result type.");
        if (CanLeave?.Invoke() == false) return false;
        from.Pop();
        if (visit.Result == null) to.Push(new(current, Input.Focused));
        else forward.Clear();
        nextFocus = visit.Focus;
        pending = (visit.Scene, effect);
        if (result == null) visit.Cancel?.Invoke(); else visit.Return!(value);
        Invalidate();
        return true;
    }

    private void ResetHistory()
    {
        while (back.TryPop(out var item)) item.Cancel?.Invoke();
        forward.Clear();
        nextFocus = null;
    }
}
