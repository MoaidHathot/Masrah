# Building an interactive workspace

The core package contains input, forms, commands, scene lifetime and terminal transport. Add `Masrah.Workspaces` for data grids, multi-pane layouts and editors. Keep objects outside `Draw`. The new widgets implement the existing `IWidget` contract and can be placed directly with `f.Widget`.

```csharp
using Masrah;
using Masrah.Workspaces;

var text = new RichTextEditor("document");
var log = new LogViewer("log", capacity: 2000);
var commands = new CommandMap(
    Command.Create("inspect", "Count characters", () => log.Append($"Length: {text.Buffer.Text.Length}"))
        .Shortcut("Ctrl+G").When(() => !text.Buffer.IsEmpty));
var workspace = Dock.Create()
    .Bottom(new Toolbar("actions", commands))
    .Add(new SplitPane("log-width", Edge.Right, 32, log) { Minimum = 16, Reserve = 20, HideBelow = 58 })
    .Fill(text);
return await Stage.Create().WithMouse().WithMotion(MotionPolicy.InteractionOnly)
    .EnableDiagnostics().Draw(f => { f.UseCommands(commands); f.Render(workspace); }).RunAsync();
```

## Input order and commands

1. The opt-in F12 inspector can intercept picking; otherwise `Stage.Intercept` gets first refusal. Controls registered during the previous draw receive events in arrival order. A focused editor can consume its editing keys. Modal handlers own input until closed.
2. A scene calls `f.UseCommands(map)` once per draw. Unhandled shortcuts use that map. Plain typing in an editor is protected. `InGroup("editor")` scopes a keybinding to a focus group; a local binding wins over a global binding. `Shortcut("Ctrl+K S")` accepts a sequence, with a one-second gap limit. A complete match wins over a prefix. Remap with `map["inspect"].Shortcut("F6")`. Some terminals cannot distinguish every modified key.
3. Remaining keys reach the stage defaults, diagnostic bindings, scene and `f.Input.Events`. Override the raw intercept only when that priority is intentional.

`map.Menu(id)`, `map.Palette(id)`, `f.Button(id, area, command)`, `f.ShortcutBar(area, map)` and `Toolbar` use the same actions. `map.Help()` lists bindings. `TryExecute` checks the predicate and busy flag. Filter the palette by substring or ordered subsequence. `ContextMenu` opens at right-click or Shift+F10. Render popups last, in parent-to-child order. The top popup owns focus. Escape unwinds one level at a time.

```csharp
using (f.Input.Scope("editor", spatial: true, trap: false, tabOrder: 10))
{
    f.Widget(editor, area);
}
```

The scope does not namespace IDs. Lower tab order values come first, followed by registration order. Arrow keys move spatially only if the focused control declines them. `f.Draggable(id, area)` returns press, double-click, displacement, selection and release state. `f.Input.Drag(id).DropTarget` is the physical hit even when the source owns capture. Custom handlers can implement `CapturesPointer` for movement outside their own bounds. `StageTest.Drag` sends a full press/move/release gesture.

## Layout and editing

| Widget | Use |
| --- | --- |
| `Grid` | `Track.Fixed` and `Track.Fill`, row/column spans, gap, start/center/end alignment and mirrored column placement. |
| `Flex` | Integer-cell bases, grow/shrink weights and min/max constraints. Wraps by preferred width. |
| `Responsive`, `Constrained` | Choose compact/wide content by available width. Center within maximums or preserve a physical aspect ratio. |
| `Dock`, `SplitPane` | Consume edges in declaration order. Drag the separator or move it with arrows; Enter or double-click collapses it. |
| `Overlay`, `FloatingWindow` | Ordered layers; drag title to move and bottom corner to resize. For modal behavior use a dialog. |
| `DataGrid<T>` | Supply `GridColumn<T>` definitions with readers and optional writers/comparers. Enter edits, Enter commits, Escape cancels. Space/header click sorts, Shift+left/right or drag adjusts width. `Filter` and `Sort` build source index arrays only on request. Set `Key` to preserve identity across replacement lists. |
| `LogViewer` | Bounded ring, `Append`, `Filter`, `FindNext`. Scroll away to suspend following, End to resume. |
| `RichTextEditor` | Soft-wrapped display and grapheme selection. `Buffer` exposes `TextField` editing; `Highlight` receives logical string offsets. |
| `ComboBox` | Local options or a cancellable async search. Enter commits; Escape restores. Dispose when done. |
| `Slider`, `RangeSlider`, `NumberInput<T>` | Drag or adjust with arrows; Space switches range endpoints. Enter edits a number, Escape abandons it. |
| `DatePicker`, `TagInput`, `ColorPicker` | Arrow and Page navigation for dates; comma-separated tags; RGB/HSV sliders and hexadecimal paste. |
| `PropertyGrid.For(model)` | Maps public, writable bool/string/int/float/double/Rgb and defined enum properties. Supports `Range`, `DisplayName`, `ReadOnly` and `Browsable`. Use `new PropertyGrid().Add(field)` for explicit control. |
| `Stepper`, `Paginator`, `Breadcrumbs`, `ReorderList<T>` | Guard steps with `CanMove`, subscribe to page/path changes, drag or Shift+arrow to reorder. |

## Async work and navigation

Create a persistent `Operation<TRequest,TResult>` with a callback `(request, progress, token) => Task<TResult>`. On a search change call `_ = search.Start(query, f)`. Read one `search.State` per draw. `Debounce` waits for a quiet interval; `Throttle` sets minimum start spacing. Starting again cancels the previous request; late results cannot replace the current run. `Cancel`, `Retry`, `Error`, progress and scene cancellation are built in. The callback starts on the caller until its first await. Put expensive synchronous work on a worker, do not retain the frame, and keep UI mutations on the owner loop. Use `Stage.Post` for semantic results. `Command.Async` uses the same lifetime and busy handling.

For a lossless stream use `Feed<T>.PumpAsync(source, f.Wake, f.SceneToken)` once and `feed.Drain(log.Append)` in Draw. The bounded channel applies backpressure. A progress value instead overwrites its predecessor. See [Archive](../src/Masrah.Playground/Demos/Archive.cs) and [Studio](../src/Masrah.Playground/Demos/MasrahStudio.cs).

Register screens via `AddScene<T>()` or lazy `RegisterScene(() => new Editor())`. From an active scene `stage.Push<Editor>()` adds history, `Back()` and `Forward()` restore focus, `PushAsync<Editor, string>()` returns a task completed by `stage.Return("result")`. Back cancels outstanding result requests. Don't synchronously block the UI loop waiting. `CanLeave` can reject history changes and Escape, allowing an unsaved-work dialog. Direct `NavigateTo` resets history. Use `RunInlineAsync(rows)` for a short keyboard-driven region in shell scrollback.

## Text and accessibility

Use `Themes.HighContrast` or `Themes.ColorSafe`, and supply text labels in addition to color. `f.Input.Describe(id, role, label)` attaches a semantic label; `stage.Input.LinearText()` gives a plain reading-order summary of registered controls. Password fields report only the label and protected status. `MotionPolicy.None` suppresses decorative control motion independently of application updates; `--no-motion` retains the traditional paused start.

Terminal widths differ. `Canvas.WidthPolicy` can override the cell count of a non-ASCII grapheme (0–2). Measure custom content with the same policy. `Grid.RightToLeft` mirrors the layout. For terminals that don't reorder text themselves, reference `Masrah.Globalization` and call `frame.Rtl(row, text)` or `Bidi.Visual(text, Direction.Auto)`. The adapter uses the OS ICU implementation for paragraph order, mirroring and optional Arabic presentation forms. `Bidi.Available` indicates availability. Without ICU the fallback is sanitized logical order. Keep editable text logical; this adapter is for presentation, not visual-order cursor movement or terminal-specific screen-reader integration.
