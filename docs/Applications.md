# Applications and diagnostics · 0.6.0-alpha.1

The [manifest](../tools/package-ids.txt) contains the package IDs. Add the charting library with `dotnet add package Masrah.Charts --version 0.6.0-alpha.1`. Run either tool with the .NET 10 SDK or newer using `dnx Masrah.Pulse@0.6.0-alpha.1` or `dnx Masrah.DevTools@0.6.0-alpha.1`.

For custom owner loops and the consumer verification matrix, see [Consumer migration decisions](ConsumerMigration.md).

## Start with a shell

```csharp
using Masrah;

var app = MasrahApp.Create().Title("Operations").Theme(Themes.Aurora, Themes.Noir);
app.PageView("queue", "Queue", (f, area) => f.Text(area, "Ready"))
   .PageView("settings", "Settings", (f, area) => f.Text(area, "F4 changes theme"))
   .Commands(Command.Create("save", "Save", () => app.Notify("Saved")).Shortcut("Ctrl+S"));
return await app.RunAsync();
```

`F1` opens searchable commands, `F4` changes theme and `F6` cycles pages even when the sidebar folds away. Pass a control ID as `initialFocus` to `PageView`. `RememberNavigation(load, store)` accepts callbacks for an application-owned page ID. `Build()` returns the underlying Stage for rendering, drivers, cancellation and testing. Use `Frame.Canvas` for direct rendering inside the supplied rectangle.

The `Masrah.State` package includes `Masrah.Reactive` for tracking synchronous reads on the owner thread. `State.Create(value, history: 32)` enables `Undo` and `Redo`. `State.Compute` and `State.Where` cache results until their inputs change. `State.Batch` coalesces observer callbacks. Use one `Observation` per independent cache and dispose it when its owner leaves. A tracked read subscribes only to the dependencies used on the last pass. `State.Observe(stage)` invalidates the stage; the terminal writer diffs cells. Collections should be replaced on change.

```csharp
using Masrah;
using Masrah.Reactive;

var count = State.Create(0, history: 8);
using var total = State.Compute(() => $"Count {count.Value}");
var stage = Stage.Create();
using var view = State.Observe(stage);
stage.Draw(f => {
    if (f.Button("increment", f.Bounds.Row(0, 3), "Increment")) count.Value++;
    view.Track(() => f.Text(f.Bounds.Row(4), total.Value));
});
return await stage.RunAsync();
```

For Generic Host applications reference `Masrah.Extensions.Hosting` and `Microsoft.Extensions.Hosting`. Register `builder.Services.AddMasrah(sp => sp.GetRequiredService<Dashboard>().Build())` where `Build` returns a `MasrahApp`. Register the dashboard and background services using normal DI. Configure `Masrah:Fps`, `Masrah:Theme` and `Masrah:Mouse` before startup. Localization services are registered. Workers can inject the singleton `Stage` and post messages. Route logs to a non-console provider while the terminal is leased. Closing the loop stops the host.

## Pulse

```sh
dotnet run -c Release --project examples/Pulse -- --record runtime.jsonl
dotnet run -c Release --project examples/Pulse -- --replay runtime.jsonl
dotnet run -c Release --project examples/Pulse -- --otlp examples/Pulse/sample.jsonl
dnx Masrah.Pulse@0.6.0-alpha.1 -- --pid 12345
dnx Masrah.Pulse@0.6.0-alpha.1 -- --listen 4318
```

The Runtime and Collections pages measure Pulse by default. Pass the PID of a local .NET application to monitor it using System.Runtime EventCounters via EventPipe. The target must permit diagnostics. External GC collection and allocation counters accumulate from attachment. The runtime clock and output timestamps use seconds and UTC, respectively.

For OpenTelemetry use a Collector file exporter (newline-delimited JSON), or set `OTEL_EXPORTER_OTLP_PROTOCOL=http/json` and `OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:4318` on an exporter supporting JSON. `--listen 4318` binds only to IPv4 loopback. POST `application/json` to `/v1/logs`, `/v1/traces` or `/v1/metrics`; gzip is supported. The limit is 1 MiB per decoded export and 16 queued exports; overload returns 429. Pulse reads gauges, sums, histogram means, log records and spans, and recognizes .NET JSON console logs. It retains 600 recent samples per series, at most 128 metric keys and 600 event rows.

`--record` creates a new file of runtime samples; the Collector owns its own history. `F2` pauses sampling, `F6` changes pages, `F7` changes Collector metrics and `F8` exports a local runtime report. On charts use arrows to inspect and zoom, Page Up/Down to pan, `Home` to reset. Search the sample log or Collector records by typing into the filter.

Reuse `SeriesChart` across draws and update its backing lists. Pass input to `Handle` and draw into the same rectangle. `Plots` includes normalized heatmaps, histogram bins and bars, candles, waterfalls, gauges, Gantt intervals and dependencies, weighted trees and flame graphs, and node/edge diagrams. Geographic mode projects longitude/latitude onto an equirectangular plane; callers supply the map data. Supply `target` for indexed hit testing.

`GeoMap` includes the public-domain [Natural Earth 1:110m land dataset](https://www.naturalearthdata.com/) (regenerate using `tools/import-coastlines.ps1`). Use `View.Handle` for cursor-centered zoom and panning. `ScatterChart` plots XY samples in specified data bounds; `NetworkLayout.Step` applies deterministic spring forces to unpositioned nodes. `MarketChart` aggregates OHLCV quotes when multiple ticks occupy a column and exposes selected quotes to keyboard and pointer users.

## DevTools and WebStage

To inspect an opt-in local session, start `dnx Masrah.Playground@0.6.0-alpha.1 -- station --devtools demo` in one terminal and `dnx Masrah.DevTools@0.6.0-alpha.1 -- --attach demo` in another. In your own application reference Masrah.Testing and use `await using var feed = Inspection.Share(stage, "demo");` before `stage.RunAsync()`. This creates a same-user, one-way local named pipe. The preview shares visible text, bounds, animation names, timings and control identifiers. Mark private areas `SemanticState.Sensitive` to suppress the whole frame's text and tree. The viewer holds a rolling 90-frame history. Disconnecting the viewer leaves the application running.

```sh
dotnet run -c Release --project tools/DevTools -- forms --split
dotnet run -c Release --project tools/DevTools -- soundings --replay capture.json --compare previous.json
dotnet run -c Release --project examples/WebStage
```

DevTools creates the selected Playground exhibit locally. Use the same exhibit and configuration for both traces. Left/right steps, Home rewinds, Space plays, up/down selects semantic elements, D highlights cell changes, and S compares two traces or Unicode and ASCII. Backward seeks reconstruct the scene from frame zero. Allocation counts include the test writer and replay harness. `Spotlight.Profiling` enables routing, animation requests and stage timings without an overlay. `CanvasCapture` stores an independent cell copy, images, hit targets and writer counters for custom loops. `Differences` compares cells; check `Images`, `Hotspots` and `Stats` independently.

WebStage starts with Soundings. Switch to Lanterns of Acre or Prism Relay, or expand **Developer guide** for live .NET component previews, palette and viewport changes, copyable code, benchmark reports and method search. Adaptive mode changes Soundings resolution after 90 measured ticks. WebGL blocks is opt-in and falls back to the text canvas on context loss. Publish with `dotnet publish examples/WebStage -c Release -o artifacts/webstage`; serve the resulting `wwwroot` as a static site. For GitHub Pages, choose GitHub Actions as the source and dispatch **Interactive documentation** on main.

## Rendering and verification

`Masrah.Creative` provides distance fields, gradient meshes, blend functions, tiled textures, noise, shadow tests and tile atlases. `VectorArt.Svg` accepts static SVG shapes, paths including Béziers and arcs, compound fills, inherited solid paints, inline styles and transforms. It does not run scripts, open external URLs or implement a browser CSS engine.

`Masrah.ThreeD` supports parent-first joint poses for cutouts and skinned meshes, material animation via `World3D.Time`, distance ranges, optional backface culling, atmospheric scattering and ray-tested directional shadows for small scenes. Use `SmoothNormals()` and `Shading.Phong` for per-pixel lighting. `Shading.MetallicRoughness` supports GGX lighting with normal, base color, occlusion, emission and metallic/roughness maps.

`MeshReader.GltfScene`, `GltfBuffers` and `Glb` read triangle scenes with hierarchy, sparse accessors, normalized attributes, morphs and four-influence skins. Texture lookup is a callback accepting a glTF texture index. Set `world.Animation = 0` and assign `world.Time` in seconds before drawing to sample a clip. Supported interpolation: LINEAR, STEP, CUBICSPLINE. The renderer uses opaque RGB textures and the first UV set; it does not implement all glTF extensions or arbitrary primitive modes.

`dotnet run -c Release --project tools/FrameProbe -- --report artifacts/performance.json` records P50/P95/P99 CPU-side frame costs, allocation, output volume, encoder cost, package sizes and process peak working set. `node tools/terminal-tests/verify.mjs --tools` measures Pulse startup through the emulator and input to first PTY output. Results are machine dependent. Compare the same SDK, architecture, thermal conditions and driver. CI retains the reports; no timing threshold is enforced.

Use `dotnet run -c Release --project tools/FrameProbe -- --soak 3600 artifacts/soak.jsonl` for one hour of continuous rendering and resizing. This deliberately runs without pacing. It records managed heap and working set once per second; compare several collection cycles rather than inferring a leak from cumulative allocations.
