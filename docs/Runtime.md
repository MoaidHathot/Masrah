# Application runtime and drivers

## Model → update → view

Reference the `Masrah.State` package and import `Masrah.Elm` for typed applications. State belongs in immutable model values. The reducer runs on the stage owner loop. Dispatch enqueues rather than calling the reducer recursively.

```csharp
using Masrah;
using Masrah.Elm;

var counter = Application.Create<int, int>(0)
    .WithHistory(64)
    .Update((value, delta) => value + delta)
    .View((frame, value, send) =>
    {
        frame.Announce("total", frame.Bounds.Row(0), $"Total: {value}");
        if (frame.Button("more", frame.Bounds.Row(2, 3), "Add")) send(1);
    });
return await counter.RunAsync();
```

`Input` maps unhandled events to messages. `Init` runs on entry. `Effect` receives a snapshot of the updated model, the message, a dispatch callback and a cancellation token. Pass only ordinary data to asynchronous work. The model does not read the clock or initiate I/O. Use the supplied dispatch callback for results so stale work is discarded on leave and history navigation. `Undo()` and `Redo()` enqueue history requests. `OnError` handles application failures; `Error` retains the most recent failure and the default view reports its type.

The [CueList example](../examples/CueList/Program.cs) is both an interactive app and a local MCP fixture. Run the normal interface with `dotnet run -c Release --project examples/CueList`.

### Verified message replay

```csharp
using Masrah;
using Masrah.Elm;
using Masrah.Testing;

static Application<int, int> Create() => Application.Create<int, int>(0)
    .Update((m, n) => m + n)
    .View((f, m, send) => f.Announce("value", f.Bounds, m.ToString()));

var trace = new ModelTrace().Register<int>("delta");
var app = Create().Record(trace);
var test = StageTest.Create(app.CreateStage());
test.Render();
app.Dispatch(3);
test.Advance(1.Seconds());
trace.Save("counter.masrah");
var verified = ModelTrace.Load("counter.masrah").Register<int>("delta").Verify(Create);
verified.ExpectSuccess();
```

The trace stores ordered reducer messages, dimensions, elapsed ticks, visible semantic nodes and failure types. Register each concrete message type before capture and verification. Unregistered messages cannot be replayed. An optional projection passed to `Register` can remove private payloads. Only register messages safe to persist. File saves use create-new, owner-only Unix permissions and a checksum to detect accidental corruption. The checksum is not authentication. Traces should come from a trusted source.

`Verify` feeds the recorded messages to a fresh model, skips `Init` and `Effect`, and stops at the first divergent semantic frame. Inspect `FirstDifference.Step`, `Expected`, `Actual` and `CrashReproduced`. Views still execute, so keep them deterministic and put effects in the effect callback. The comparison is of semantic output; represent important state with meaningful nodes. For low-level graphics and input-driven state use the separate [input replay and visual assertions](Controls.md#regression-tests-and-replay). A model trace is not an input trace.

## Terminal capabilities and keyboard

`doctor --keyboard` queries the terminal. `--probe` requests extra reports on other scenes. XTVERSION, Kitty keyboard flags, mode reports, and a no-display Kitty graphics query supplement device attributes and cell dimensions. The graphics query is avoided under detected tmux and screen. A missing response means unknown. An explicit image selection takes priority; automatic Kitty selection prefers a report over an environment hint. `TerminalReports.ImageSource` distinguishes configured, reported, inferred, unsupported and unknown results. `Mode` exposes raw DECRQM state for synchronized updates, paste and SGR mouse.

Enable `Stage.WithKeyboard()` or `new DisplayOptions { EnhancedKeyboard = true }` for supported terminals. Masrah only pushes enhanced flags after a keyboard reply and pops the mode on teardown. `frame.Input.KeyEvents` reports press, repeat and release. `IsDown` tracks enhanced keys; `Released` applies to this frame. `KeyInput.Flags` retains extra modifiers. Release never activates a button or shortcut. Traditional terminals keep the legacy input behavior. The extra queries and enhanced keyboard are opt-in for applications.

## Masrah.Hosting

`Stage.Create().WithDriver(driver).Draw(...).RunAsync()` supplies the normal frame loop with a host. A driver is a single session. Create a fresh stage and driver per client. Stop the driver or cancel `RunAsync` to release scene resources. `Terminal.Suspend(Action)` temporarily hands the local terminal back to the shell and invalidates the next paint on return.

| Driver | Usage |
| --- | --- |
| `ConsoleDriver` | Full screen by default; pass `inlineRows` for the existing inline host. |
| `HeadlessDriver` | Consume `DriverFrame` inputs with explicit times and geometry, presenting borrowed canvases synchronously. |
| `BrowserDriver` | Call `Send` and `Tick` from the browser thread. Resize and scheduled wakes can paint an otherwise idle scene. See [WebStage](../examples/WebStage/Program.cs). |
| `StreamDriver` | Accept a readable input stream and writable output stream. UTF-8 input, ANSI deltas, bounded geometry, cancellation and optional alternate-screen cleanup. |
| `RemoteDriver` | Wrap a connected duplex stream supplied by your host, for example a managed terminal channel. Forward size changes with `Resize`. The host owns authentication, connection setup and lifetime. |

```csharp
var driver = new RemoteDriver(connectedStream, columns: 100, rows: 30)
    { AlternateScreen = true };
await Stage.Create().WithDriver(driver)
    .Draw(f => f.Text(f.Bounds, "Esc to exit"))
    .RunAsync(disconnected);
```

Streams remain caller-owned unless `leaveOpen: false` is requested. Wait for a write to finish before reusing `AnsiWriter.RenderMemory`'s borrowed bytes. Network hosts should use streams that honor cancellation. The remote adapter accepts already-connected sessions; there is no listener in the core package.
