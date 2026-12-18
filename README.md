# Masrah · مسرح

**Make your terminal put on a show.**

*From the peak of Mount Rainier to the depths of Puget Sound, rendered entirely in your terminal.*

![Soundings: a Seattle floatplane crosses Elliott Bay, an orca breaches, and the camera dives below the waves before surfacing under the aurora.](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/examples/Soundings/tour.gif)

**[Soundings](https://github.com/MoaidHathot/Masrah/tree/v0.2.0-alpha.2/examples/Soundings)** is Masrah's flagship demo. Follow a pair of orcas through the kelp, click a floatplane to open its illustrated field guide, or bring in a Seattle rain shower. Stay in **Flight** at night to watch the aurora reflect on the water as orcas breach at different distances. Press **X** to see which cells changed, then **Space** to freeze the scene and watch the delta fall to zero bytes.

Masrah is a .NET 10 library for interactive terminal applications, procedural graphics and animation. Start with a widget, mix in a pixel shader, or take control of the cell buffer. The core has no external runtime package dependencies.

## Run the playground

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or newer, run the [Playground](https://www.nuget.org/packages/Masrah.Playground/0.2.0-alpha.2) directly from NuGet. Soundings starts at a target of 60 FPS. Try a truecolor terminal at 120×40 or larger.

```sh
dnx Masrah.Playground@0.2.0-alpha.2
dnx Masrah.Playground@0.2.0-alpha.2 -- soundings --view flight --night
dnx Masrah.Playground@0.2.0-alpha.2 -- soundings --view waterline --night --rain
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
| **N / R** | Soundings: moving aurora / wind-driven rain |
| **G / C / S** | Soundings: field guide / commands / sonar pulse |
| **P** | Soundings: compare parallel and ordered underwater lighting |
| **R / N / + / −** | Train: rain / sunrise / speed |
| **Esc** | Close an overlay or exit the playground |

Use `--no-motion`, `--no-mouse`, `--ascii`, `--image blocks`, `--fps 24` or `--color 256` as needed. `--film` runs the twenty-second Soundings sequence above; `train --film` runs the original train showcase. Output to a pipe defaults to one escape-free snapshot. `NO_COLOR`, `NO_MOTION`, `REDUCE_MOTION`, `TERM=dumb` and CI are respected.

## Your first stage

In a .NET 10 or newer console app, add the core library:

```sh
dotnet add package Masrah --version 0.2.0-alpha.2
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

To mix controls into a scene, keep the instances and call `f.Center(form)` or `f.Widget(control, area)`. See the [controls guide](https://github.com/MoaidHathot/Masrah/blob/v0.2.0-alpha.2/docs/Controls.md) for two-way binding, async validation, overlays, virtual lists and custom input handling. Run the exhibits from NuGet or the standalone prompt from a clone:

```sh
dnx Masrah.Playground@0.2.0-alpha.2 -- forms
dnx Masrah.Playground@0.2.0-alpha.2 -- station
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

### Lanterns of Acre · new in the source tree

Sail into the Old Port at sunset, watch the lamps come on at Khan al-Umdan, and follow the boardwalk through the Templars' Tunnel. Each transition opens through a pointed arch. [See the animated tour and source](examples/Acre).

| Old Port | Khan al-Umdan | Templars' Tunnel |
| --- | --- | --- |
| ![Acre's harbor at sunset](examples/Acre/port.png) | ![Lanterns in the courtyard](examples/Acre/lanterns.png) | ![Ray-cast stone vault](examples/Acre/tunnel.png) |

```sh
dotnet run --project src/Masrah.Playground -c Release -- acre
```

Press `1` / `2` / `3` for a view, `T` for the tour, `N` for night, `L` for lanterns or `G` for postcards. Move the mouse to light the tunnel walls.

### Prism Relay · playable in the source tree

[Prism Relay](examples/PrismRelay) is an eight-room laser puzzle. Turn mirrors to light every receiver, split beams, and mix red, green and blue to produce white. The first room takes one turn. Can you finish the last one in six?

![Prism Relay optical bench](examples/PrismRelay/bench.png)

```sh
dotnet run --project src/Masrah.Playground -c Release -- prism
```

Click a mirror or use the arrow keys and `Space`. Press `H` for a hint, `U` to undo, `I` for rules and `Enter` after solving. `--level 1` through `--level 8` jump directly to a room.

All fifteen exhibits in this checkout: [soundings](examples/Soundings), [train](docs/midnight-express.gif), `particles`, `plasma`, `aquarium`, `solar-system`, `raytracing`, `dashboard`, `widgets`, `images`, `transitions`, `forms`, `station`, [acre](examples/Acre) and [prism](examples/PrismRelay).

## Packages

| Package | Purpose |
| --- | --- |
| `Masrah` | Terminal driver, UTF-8 diff writer, graphics, animation, layouts, widgets, scenes and Spotlight |
| `Masrah.Imaging.Stb` | Optional raster decoding via StbImageSharp |
| `Masrah.Testing` | Headless frame, input and clock harness; test-framework independent |
| `Masrah.Playground` | DNX / .NET tool, command `masrah`; includes the C# source for every exhibit |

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
