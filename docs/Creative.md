# Creative programming

## Coordinates and time (core)

```csharp
using Masrah;
using System.Numerics;

var camera = new Camera2D { Position = new(160, 90) };
return await Stage.RunAsync(f =>
{
    f.Draw2D(f.Bounds, g =>
    {
        g.ViewBox(0, 0, 320, 180, camera: camera);
        using var local = g.Save();
        g.Translate(160, 90);
        g.Rotate((float)f.Seconds);
        g.Glow(0, 0, 70, Rgb.Purple, .7f);
        g.Fill([new(-30, 25), new(0, -30), new(30, 25)],
            Brush2D.Linear(new(-30, 0), new(30, 0), Rgb.Cyan, Rgb.Purple));
    });
    f.RequestNextFrame("Triangle");
});
```

`Drawing2D` wraps any `PixelSurface`. `ViewBox` fits logical dimensions to a cell viewport, using cell geometry when available. `ToPixel`, `ToWorld`, `FromCell`, `HitPath` and `HitCircle` use the same matrix. Mouse coordinates passed to `FromCell` must be local to the viewport. `Save()` restores the affine transform and any `Clip` polygons. Scale by a negative factor to mirror. `Stroke` supports width, opacity, dashes and closed paths. The original `Sketch`, `Pixels`, `Depth` and shader APIs remain available.

`Stage.Create().WithFixedUpdate(120, maxSteps: 8).Update(dt => ...).Draw(...)` decouples simulation from rendering. The cap prevents unlimited catch-up on slow terminals. Check `stage.Simulation.Dropped` and use `frame.Interpolation` for smooth presentation. `Seek` resets the accumulator, not your application's state. `LayoutMotion.Sample` interpolates rectangles and can retarget mid-flight. Keep one persistent instance per stable item; reuse it across screens for shared-element movement. `widget.AnimateLayout(duration, delay)` is a convenience wrapper with `Visible` and `Origin`. Draw from a parent large enough for the whole animation.

`CachedArtwork` keeps its own surface and converted cells. Call `Invalidate(localCells)` on changes and repaint all corresponding subpixels in its callback. Two samples across and four down make one cell. Only the dirty bounding box is reconverted. Resize, palette or rendering mode changes invalidate it automatically. Use ordinary controls on top so hit regions remain live. Cached drawing does not invalidate the host: outside input handlers also call `stage.Invalidate()`.

## Masrah.Creative

```csharp
using Masrah;
using Masrah.Creative;
using System.Numerics;

var fire = Emitter.Preset(ParticleStyle.Fire, capacity: 1200, seed: 42);
fire.Origin = new Vector2(100, 100);
var post = new EffectStack().Bloom().Vignette(.4f).FilmGrain(.025f);
return await Stage.Create().WithFixedUpdate(120).Update(fire.Update).Draw(f =>
{
    f.Pixels(f.Bounds, surface => { fire.Draw(surface); post.Apply(surface, (float)f.Seconds); });
}).RunAsync();
```

- Emitters reuse a fixed pool. Tune rate, lifetime, velocity range, gravity, fade, `Colors`, radius and intensity. `Burst` works with zero-rate presets such as fireworks. `Reset` replays the seed. `CustomUpdate` receives a particle by reference.
- Build `EffectStack` once. Passes run in declaration order. Available operations include bloom, reflection, separable Gaussian blur, grading, vignette, channel separation, film grain, CRT, ordered dithering, lighting, depth fog, distortion, luminance shadows, trails, pixelation, time-dependent masks and dissolve. Call `Reset` when seeking through a temporal stack. Add custom surface passes with `Add`.
- `AnimationClip` is the serializable, seekable 320×180 model behind Studio. Add layers with `Add`, define `Pose` keys via `At`, then call `Paint(graphics, tick)`. Save and load JSON, or call `GenerateCSharp()` for normal .NET project source. Rotation is in radians.
- `Director.Create().Show("port").Caption("Harbor").Wait(2.Seconds()).WaitForInput()` creates a cue sheet. Call `Play(f)` each frame, read `SceneName` and `Subtitle` to render the current shot and call `Continue()` on activation. `During` samples simultaneous callbacks; `Then`, `Branch`, `MoveCameraTo` and `TransitionTo<T>` add events and motion.
- `Spectrum` consumes one power-of-two mono PCM window, exposing RMS, a simple onset indicator and a Blackman-windowed FFT. `Spectrum.Waveform` draws the original signal. Capture/playback belongs to the host. [Afterglow](../src/Masrah.Playground/Demos/Afterglow.cs) synthesizes samples without a device.
- `Presentation.Create().Title("MASRAH").Markdown("# Live").Slide((f, body) => ...).RunAsync()` combines Markdown, code, images and interactive callbacks. Supply code or Markdown file contents with `File.ReadAllText`. Set `Effect` for transitions. Left/right change slide; N toggles notes. Durations use the animation clock.

## 3D

`Viewer3D` is a reusable focusable widget. Construct it once with one or more meshes, then call `f.Widget(viewer, area)`. Manipulate its `World`, subscribe to `Picked`, read `Selected`, or use `Load` and `Fit` when replacing content. It supports auto-orbit, mouse orbit, Shift+drag pan, keyboard adjustments, projection, zoom, wireframe, ambient light and material changes. Try `turntable`, `turntable --mesh model.stl`, `--mesh model.obj`, or `--mesh model.gltf --buffer model.bin`. The example only opens explicitly supplied local paths.

`MeshReader.Stl(bytes)` and `LoadStl(path)` accept ASCII and binary STL including binary files with `solid` headers. The binary byte count must match the declared triangle count. Each triangle uses three vertices; normals come from its winding. The default limit is 250,000 triangles and 128 MiB input. This is a CPU rasterizer: use lower-detail models for interactive rotation.

`Masrah.ThreeD` has a CPU triangle renderer. Use `new World3D().Add(Mesh.Cube().Material(Material.Metal(Rgb.Cyan))).Add(Light.Directional(1, -1, -1))`, then `world.Draw(surface)` and `world.Pick(pixelX, pixelY)`. Camera coordinates are right-handed, Y up. Set `OrthographicHeight` for orthographic projection. Positions and UVs are clipped before division, depth runs from 0 to 1, and texture interpolation is perspective-correct. Mesh transforms are `Matrix4x4` values. Use `Wireframe`, point lights, `Mesh.Sphere` or `Mesh.Parametric`. [Flight Deck](../src/Masrah.Playground/Demos/FlightDeck.cs) is a working example.

`MeshReader.Obj` accepts positions, UVs and convex faces, including negative relative indices. `MeshReader.Gltf` reads a dense glTF 2.0 triangle primitive from JSON and a caller-supplied buffer 0. It supports float POSITION/TEXCOORD_0, offsets, strides and unsigned indices. These are geometry readers, not full scene importers: supply materials, transforms and textures explicitly. No file or network locations are resolved.

## Export

`PixelMode.Sextants` uses a 2×3 filled bitmap per terminal cell. The source remains a 2×4 surface, resampled vertically with area weights. U+1FB00–U+1FB3B require font coverage and a single cell per symbol. Use ASCII or quadrants when necessary. `PixelMode` is selectable with M in Studio or F6 in Turntable. `canvas.JoinedBox` combines shared-edge junctions. Place the second box at `first.Right - 1` or `first.Bottom - 1` so the edges occupy the same cells, or opt into `canvas.MergeBorders` for ordinary boxes. The most recent stroke sets the weight of a mixed junction.

`Png.Write(stream, rgbImage)` is in core because the terminal transport needs it. The `Masrah.Creative` package includes the `Masrah.Export` namespace with `surface.Raster()`, `canvas.Raster()`, `canvas.Svg()`, `GifWriter`, `FrameExport.Html` and `FrameExport.Asciicast`. GIF uses a 256-entry RGB332 palette and centisecond delays. `Masrah.Imaging.Stb` can stream decoded frames with `StbImage.Gif(data)`. For animations consume each borrowed canvas before the next render; avoid collecting references to `Stage.RenderAt` buffers. [Exporter.cs](../src/Masrah.Playground/Exporter.cs) shows a streaming iterator. See [the Playground guide](Playground.md) for CLI commands.
