# Masrah · مسرح

**Make your terminal put on a show.** Masrah is a .NET 10 library for interactive terminal applications, procedural graphics and animation. Start with a widget, mix in a pixel shader, or take control of the cell buffer. The core has no external runtime package dependencies.

![Midnight Express: a train crossing Seattle at night; Spotlight sweeps across the skyline to reveal the actual changes between frames.](https://raw.githubusercontent.com/MoaidHathot/Masrah/main/docs/midnight-express.gif)

**Midnight Express** · `X` shows the renderer's work. `Space` stops the train. Watch the scene diff fall to zero bytes.

## Run the playground

With the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) or newer, run the alpha directly from NuGet:

```sh
dnx Masrah.Playground@0.2.0-alpha.1 -- train
```

Try `-- --list`, `-- forms`, `-- station`, `-- plasma`, `-- images` or `-- train --show-code`. From a clone, you can also run the project or try a local package:

```sh
dotnet run --project src/Masrah.Playground -c Release -- train
dotnet pack Masrah.slnx -c Release
dnx --source ./artifacts/packages Masrah.Playground@0.2.0-alpha.1 -- train
```

| Control | Action |
| --- | --- |
| **F1**, then **↑/↓** and **Enter** | Choose an exhibit |
| **[ / ]** | Previous / next exhibit outside interactive control demos |
| **F2** | Open the running exhibit's C# source. Arrows and Page Up/Down scroll. |
| **X / F** | Spotlight: changed-cell heat map / byte counters |
| **Space / T** | Pause / change palette outside interactive control demos |
| **R / N / + / −** | Train: rain / sunrise / speed |
| **Esc** | Close an overlay or exit the playground |

Use `--no-motion`, `--no-mouse`, `--ascii`, `--image blocks`, `--fps 24` or `--color 256` as needed. `--film` runs a scripted twenty-second train showcase. Output to a pipe defaults to one escape-free snapshot. `NO_COLOR`, `NO_MOTION`, `REDUCE_MOTION`, `TERM=dumb` and CI are respected.

## Your first stage

In a .NET 10 or newer console app, add the core library:

```sh
dotnet add package Masrah --version 0.2.0-alpha.1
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

Run this [Hello World](examples/HelloWorld/Program.cs) with `dotnet run --project examples/HelloWorld`. The host owns terminal setup, input, resize, animation time, frame pacing and cleanup. Static scenes are drawn on demand. The host targets 60 FPS when animation is requested; the gallery runs at 30 FPS by default.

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

To mix controls into a scene, keep the instances and call `f.Center(form)` or `f.Widget(control, area)`. See the [controls guide](https://github.com/MoaidHathot/Masrah/blob/v0.2.0-alpha.1/docs/Controls.md) for two-way binding, async validation, overlays, virtual lists and custom input handling. Run the exhibits from NuGet or the standalone prompt from a clone:

```sh
dnx Masrah.Playground@0.2.0-alpha.1 -- forms
dnx Masrah.Playground@0.2.0-alpha.1 -- station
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

All twelve exhibits: `train`, `particles`, `plasma`, `aquarium`, `solar-system`, `raytracing`, `dashboard`, `widgets`, `images`, `transitions`, `forms` (Ctrl+P commands, Ctrl+R reset) and `station` (tabs, table, tree, Markdown and a million-row log).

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
