# Semantic UI, testing and automation

Available since `0.4.0-alpha.1`. The default live loop does not build a tree. `WithSemantics()`, F12 inspection, explicit recording and `StageTest` request it. Try these from the repository root:

```sh
dotnet run -c Release --project src/Masrah.Playground -- patchwork --tree
dotnet run -c Release --project src/Masrah.Playground -- station --linear
dotnet run -c Release --project examples/CueList
```

## Describe a screen

`stage.Input.Semantics` exposes the last completed tree. `Root`, `Nodes`, `Find(id)`, `Validate()`, `Outline()` and `Announcements()` provide hierarchical, indexed and reading-order views. Save `Root` if you need a previous frame: the tree's flat list is reused. Coordinates are clipped cells, not pixels. Focused, checked, selected, disabled, hidden, sensitive, invalid, expanded, busy and modal state are distinct. A modal hides the rest of the screen from queries. Only visible rows of virtual controls are described. Scroll to reveal more.

```csharp
var stage = Stage.Create().WithSemantics().Draw(f =>
{
    using var region = f.Region("review", "Review", f.Bounds, Role.Group);
    var row = f.Bounds.Row(0);
    var state = f.Control("pin", row);
    f.Text(row, state.Focused ? "> Bookmark" : "  Bookmark");
    f.Semantics?.Describe("pin", Role.Button, "Bookmark", description: "Pin this revision");
    f.Announce("status", f.Bounds.Row(2), "Ready");
});
```

`Frame.Text` stays a low-level draw operation. Use `Announce`, `Text.Create`, or explicit `Semantics.Add` for meaningful text. Standard fields, buttons, switches, form groups, menus, tabs, lists, tables, trees, dialogs and the data grid supply metadata while rendering. For a custom view, give each child a stable ID and map `controlId` and `index` to the actual registered hit region. See [Patchwork's implementation](../examples/Patchwork/ReviewSemantics.cs). `Group` is scoped to the `using` block; it does not alter control IDs. A region marked `SemanticState.Sensitive` protects its descendants. Avoid putting private data into labels, node IDs or messages.

## Drive the real controls

```csharp
using Masrah;
using Masrah.Testing;

var form = Form.Create("Reservation").Text("name", "Guest", required: true)
    .Confirm("mail", "Send confirmation").SubmitButton("Reserve");
var test = StageTest.Create(f => f.Center(form)).WithSize(90, 30);
var reservation = test.GetByRole(Role.Form, "Reservation");
reservation.GetByLabel("Guest").Fill("Mira");
reservation.GetByRole(Role.Checkbox).Check();
reservation.GetByRole(Role.Button, "Reserve").Click();
```

Locators are live queries. Actions re-resolve against the latest frame, require one match and check the topmost hit before clicking. Scope with `Within(parent)`, chain `GetByRole`, or explicitly disambiguate with `Nth(0)` or `Nth(-1)`. Ordinary field values are omitted unless the owner requests `WithValues()`; protected fields never publish values. `GetByText` matches semantic labels. Use the original `StageTest.ExpectVisible(string)` to search raw canvas text.

- `Click`, `DoubleClick`, `Press`, `Type`, `Fill` and `Focus` send input or focus through the application. `Check`/`Uncheck` and `Select` check the existing state before changing it. `Select("Light")` opens a choice control and chooses its visible option.
- `ExpectVisible`, `ExpectHidden`, `ExpectEnabled`, `ExpectDisabled`, `ExpectChecked`, `ExpectSelected`, `ExpectFocused`, `ExpectText`, `ExpectCount`, and `ExpectState` advance virtual time up to `test.Timeout`. `ExpectStyle` examines all cells of the locator's bounds. `WaitForAsync` and `ClickAsync` yield for external producers and accept cancellation. Do not concurrently drive the same test from another thread.
- Failures include the current tree. `CaptureFailures(directory)` opts into ANSI and outline artifacts. To add PNG, use `test.CaptureFailures(directory, (stream, canvas) => Png.Write(stream, canvas.Raster()))` with `using Masrah.Export;` from `Masrah.Creative`. Automatic artifacts are suppressed when protected content is registered. For exact comparisons use [approved snapshots](Controls.md#regression-tests-and-replay).

## Development automation

The `Masrah.Testing` package includes `Masrah.Automation` for dedicated headless sessions over a stage supplied by the application. The default policy permits structure and waits. Input, values and screen access are separate opt-ins. The optional `AllowTarget` predicate restricts the directly targeted node. It is not a sandbox for the actions your application exposes. Mark private custom handlers `Sensitive` and keep fixture data separate from real user data. A single owner serializes tool calls. Dispose the session to cancel scene work.

`Masrah.Mcp` uses the official .NET MCP SDK. It takes an automation session and serves it over stdio or explicit streams. To run the example, build once and start the DLL directly so the protocol owns stdout:

```sh
dotnet build examples/CueList -c Release
dotnet examples/CueList/bin/Release/net10.0/CueList.dll --mcp --allow-input
```

The sample only enables mutation with `--allow-input`. Omit that argument for inspection alone. Example MCP client configuration (substitute the absolute path):

```json
{
  "mcpServers": {
    "cue-list": {
      "command": "dotnet",
      "args": ["/absolute/path/to/CueList.dll", "--mcp", "--allow-input"]
    }
  }
}
```

Tools: `tree`, `screen`, `wait_for`, `resize`, `click`, `check`, `uncheck`, `select`, `press`, `type`, `fill`. A selector can combine `id`, `role`, `label`, `within` (ancestor ID) and `nth`. For example `check` takes `{"target":{"role":"Checkbox","label":"Arm next cue","within":"composer"}}`. `fill` takes `{"target":{"id":"name"},"value":"Overture"}`. Click `add`, then wait for `cue-1`. [The protocol test](../tools/terminal-tests/verify-mcp.mjs) performs this sequence and verifies policy denials.

## Compiler diagnostics

`Masrah.Analyzers` is a development-only Roslyn package. Reference it with `PrivateAssets="all"`. It uses semantic symbols to check C# draw methods, inline draw callbacks and inline Elm reducers. Rules are conservative local checks, not a proof of thread safety or determinism.

| ID | Check |
| --- | --- |
| MAS001 | Creating a stateful control on a draw path instead of retaining it |
| MAS002 | Duplicate constant control ID within one unconditional block |
| MAS003 | Known synchronous file, wait, console or sleep operations during draw |
| MAS004 | Assigning a frame or a borrowed surface/canvas to a field or property |
| MAS005 | Reading animation time without a visible scheduling call (informational) |
| MAS006 | Wall clock, unseeded randomness or new GUIDs in inline Elm updates |
| MAS007 | Empty or null constant label on a control |
| MAS008 | Capturing UI buffers in known worker lambdas or parallel shaders |

The editor fixes can insert a redraw request for a frame parameter and replace an empty literal label with a constant ID. Timing, ownership and business-logic changes require human decisions. The smoke build deliberately compiles a duplicate ID and verifies the resulting MAS002 diagnostic from the packaged analyzer.
