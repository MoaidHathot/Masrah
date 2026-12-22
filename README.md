# Masrah · مسرح

**Make your terminal put on a show.**

*From the peak of Mount Rainier to the depths of Puget Sound, rendered entirely in your terminal.*

![Soundings: a Seattle floatplane crosses Elliott Bay, an orca breaches, and the camera dives below the waves before surfacing under the aurora.](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/examples/Soundings/tour.gif)

**[Soundings](https://github.com/MoaidHathot/Masrah/tree/v0.5.0-alpha.5/examples/Soundings)** is Masrah's flagship demo. Follow a pair of orcas through the kelp, click a floatplane to open its illustrated field guide, or bring in a Seattle rain shower. Stay in **Flight** at night to watch the aurora reflect on the water as orcas breach at different distances. Press **X** to see which cells changed, then **Space** to freeze the scene and watch the delta fall to zero bytes.

Masrah is a .NET 10 library for interactive terminal applications, procedural graphics and animation. Start with a widget, mix in a pixel shader, or take control of the cell buffer. The core has no external runtime package dependencies.

## Run the playground

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or newer, run the [Playground](https://www.nuget.org/packages/Masrah.Playground/0.5.0-alpha.5) directly from NuGet. Soundings starts at a target of 60 FPS. Try a truecolor terminal at 120×40 or larger.

```sh
dnx Masrah.Playground@0.5.0-alpha.5
dnx Masrah.Playground@0.5.0-alpha.5 -- soundings --view flight --night
dnx Masrah.Playground@0.5.0-alpha.5 -- soundings --view waterline --night --rain
dnx Masrah.Playground@0.5.0-alpha.5 -- acre --view port --detail auto --fps 30
```

Try `-- --list` for all exhibits or `-- train` for Midnight Express. From a checkout:

```sh
dotnet run --project src/Masrah.Playground -c Release
dotnet run --project src/Masrah.Playground -c Release -- soundings --view flight --night
```

| Control | Action |
| --- | --- |
| **F1**, then **↑/↓** and **Enter** | Choose an exhibit |
| **[ / ]** | Previous / next exhibit outside interactive control demos |
| **F2** | Open the running exhibit's C# source. Arrows and Page Up/Down scroll. |
| **X / F** | Spotlight: changed-cell heat map / byte counters |
| **Space** | Pause or resume animation |
| **1 / 2 / 3 / T** | Soundings: Flight, Waterline, Dive or toggle the automatic tour |
| **F9** | [Artwork detail](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/Playground.md#adaptive-artwork) in 20 scenes. Use **− / +** to step through levels, **A** for Auto, **H** for maximum detail or cells, then **Enter** to close. |
| **N / R** | Soundings: moving aurora / wind-driven rain |
| **G / C / S** | Soundings: field guide / commands / sonar pulse |
| **P** | Soundings: compare parallel and ordered underwater lighting |
| **R / N / + / −** | Train: rain / sunrise / speed |
| **Esc** | Close an overlay or exit the playground |

Use `--no-motion`, `--no-mouse`, `--ascii`, `--image blocks`, `--fps 24` or `--color 256` as needed. `--film` runs the twenty-second Soundings sequence above; `train --film` runs the original train showcase. Output to a pipe defaults to one escape-free snapshot. `NO_COLOR`, `NO_MOTION`, `REDUCE_MOTION`, `TERM=dumb` and CI are respected.

## Your first stage

In a .NET 10 or newer console app, add the core library:

```sh
dotnet add package Masrah --version 0.5.0-alpha.5
```

For local development you can also reference `src/Masrah/Masrah.csproj` directly. All of the examples below use public APIs.

```csharp
using Masrah;

var greeting = Panel.Rounded(Stack.Vertical(
    BigText.Create("HELLO WORLD").Gradient(Rgb.Cyan, Rgb.Purple).Shimmer(),
    Text.Create("Welcome to Masrah!  /  Esc to exit").Bold(),
    Progress.Bar(0.75).Rainbow().Animated())).Glow().Padding(2);

return await Stage.RunAsync(frame => frame.Center(greeting));
```

Run this [Hello World](examples/HelloWorld/Program.cs) with `dotnet run --project examples/HelloWorld`. The host owns terminal setup, input, resize, animation time, frame pacing and cleanup. Static scenes are drawn on demand. The host and Playground target 60 FPS by default. Use `--fps 30` or `--fps 24` in the Playground for slower terminals.

### Compose a form with an animation

```csharp
using Masrah;

var name = new TextField();
var submitted = "";
return await Stage.Create().WithMouse().WithTheme(Themes.Synthwave).Draw(f =>
{
    var body = f.Panel(f.Bounds.Center(64, 18), "CHECK IN");
    var (form, art) = body.SplitLeft(34, gap: 2);
    var enter = f.Field("name", form.Row(1, 4), name, "Name", "Ada");
    if (f.Button("go", form.Row(7, 3), "Say hello") || enter)
        submitted = $"Hello {name.Text}!";
    f.Text(form.Row(12), submitted, f.Theme.Primary);
    f.Shader(art, static px => Rgb.Lerp(Rgb.Cyan, Rgb.Purple,
        0.5 + 0.5 * Math.Sin(px.UV.X * 12 + px.UV.Y * 5 + px.Time * 2)));
}).RunAsync();
```

`Frame.Field` supports keyboard editing, bracketed paste, mouse positioning and tab focus. Each interactive control gets a stable ID. `Frame.Scroll` clips long content. `Rect.Rows`, `Columns` and `Split` support fixed and weighted tracks.

### Reusable controls and forms

For a complete prompt, compose fields and let the form manage focus, validation and submission:

```csharp
using Masrah;

var result = await Form.Create("Watch a video")
    .Add(TextInput.Create("url").Label("Video").Required().ValidateUrl())
    .Multiline("question", "Question", rows: 2)
    .Select("mode", "Screening", ["Matinee", "Premiere"])
    .Confirm("captions", "Include captions")
    .SubmitAsync("Watch");

if (result is not null) Console.WriteLine(result.Text("url"));
```

To mix controls into a scene, keep the instances and call `f.Center(form)` or `f.Widget(control, area)`. See the [controls guide](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/Controls.md) for two-way binding, async validation, overlays, virtual lists and custom input handling. Run the exhibits from NuGet or the standalone prompt from a clone:

```sh
dnx Masrah.Playground@0.5.0-alpha.5 -- forms
dnx Masrah.Playground@0.5.0-alpha.5 -- station
dotnet run --project examples/Prompt -c Release
```

`Shader` visits pixels in row order. For expensive, independent pixel functions, use `Frame.ParallelShader` or `PixelSurface.ParallelShader`. The callback can run concurrently, so capture immutable inputs and keep drawing commands on the UI thread.

### Keep your own renderer

```csharp
using Masrah;

return await Stage.RunAsync(f =>
{
    var surface = f.Surface(f.Bounds.Width, f.Bounds.Height);
    var pen = new Sketch(surface);
    var cx = surface.Width * (0.5f + 0.3f * MathF.Sin((float)f.Seconds));
    var cy = surface.Height / 2f;
    pen.Ring(cx, cy, 12, 2, f.Theme.Primary.ToVector());
    surface.Glow(cx, cy, f.Theme.Secondary.ToVector(), 14, 0.75f);
    surface.Present(f.Canvas, 0, 0, f.Theme.Background, PixelMode.Quadrants);
    f.Canvas.Text(2, 1, "Hello, terminal", Rgb.White);
    f.RequestNextFrame();
});
```

`PixelSurface.Pixels`, `Row(y)` and the optional `Depth` buffer are available for your own algorithms. `Canvas.Set`, `Text`, `Image`, `Blit` and `Clipped` provide cell-level control. `Frame.Layer` supports transparent buffers and caching. See [the ray tracer](src/Masrah.Playground/Demos/Raytracing.cs) and [the train](examples/NightTrain/City.cs).

### Animation and scene changes

```csharp
var bob = Animate.From(-3).To(3).Over(2.Seconds()).Ease(Easing.SineInOut).PingPong().Forever();
var intro = Timeline.Create()
    .Then("title", Animate.From(0).To(1).Over(500.Milliseconds()))
    .Together("photo", Animate.From(0).To(1).Over(1.Seconds()), 150.Milliseconds());

// Inside Scene.Draw(Frame f):
var y = f.Sample(bob);
var opacity = intro.Sample("photo", f.Seconds);
```

Register your screens with `Stage.Create().AddScene<Start>().AddScene<Results>()`. In a scene call `NavigateTo<Results>(Transitions.Curtains(1.Seconds(), "RESULTS"))`. You can also supply a custom `Composite` delegate. Send work back from another task via `Stage.Post(message)`; `OnMessage` runs on the UI loop. [Studio](examples/Studio/Program.cs) demonstrates an asynchronous workflow, progress, text entry and scene transitions.

### Images

`new RgbImage(width, height, rgb24)` accepts a packed byte buffer. With `Masrah.Imaging.Stb`, use `await StbImage.LoadAsync(path)` from `Masrah.Imaging.Stb` to decode a JPEG or PNG. Keep the image instance and draw it with `f.Image(area, image, ImageFit.Cover, cornerRadius: 1)`.

Native images are negotiated at runtime, including in Windows Terminal 1.22+. Stable Sixel placements survive animation without retransmission. Block, Braille, half-block and ASCII modes work with ordinary fonts. A terminal that cannot report native image support gets character art.

Opt into [adaptive artwork](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/Architecture.md#adaptive-artwork) with `Stage.Create().WithAdaptiveQuality()`. Standard pixel and shader callbacks follow the live frame budget. Use `frame.Artwork(area, draw)` to give an individual canvas region the same treatment. See the [gallery comparison](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/Playground.md#adaptive-artwork).

For a [custom rendering loop](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/ConsumerMigration.md), `Terminal.ActiveImageProtocol` reports the selected transport or `null` for cells. Set `DisplayOptions.AutomaticImages` to restrict negotiation. `Ascii` is strict by default; add `AsciiDecorationsOnly = true` for ASCII art with Unicode document text.

Use `RgbImage.FromSurface(surface)` to capture a procedural drawing at its original sample resolution. For a console report after fullscreen mode, `new AnsiText(display, Console.IsOutputRedirected).Style("Ready", Rgb.Cyan, CellStyle.Bold)` respects the final terminal capabilities and emits plain text when redirected.

## Gallery

| [Ray tracing](src/Masrah.Playground/Demos/Raytracing.cs) | [Multiple Sixel images](src/Masrah.Playground/Demos/Images.cs) |
| --- | --- |
| ![Reflective spheres](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/raytracing.png) | ![Three native images](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/native-images.png) |
| [Vector drawing](src/Masrah.Playground/Demos/SolarSystem.cs) | [Text entry, mouse and focus](src/Masrah.Playground/Demos/Controls.cs) |
| ![Solar system](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/solar-system.png) | ![Box office form](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/widgets.png) |
| [Sprites and layers](src/Masrah.Playground/Demos/Aquarium.cs) | [Source viewer](src/Masrah.Playground/Gallery.cs) |
| ![Aquarium](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/aquarium.png) | ![Live source viewer](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/source.png) |

| [Reel Club · forms](src/Masrah.Playground/Demos/ScreeningRoom.cs) | [King Street · station](src/Masrah.Playground/Demos/Station.cs) |
| --- | --- |
| ![Form with a live preview](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/forms.png) | ![Tabs, table, menu and chart](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/station.png) |

### Lanterns of Acre

Sail into the Old Port at sunset, watch the lamps come on at Khan al-Umdan, and follow the boardwalk through the Templars' Tunnel. Each transition opens through a pointed arch. [See the animated tour and source](examples/Acre).

| Old Port | Khan al-Umdan | Templars' Tunnel |
| --- | --- | --- |
| ![Acre's harbor at sunset](examples/Acre/port.png) | ![Lanterns in the courtyard](examples/Acre/lanterns.png) | ![Ray-cast stone vault](examples/Acre/tunnel.png) |

```sh
dotnet run --project src/Masrah.Playground -c Release -- acre
```

Press `1` / `2` / `3` for a view, `T` for the tour, `N` for night, `L` for lanterns or `G` for postcards. Move the mouse to light the tunnel walls.

### Prism Relay

[Prism Relay](examples/PrismRelay) is an eight-room laser puzzle. Turn mirrors to light every receiver, split beams, and mix red, green and blue to produce white. The first room takes one turn. Can you finish the last one in six?

![Prism Relay optical bench](examples/PrismRelay/bench.png)

```sh
dotnet run --project src/Masrah.Playground -c Release -- prism
```

Click a mirror or use the arrow keys and `Space`. Press `H` for a hint, `U` to undo, `I` for rules and `Enter` after solving. `--level 1` through `--level 8` jump directly to a room.

### Interactive development tools

**[Interactive documentation](https://moaidhathot.github.io/Masrah/)** · Explore high-DPI Soundings, Lanterns of Acre and Prism Relay. Change the theme, resize a component, or edit and run the example C# in your browser. See [Applications and diagnostics](docs/Applications.md).

```sh
dnx Masrah.Pulse@0.5.0-alpha.5
dnx Masrah.DevTools@0.5.0-alpha.5 -- forms --split
```

The published Playground has **32 exhibits**, including the [Folio reader](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/Markdown.md). The development checkout adds [Field Desk and Media Lab](docs/Content.md). Inspect a semantic UI, check terminal capabilities or explore a 3D mesh:

```sh
dnx Masrah.Playground@0.5.0-alpha.5 -- patchwork --tree
dnx Masrah.Playground@0.5.0-alpha.5 -- doctor --keyboard
dnx Masrah.Playground@0.5.0-alpha.5 -- turntable
```

![Turntable: interactive 3D mesh inspector](docs/turntable.png)

Drag to orbit, Shift+drag to pan, and use the wheel to zoom. `W` switches to wireframe, `P` changes projection, `N` picks a mesh, `L` changes the lighting and `F6` cycles rendering modes. Add `--mesh path.stl` to open a model.

From a clone, run `dotnet run -c Release --project examples/CueList` to try the local automation sample. The semantic tree lets tests referencing the Patchwork example operate on specific items by name across layouts:

```csharp
using Masrah;
using Masrah.Examples;
using Masrah.Testing;

var app = StageTest.Create<Patchwork>().WithSize(120, 40);
var history = app.GetByRole(Role.List, "Commit history");
var row = history.GetByRole(Role.ListItem, "feat: stream waveform previews");
row.GetByRole(Role.Checkbox, "Reviewed").Check();
app.GetByRole(Role.Table, "Changed files").GetByRole(Role.Row, "tests/WaveformTests.cs").Select();
app.ExpectVisible("AcceptsAnEmptyBuffer");
```

See [semantic testing and automation](docs/SemanticTools.md), [declarative apps, replay and hosting](docs/Runtime.md) and the [design and measurements](docs/SemanticRoadmap.md).

### Patchwork

[Patchwork](examples/Patchwork) is a keyboard-first local Git review app built with the **published Masrah core API**. Search commits, jump straight to a file, read the colored diff, pin revisions and export a Markdown checklist. It uses a three-pane desk on a wide terminal and a focused pane on compact screens.

![Patchwork review desk](examples/Patchwork/desk.png)

```sh
dnx Masrah.Playground@0.5.0-alpha.5 -- patchwork --repo .
dnx Masrah.Playground@0.5.0-alpha.5 -- patchwork
```

Press `/` to search, `F` to jump to a file, `A` to annotate, Space to mark reviewed, `E` to export or `?` for the keyboard guide. [Watch a real keyboard session](examples/Patchwork/review.gif).

### Build something in the Playground

Try the interactive showcases:

```sh
dnx Masrah.Playground@0.5.0-alpha.5 -- lumina
dnx Masrah.Playground@0.5.0-alpha.5 -- atelier
dnx Masrah.Playground@0.5.0-alpha.5 -- skyport
dnx Masrah.Playground@0.5.0-alpha.5 -- studio
```

| [Lumina · unified commands](src/Masrah.Playground/Demos/Lumina.cs) | [Nightfall Atelier · controls](src/Masrah.Playground/Demos/Atelier.cs) | [Skyport · workspaces](src/Masrah.Playground/Demos/Skyport.cs) |
| --- | --- | --- |
| ![Lighting console](docs/lumina.png) | ![Festival pass designer](docs/atelier.png) | ![Flight operations workspace](docs/skyport.png) |
| Fire a cue with `B`, rebind it with `J`, then try `G F`. | Design a custom festival pass. `F4` advances; `F3` issues it. | Drag the dividers, change a gate, sort the board or dispatch a flight with `F4`. |

From a clone:

```sh
dotnet run --project src/Masrah.Playground -c Release -- workshop
dotnet run --project src/Masrah.Playground -c Release -- studio
dotnet run --project src/Masrah.Playground -c Release -- doctor
```

| [Prism Workshop](src/Masrah.Playground/Demos/PrismWorkshop.cs) | [Masrah Studio](src/Masrah.Playground/Demos/MasrahStudio.cs) |
| --- | --- |
| ![Editor with a light-routing puzzle and tool tray](docs/workshop.png) | ![Keyframe editor with layers, a scene preview and a property inspector](docs/studio.png) |
| Paint an optical circuit, press `T` to test it, share its `PR1:` code. | Drag an actor, scrub the timeline, set a keyframe with `K`. `F6` saves projects, GIFs and runnable C# source. |
| [Flight Deck](src/Masrah.Playground/Demos/FlightDeck.cs) | [Circuit City](src/Masrah.Playground/Demos/CircuitCity.cs) |
| ![Flight through a low-poly valley](docs/flight.png) | ![An isometric neighborhood powered by turbines](docs/circuit-city.png) |
| Steer through the gates. `W`/`S` change speed, `V` switches to wireframe. | Build homes and turbines. Keep the power on while growing the town. |

Also try `observatory` (5,000 selectable stars), `afterglow` (synthesized spectrum), `switchyard` (rail dispatcher), `workbench` (sprite editor), `archive` (offline handbook) and `backstage` (live resource monitor). `F12` opens the layout, event and timing inspector. `--list` shows everything, including the original exhibits. [Explore the controls](docs/Playground.md) or [run Soundings, Lanterns of Acre and Prism Relay in WebAssembly](examples/WebStage).

![WebStage running the high-DPI Soundings renderer](docs/webstage.png)

## Markdown reader · Folio

Try the embedded Gallery or open a local document. Press **/** to search, **V** for colored source, **i** for [live editing](docs/Markdown.md#editing-a-local-document), **w** to toggle reading width, or **v** to inspect an image. The [responsive gallery](docs/Markdown.md#wide-terminals) fills a wide pane and stacks in a narrow one.

```sh
dnx Masrah.Playground@0.5.0-alpha.5 -- markdown
dnx Masrah.Playground@0.5.0-alpha.5 -- markdown --document README.md
```

The optional [Masrah.Markdown](https://www.nuget.org/packages/Masrah.Markdown/0.5.0-alpha.5) package adds a Markdig-backed reader to your own app. For text highlighting, diagrams, animated media and typeset equations, see the [readmd integration and measurements](https://github.com/MoaidHathot/Masrah/blob/v0.5.0-alpha.5/docs/Markdown.md).

![Folio showing two native screenshots inside a Markdown table](https://raw.githubusercontent.com/MoaidHathot/Masrah/v0.5.0-alpha.5/docs/folio.png)

## Content controls · development checkout

Try a 10,000-record logbook with a live widget, switch to a side-by-side diff, watch streamed messages, run a host-defined notebook cell or edit the source. **F3–F7** switch tabs. **F12** explains repaint costs.

```sh
dotnet run -c Release --project src/Masrah.Playground -- desk
dotnet run -c Release --project examples/MediaLab
dotnet run -c Release --project tools/DevTools -- compatibility
```

[API guide, protocol notes, benchmarks and verification](docs/Content.md)

## Packages

| Package | Purpose |
| --- | --- |
| `Masrah` | Terminal driver, UTF-8 diff writer, graphics, animation, layouts, widgets, scenes and Spotlight |
| `Masrah.Imaging.Stb` | Optional raster decoding via StbImageSharp |
| `Masrah.Testing` | Headless frame, input and clock harness; test-framework independent |
| `Masrah.Playground` | DNX / .NET tool, command `masrah`; includes the C# source for every exhibit |
| [`Masrah.Workspaces`](docs/Workspaces.md) | Dock layouts, flex/grid, split panes, editors, property grids and data tools |
| [`Masrah.Creative`](docs/Creative.md) | Particle pools, effects, animation clips, spectrum analysis, presentations and cues |
| [`Masrah.ThreeD`](docs/Creative.md#3d) | Software triangle renderer, picking and mesh readers |
| [`Masrah.Export`](docs/Creative.md#export) | Animated GIF, SVG, self-contained HTML, rasterization and asciicast v2 |
| [`Masrah.Globalization`](docs/Workspaces.md#text-and-accessibility) | Optional system ICU adapter for visual-order text and Arabic shaping |
| [`Masrah.Markdown`](docs/Markdown.md) | Markdig document reader, responsive tables, visual text mapping, image slots, selection and editing |
| [`Masrah.Documents`](docs/Content.md) | Development: editor, language service bridge, diff, chat and notebook controls |
| [`Masrah.Media`](docs/Content.md) | Development: Skia, HarfBuzz, animation, SVG, diagrams, mathematical labels and PDF |
| [`Masrah.Clipboard`](docs/Content.md) | Development: explicit native clipboard operations, local providers and OSC 52 |
| [`Masrah.Templates`](docs/Development.md#starter-projects) | Six `dotnet new` projects with a headless self-test |

Runtime and developer packages:

| Package | Purpose |
| --- | --- |
| `Masrah.Elm` | Typed models, reducers, cancellable effects, history and verified message traces |
| `Masrah.Hosting` | Console, headless, browser, stream and remote drivers |
| `Masrah.Automation` | Policy-controlled interaction with a dedicated application instance |
| `Masrah.Mcp` | Local stdio MCP server using the official .NET SDK |
| `Masrah.Analyzers` | Roslyn diagnostics and code fixes for C# applications |
| `Masrah.Reactive` | Observable and computed values, batched updates and bounded undo |
| `Masrah.Extensions.Hosting` | Generic Host, configuration, DI, localization and shutdown |
| `Masrah.Charts` | Time series, market data, heatmaps, network graphs and offline maps |
| `Masrah.Pulse` | `pulse` tool: local .NET runtime monitoring, recording and OpenTelemetry |
| `Masrah.DevTools` | `masrah-devtools` tool: inspect live applications, profile and compare replays |

The rendering libraries share `Frame`, `Canvas` and `PixelSurface`. The development-only MCP package builds on Automation and Testing. The compiler package has no application runtime dependency. See the [engineering log](docs/Evolution.md) for tradeoffs and measurements.

## Test without a console

```csharp
using Masrah;
using Masrah.Testing;

var field = new TextField();
var app = StageTest.Create(f =>
{
    f.Field("user", f.Bounds.Row(0, 4), field, "Who?");
    f.Text(f.Bounds.Row(6), $"Hello {field.Text}");
}).WithSize(80, 24);
app.Fill("user", "Ada");
app.ExpectVisible("Hello Ada");
app.Advance(500.Milliseconds());
app.Render();
Console.WriteLine(app.Stats.BytesWritten); // unchanged: 0
```

Read [Anatomy of a frame](docs/Architecture.md) for buffer ownership, diagnostics and integration patterns. See [Development](docs/Development.md) for builds, benchmarks, terminal tests and recording.

## Credits

Masrah (مسرح, *stage* or *theater*) began with the C# renderers behind [MoaidHathot](https://github.com/MoaidHathot/moaidhathot-tool) and [Shofli](https://github.com/MoaidHathot/Shofli). The [Limoni X-Ray demo](https://github.com/thebanri/limoni/tree/main/examples/xray) inspired the original Seattle scene and inspector. [MIT](LICENSE).
