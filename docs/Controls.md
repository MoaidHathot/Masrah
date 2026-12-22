# Controls and forms

Create control objects once, outside `Draw`. Keep IDs unique on the screen and stable across draws. `Stage` handles keyboard input and bracketed paste. Use `.WithMouse()` for hover, clicks and wheel events in terminals with mouse reporting. A control's `Palette` overrides the stage theme. `Enabled = false` removes a control from tab order and hit testing.

| [Reel Club](../src/Masrah.Playground/Demos/ScreeningRoom.cs) | [King Street](../src/Masrah.Playground/Demos/Station.cs) |
| --- | --- |
| ![Form with a live preview](forms.png) | ![Table, tabs, menu and chart](station.png) |

## A form in an existing application

```csharp
using Masrah;

var captions = true;
var form = Form.Create("Screening")
    .Add(TextInput.Create("video").Label("Video URL").Required().ValidateUrl())
    .Multiline("question", "Question", rows: 2)
    .Add(Select.Create("model").Label("Model").Options("Small", "Large"))
    .Add(RadioGroup.Create("detail").Label("Detail").Options("Brief", "Full"))
    .Add(Checkbox.Create("captions").Label("Include captions").Bind(() => captions, v => captions = v))
    .Add(Toggle.Create("lights").Label("Dim lights"))
    .Add(Button.Primary("Queue"));

var message = "";
form.Submitted += data => message = $"Queued {data.Text("video")} with {data.Text("model")}";
return await Stage.Create().WithMouse().Draw(f =>
{
    f.Widget(form, f.Bounds.Row(0, f.Bounds.Height - 1).Center(form.Width, form.Height));
    f.Text(f.Bounds.Row(f.Bounds.Height - 1), message);
}).RunAsync();
```

The form follows focus when taller than its viewport. Tab and Shift+Tab move between controls. Enter in a single-line editor or a primary button submits. In a multiline editor Enter inserts a line; use Ctrl+Enter if the terminal distinguishes it, or tab to the button. Add one primary button at most. Ordinary `Button.Create(id, label).OnClick(...)` actions are independent. `Form.Submit()` requests validation on the next draw.

`Form.Create(...)` (also `MasrahForm.Create(...)`) supports `.Text`, `.Multiline`, `.Password`, `.Select` and `.Confirm` shortcuts. For a standalone console prompt call `await form.SubmitAsync("Queue", cancellationToken)`. This starts its own stage, adds a primary button if needed, and returns `FormValues?` (null on cancellation, exit or a snapshot). Use `f.Center(form)` within an existing stage instead.

Only enabled `FormField` instances added directly to the form participate in validation and submission. Use `result.Get<T>(id)`, `.Text(id)` or `.Flag(id)`. The built-in fields capture string/bool values at submission. Other widgets can appear alongside them; read e.g. `SelectionList.Marked` directly. A password field masks every rendered grapheme and disables undo history. Its value and submission result are still ordinary strings; avoid logging them.

## Validation and asynchronous work

```csharp
var name = TextInput.Create("name").Label("Passenger").Required()
    .Validate(value => value.Length < 2 ? "Enter at least two characters" : null)
    .ValidateAsync(async (value, token) =>
    {
        await Task.Delay(100, token); // replace with your lookup
        return value == "reserved" ? "That name is reserved" : null;
    });
var booking = Form.Create("Booking").Add(name).SubmitButton("Reserve")
    .OnSubmitAsync(async (data, token) =>
    {
        await Task.Delay(100, token); // e.g. persist data.Text("name")
    });
```

Validation runs on submit, in order per field. Return an error string or null. Independent fields may validate concurrently. Keep validators free of UI side effects. Edits cancel pending validation; stale results are discarded. The form highlights errors and focuses the first invalid field. A successful check runs the primary button action, then `OnSubmitAsync`, then `Submitted` on the UI loop. Exceptions surface as `form.Error`. While an action runs, repeated submissions are ignored, and edits affect the next submission. Use `form.Cancel()` if removing a form from the current scene. `Frame.SceneToken` is cancelled on scene changes and live stage exit. Follow [frame ownership](Architecture.md) and use `Stage.Post` for background updates.

## Editing and composition

- `TextInput.Create`, `.Multiline` and `.Password` share `TextField` editing. Length limits count UTF-16 units, respecting grapheme boundaries on truncation. Single-line paste flattens newlines. Multiline text uses explicit newlines and scrolls the cursor into view. Arrow keys move by grapheme; Ctrl+Left/Right move by word. Shift extends selection. Ctrl+A selects all, Ctrl+Z undoes, Ctrl+Y redoes. Home/End move along the line. Paste is provided by the terminal.
- `Checkbox`, `Toggle`, `RadioGroup`, `Tabs` and `Select` expose `.Value`. Use unique nonempty option strings. Arrows move within a group; Enter/Space opens a dropdown, Enter commits, Escape cancels. `SelectionList` accepts `multiple: true`; Space, Enter or click toggles marked row indices. `Menu` invokes a `Command` on activation.
- `Stack.Vertical`, `Stack.Horizontal` and `Panel.Rounded` accept controls as `IWidget` children. Use `.Gap(...)` for spacing. `f.Widget(widget, rect)` clips rendering and hit regions. `f.Render(widget)` fills the stage. The original `f.Field`, `f.Button`, `Widgets.Field` and `Widgets.Button` APIs remain available for immediate-mode and custom terminal hosts.
- Draw a `Dialog` or `CommandPalette` each frame with `f.Center(...)`. Call `.Open()` on demand. Draw nested popups in parent-to-child order; the top popup owns input. Escape closes one level and restores focus. Use `f.Tooltip(id, text)` each draw for hover hints. Call `f.Notify(message, duration)` once for a timed banner. See [Reel Club](../src/Masrah.Playground/Demos/ScreeningRoom.cs).
- See [Workspaces](Workspaces.md) for commands, pointer capture, navigation, focus groups, async work, layout, data grids and richer input.

## Rich content

| Widget | Behavior |
| --- | --- |
| `VirtualList` | Callback for visible rows only. `Resize(count)` after source changes. Arrow, Page, Home/End and wheel navigation. |
| `Table` | Fixed header, fixed or weighted columns, a `(row, column) => text` lookup per visible cell. |
| `TreeView` | Pass `TreeNode` roots. Right expands or enters a branch, Left collapses or goes to the parent. |
| `FileBrowser` | Read-only directory listing. Construct with an initial directory, subscribe to `FileSelected`. Backspace goes up. `Navigate(path)` enumerates synchronously; failed navigation preserves the prior listing and exposes `Error`. |
| `MarkdownView` | Cached wrapping, headings, bullets, quotes, bold/italic, inline/fenced code and HTTP(S) links. A terminal-oriented subset, with plain text for unsupported syntax. |
| [`MarkdownReader`](Markdown.md) (optional `Masrah.Markdown`) | Parsed Markdig document, anchor navigation, galleries, measured tables, selectable text, search, code and custom media. |
| `Chart.Bars`, `Chart.Sparkline` | Live numeric samples, signed values, gaps for non-finite samples and ASCII fallback. |

See [King Street](../src/Masrah.Playground/Demos/Station.cs) for an example with 100,000 departures and one million events.

## Custom controls and tests

`f.Control` registers focus and a clipped hotspot together. Draw your own visuals using the returned state:

```csharp
var state = f.Control("next", area);
f.Text(area, "Next", state.Focused || state.Hovered ? f.Theme.Primary : f.Theme.Text);
if (state.Activated) f.NextTheme();
```

For custom keys implement `IControlInput.Handle` and pass the persistent handler to `f.Control`. Return true for handled input. For multiple hit regions use `f.Input.Register(id, area, handler)` once and `f.Canvas.Register(row, id, index)` per region. `ControlContext.Index` carries the hit payload. `Stage.Intercept` runs before control routing; unhandled events continue to scene callbacks and `f.Input.Events`. `f.Input.Focus(id)` sets focus programmatically. Controls are visited in registration order.

`Masrah.Testing` exercises the same code headlessly. For the form above:

```csharp
var test = Masrah.Testing.StageTest.Create(f => f.Center(form)).WithSize(90, 36);
test.Enter();
test.ExpectFocused("video");
test.Fill("video", "https://example.org/movie");
test.Tab();
test.Type("Which part?");
test.Click("model");
test.Click("model", 1);
test.Click("submit");
Console.WriteLine(form.Result!.Text("model")); // Large
```

`Type` sends key events; `Paste` sends a single paste event. `ClickAt`, `Hover`, `Wheel` and `Render(params InputEvent[])` cover pointer positioning and multi-event batches. `Advance` controls the stage clock; asynchronous user code uses its own clock.

### Regression tests and replay

`StageTest.Drag` emits press, move and release. `ExpectIdle` checks redraw requests and bytes on the next draw; `ExpectChangedCellsBelow(n)` checks the last delta. `ExpectNoOverflow` checks registered bounds and continuation cells; `ExpectNoOverlappingControls` checks different IDs' hit regions. Apply these where the layout is meant to be non-overlapping and fully visible. A scrolling form may deliberately register offscreen fields for Tab order.

```csharp
var trace = new Replay { Seed = 42 };
var original = StageTest.Create<MyScene>();
original.Stage.Observer = trace;
original.Click("go");
original.Advance(1.Seconds());
var reproduced = StageTest.Create<MyScene>();
trace.Play(reproduced);
reproduced.ExpectVisible("Complete");
```

`Replay.Save(stream)` and `Replay.Load(stream)` handle a versioned JSON trace. `Mark` adds explicit application markers to a frame; supply a replay callback to inject fixture data. A seed is metadata for your test to consume. Configure the same environment, initial state and clock-dependent services. Starting with `0.4.0-alpha.1`, ordinary text and paste are redacted by default. Set `RedactText = false` explicitly to include them. Mark custom private editors with `IControlInput.Sensitive`; provide `substitute` when the test needs placeholder input for redacted events. For typed business messages, see [verified model replay](Runtime.md). See also [semantic locators](SemanticTools.md).

Call `app.ExpectSnapshot(path, update: true)` once to write an approved baseline. Normal tests use `app.ExpectSnapshot(path)`. Equal-size mismatches produce `path.diff.png`, including the old and new colors and a red change marker. Use synthetic fixture data for both recordings and screenshots.
