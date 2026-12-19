namespace Masrah.Elm;

public static class Application
{
    public static Application<TModel, TMessage> Create<TModel, TMessage>(TModel initial) where TMessage : notnull => new(initial);
}

/// <summary>One immutable model per state. Dispatch enqueues; only the stage owner invokes the reducer.</summary>
public sealed class Application<TModel, TMessage>(TModel initial) : Scene where TMessage : notnull
{
    private sealed record Delivery(Application<TModel, TMessage> Owner, CancellationToken Lifetime, TMessage Message);
    private sealed record Failure(Application<TModel, TMessage> Owner, CancellationToken Lifetime, Exception Error);
    private sealed record Travel(Application<TModel, TMessage> Owner, bool Back);
    private Func<TModel, TMessage, TModel>? reduce;
    private Action<Frame, TModel, Action<TMessage>>? view;
    private Action<InputEvent, Action<TMessage>>? input;
    private Func<TModel, TMessage, Action<TMessage>, CancellationToken, Task>? effect;
    private Func<TModel, Action<TMessage>, CancellationToken, Task>? initialize;
    private Action<Exception>? errorHandler;
    private readonly List<TModel> undo = [], redo = [];
    private int limit;
    private CancellationTokenSource? lifetime;
    private ModelTrace? trace;
    private Action<TMessage> dispatch = null!;
    internal bool Replaying { get; set; }
    public TModel Model { get; private set; } = initial;
    public Exception? Error { get; private set; }
    public bool CanUndo => undo.Count != 0;
    public bool CanRedo => redo.Count != 0;
    public Application<TModel, TMessage> Update(Func<TModel, TMessage, TModel> update) { reduce = update; return this; }
    public Application<TModel, TMessage> View(Action<Frame, TModel, Action<TMessage>> draw) { view = draw; return this; }
    public Application<TModel, TMessage> View(Func<TModel, Action<TMessage>, IWidget> compose) => View((f, m, d) => f.Render(compose(m, d)));
    public Application<TModel, TMessage> Input(Action<InputEvent, Action<TMessage>> onInput) { input = onInput; return this; }
    public Application<TModel, TMessage> Init(Func<TModel, Action<TMessage>, CancellationToken, Task> init) { initialize = init; return this; }
    public Application<TModel, TMessage> Effect(Func<TModel, TMessage, Action<TMessage>, CancellationToken, Task> run) { effect = run; return this; }
    public Application<TModel, TMessage> OnError(Action<Exception> handle) { errorHandler = handle; return this; }
    public Application<TModel, TMessage> Record(ModelTrace recording) { trace = recording; return this; }
    public Application<TModel, TMessage> WithHistory(int capacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(capacity);
        limit = capacity; return this;
    }
    public Stage CreateStage() => Masrah.Stage.Create().WithMouse().AddScene(this);
    public Task<int> RunAsync(CancellationToken token = default) => CreateStage().RunAsync(token);

    public override void Enter()
    {
        if (reduce == null || view == null) throw new InvalidOperationException("Configure Update and View before entering an application.");
        if (trace != null) { Stage.WithSemantics(); Stage.FrameCompleted += Capture; }
        Renew();
        if (!Replaying && initialize != null) _ = Execute(initialize, Model, dispatch, lifetime!.Token);
    }
    private void Renew()
    {
        Cancel();
        lifetime = new();
        var token = lifetime.Token;
        dispatch = message => { if (!Replaying && !token.IsCancellationRequested) Stage.Post(new Delivery(this, token, message)); };
    }
    private void Cancel()
    {
        if (lifetime == null) return;
        lifetime.Cancel(); lifetime.Dispose(); lifetime = null;
    }
    public override void Leave()
    {
        if (trace != null) Stage.FrameCompleted -= Capture;
        Cancel();
    }
    private void Capture(Frame f) => trace!.EndFrame(f);
    public void Dispatch(TMessage message)
    {
        if (Stage == null) throw new InvalidOperationException("Register this application with a stage first.");
        if (lifetime == null) { if (!Replaying) Stage.Post(new Delivery(this, default, message)); }
        else dispatch(message);
    }
    public void Undo() => Stage.Post(new Travel(this, true));
    public void Redo() => Stage.Post(new Travel(this, false));
    private void TravelTo(bool back)
    {
        var from = back ? undo : redo;
        if (from.Count == 0) return;
        trace?.Travel(back);
        Renew();
        (back ? redo : undo).Add(Model);
        Model = from[^1]; from.RemoveAt(from.Count - 1);
    }
    private async Task Execute(Func<TModel, Action<TMessage>, CancellationToken, Task> run, TModel model, Action<TMessage> send, CancellationToken token)
    {
        try { await run(model, send, token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) { if (!token.IsCancellationRequested) Stage.Post(new Failure(this, token, ex)); }
    }
    private void Fail(Exception ex)
    {
        Error = ex;
        trace?.Crash(ex);
        if (!Replaying) errorHandler?.Invoke(ex);
    }
    public override void OnInput(InputEvent e)
    {
        if (!Replaying) input?.Invoke(e, dispatch);
    }
    public override void OnMessage(object e)
    {
        if (Stage.QuitRequested) return;
        switch (e)
        {
            case Travel t: if (t.Owner == this) TravelTo(t.Back); return;
            case Failure f: if (f.Owner == this && !f.Lifetime.IsCancellationRequested) Fail(f.Error); return;
            case Delivery d: if (d.Owner == this && !d.Lifetime.IsCancellationRequested) Apply(d.Message); return;
            case TMessage m: Apply(m); return;
        }
    }
    private void Apply(TMessage message)
    {
        trace?.Message(message);
        try
        {
            var next = reduce!(Model, message);
            if (limit > 0 && !EqualityComparer<TModel>.Default.Equals(next, Model))
            {
                if (undo.Count >= limit) undo.RemoveAt(0);
                undo.Add(Model); redo.Clear();
            }
            Model = next; Error = null;
            if (!Replaying && effect != null)
                _ = Execute((m, send, token) => effect(m, message, send, token), next, dispatch, lifetime!.Token);
        }
        catch (Exception ex) { Fail(ex); }
    }
    public override void Draw(Frame f)
    {
        try { view!(f, Model, dispatch); }
        catch (Exception ex) { Fail(ex); }
        if (Error != null) f.Text(f.Bounds.Row(f.Bounds.Height - 1), $"Application error: {Error.GetType().Name}", f.Theme.Danger);
    }
}
