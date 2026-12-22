# Anatomy of a frame

`Stage` is an optional host. `Terminal` is a lower-level console driver. `Canvas`, `PixelSurface`, `AnsiWriter` and the image encoder can all be used independently, including without a console.

## Ownership and timing

1. `Terminal.TryOpen` negotiates the terminal once per live session. It enables VT modes, changes to the alternate screen, enables bracketed paste and optionally requests mouse events. Disposal restores the shell. Use only one live driver per process.
2. The input parser keeps terminal reports separate from keyboard, mouse and paste events. Resize invalidates the cell-pixel geometry used by Sixel. `Terminal.Poll` processes late replies and marks a new frame due.
3. `Stage` dispatches intercepted events, scene callbacks and queued messages on one logical UI loop. Each `Post` invalidates the frame; at most 256 posted messages drain per turn to keep input responsive. Keep I/O outside draw callbacks. Use `CancellationToken` to tie background tasks to application lifetime.
4. A scene calls `RequestNextFrame()` while it has motion. A static application only draws in response to input, messages, resize, explicit invalidation or `RedrawAfter`. `Frame.Time` is the animation clock. `Elapsed` is monotonic runtime even while paused. `Delta` is scaled animation time since the previous draw. Use `Seek` for scrubbing; retain any simulation state you need to reconstruct.
5. `Frame` and its buffers are borrowed. `Surface` leases a reusable buffer for this draw; `Depth` is allocated on first use. Do not hold those buffers across a frame boundary. Use `new Canvas` or `new PixelSurface` for persistent work. `RenderAt` takes an explicit monotonic time and returns a reusable canvas; copy `Cells` or export a snapshot before advancing.
6. Input hit testing uses the last rendered hotspots. Last registered wins. [Control IDs](Controls.md) must be stable and unique in the current scene. After `Stage.Intercept`, controls process one event at a time before shortcuts and `Scene.OnInput`. The scene and `Frame.Input.Events` receive unhandled input. A scene switch cancels `Frame.SceneToken` and resets focus, layers and scratch surfaces. A transition composites through cell graphics, then promotes native images after it settles.

The live stage uses absolute frame deadlines. On Windows 10 version 1803 and newer it requests a high-resolution waitable timer for animation, with a portable delay fallback. It doesn't change system timer resolution or spin between frames. Input polls are at most 8 ms apart by request during animation; actual wake-ups depend on the OS, drawing and terminal backpressure. Static and paused scenes use the slower idle poll. A custom `Terminal` loop controls its own waits.

## Coordinates, text and images

See [Content controls](Content.md) for sub-cell geometry, pointer cameras, cached regions, shared budgets, virtual layout and the optional media stack. Use `Frame.Geometry.PixelBounds` for a physical edge rather than multiplying a rounded cell width. `Terminal.PhysicalSize` includes the guard column; `Terminal.Size` is the capped drawable grid.

`Rect` is in zero-based cells with exclusive right and bottom bounds. `Columns` and `Rows` resolve fixed tracks first, then distribute remaining cells among `Track.Fill(weight)` tracks. For a hot layout use `Split` into a stack-allocated `Span<Rect>`. `Canvas.Clipped` restores the previous clip even after exceptions. A zero glyph in an offscreen layer is transparent, while a space paints its background. `Frame.Layer(..., cached: true)` redraws on initial use, invalidation and resize; invalidate explicitly when your data changes.

Use `Text` for strings and `Set` for individual glyphs. `DisplayText` measures graphemes and common wide characters; ambiguous glyphs still depend on the terminal/font. Text and link paths filter control characters. When using the raw `Cells` array or row spans, preserve wide-cell continuation pairs. For external data prefer `Text` over raw cells.

`PixelSurface` samples 2×4 subpixels per terminal cell. Shaders receive normalized UV, dimensions, mouse coordinates in subpixels, time and the underlying color. Choose quadrant blocks, half blocks, Braille or ASCII at presentation. `Sketch` coordinates are in subpixels. Color vectors are 0–1 with additive headroom for glows. `RgbImage` is immutable RGB24. Decode files in the optional Stb adapter, or pass an RGB buffer from any other source. Decode outside the render loop; image identity is used for caching.

`Frame.Shader` and `PixelSurface.Shader` run in row order on the caller. For expensive, independent samples, both types offer `ParallelShader`:

```csharp
var theme = frame.Theme;
frame.ParallelShader(frame.Bounds, p => theme.Spectrum(p.UV.X + Math.Sin(p.UV.Y * 8 + p.Time)));
```

Callbacks may run concurrently and out of order. Capture immutable inputs; read the original pixel via `p.Under`. Keep frame access, drawing commands and mutable state on the owner thread. The call joins all active writers before returning or propagating a shader error. A pass uses at most four threads including the caller and falls back to ordered sampling on small surfaces or a single processor. Parallel work can reduce elapsed time while consuming similar total CPU time. Use `Shader` for cheap or order-dependent effects.

`Canvas.Image` uses block art until a native transport is available. On the default Sixel path this requires support and fresh cell geometry. For Kitty and iTerm2, explicit selection or a recognized terminal environment can select a different transport. See [Playground](Playground.md#terminals) for negotiation and overrides. Placement, image identity, fit, matte, corner radius, dimensions and mode determine whether to send new pixels. Keep matte stable across theme animations to minimize retransmission. Native images cover character cells; use `Occlude`, `Dim`, `Frame.Panel` or `FlattenImages` before painting over them. A partly clipped image uses block art. `--image blocks` selects the portable path in the playground. `AnsiWriter.Snapshot` is line-oriented and never emits terminal-image commands.

Sixel uses a pooled histogram and reusable six-row bands. Palette matches are computed on first use of each 5-bit RGB bin, including colors produced by corner antialiasing. The writer caches up to 32 packets or 8 MiB of ASCII bytes. The standalone `SixelEncoder` caches strings under the same character-count limit. Pooled scratch space can stay resident after an encode and is separate from the cache budget.

### Adaptive artwork

Opt in once per stage. `WithAdaptiveQuality()` adapts ordinary `Frame.Pixels`, `Shader`, `ParallelShader`, `Draw2D` and `Viewer3D` drawing in the default quadrant mode. Applications that need an exact grid can continue to borrow `Frame.Surface`. The engine registers no keys by default.

```csharp
var app = Stage.Create().WithAdaptiveQuality(options =>
{
    options.TargetFps = 60;           // defaults to the stage rate
    options.Minimum = Quality.Cells; // automatic floor
    options.Maximum = Quality.Native;
    options.SharpenOnPause = true;
});
app.Draw(frame =>
{
    var view = frame.Bounds.Row(1, frame.Bounds.Height - 1);
    frame.Artwork(view, surface =>
    {
        float x = (.5f + .32f * MathF.Sin((float)frame.Seconds)) * surface.Width;
        surface.Glow(x, surface.Height * .5f, Rgb.Cyan.ToVector(), surface.Height * .18f, 1);
    });
    frame.Text(frame.Bounds, frame.Quality.Label());
    frame.RequestNextFrame();
});
await app.RunAsync();
```

`stage.Quality.Mode` selects `Auto` or a fixed level. Bind `Step(-1)`, `Step(1)` and `Toggle()` in your own command map, or forward unclaimed keys to `stage.Quality.Handle(key)` outside editors. Each region can request `level: Quality.Cells` for character art, a fixed density for a particular image, or `still: true` for a locally held view. Regions share the frame's `MaxPixels` source budget (4,194,304 by default). Check `layer.Level` for the actual resolution choice. ASCII, monochrome, snapshots, clipping and missing image geometry use the cell path. Use `stage.Quality.Suspended` when composing a full-screen modal.

For retained painters use `var layer = frame.Artwork(area)`. Draw into `layer.Surface` and call `layer.Present()`, or provide your own `PixelSurface` sized to `layer.Columns` and `layer.Rows`. `layer.TryReuse()` presents a previous native capture when the scene knows the pose hasn't changed; redraw if it returns false. Frame layers are borrowed in call order. Keep state such as a simulation, selection or camera outside the pixel buffer. `layer.PixelScale` scales logical 2×4 art, `layer.ToPixel(x, y)` maps canvas cells to sample centers and `new Drawing2D(layer)` supports local `FromCell`. For input routed before drawing, use the previous frame's sample pitch. See [Soundings](../examples/Soundings/Soundings.cs) and [Viewer3D](../src/Masrah.ThreeD/Viewer3D.cs).

Artwork leaves holes for text, including wide labels and selection marks, painted over it later in the same frame. Unchanged visible pieces keep their identity. Very fragmented overlays use a cell fallback. Keep regular `Frame.Image` placements and their explicit `Occlude` behavior for photographs, icons and other static images.

For an opaque side panel, call `canvas.FinishArtwork(visible)` after the scene and its labels, then paint the panel outside `visible`. The argument is the remaining cell rectangle. The renderer crops the original samples, keeping the camera, sample density and palette of the full scene. The Playground uses this for **F2**.

**Custom terminal loops:** retain one `ArtworkQuality` per output and one `ArtworkLayer` per drawing region. On the owner thread, after polling and clearing the canvas, use the active protocol and measured cell geometry:

```csharp
// Outside the loop: var quality = new ArtworkQuality(); var logo = new ArtworkLayer();
// FrameTiming? previous = null; var clock = Stopwatch.StartNew();
var started = Stopwatch.GetTimestamp();
canvas.NativeImages = terminal.NativeImages;
quality.BeginFrame(canvas.Bounds, terminal.Writer.ImagePixels, terminal.ActiveImageProtocol,
    clock.Elapsed, previous, targetFps: 30, paused: held);
logo.Begin(canvas, logoArea, quality);
if (poseChanged || !logo.TryReuse())
{
    PaintLogo(logo.Surface);
    logo.Present();
}
previous = terminal.PresentTimed(canvas, started);
```

Use the same target as your pacer and omit the prior sample across idle intervals. `AnsiWriter` resolves artwork before encoding. Call `canvas.FinishArtwork()` first if inspecting the placements directly.

`Frame.PreviousTiming` reports the last completed console frame in this scene. `Draw` includes input, update and composition. `Encode` and `Write` cover the actual diff and synchronous stream write, including backpressure. `Output` is the corresponding `RenderStats`. The pacer's sleep and any display work after the terminal accepts the bytes are outside `Total`. The first frame and headless `RenderAt` calls have no sample.

Keep an `AdaptiveQuality` per animation. Level zero is the least expensive path. Choose what each level changes: sample density, shader passes or other drawing cost. Feed one observation per live picture using wall time, independent of animation speed:

```csharp
// Scene fields; here the stage targets 60 FPS.
private readonly AdaptiveQuality detail = new(maximum: 3, initial: 1, targetFps: 60);
private TimeSpan? previous;

private int ChooseDetail(Frame frame)
{
    if (frame.Paused) { previous = null; return 3; }
    if (previous is { } start && frame.PreviousTiming is { } timing)
        detail.Observe(timing.Total, frame.Elapsed - start);
    previous = frame.Elapsed;
    return detail.Level;
}
```

The controller steps down after repeated deadline misses, waits for sustained spare capacity before raising quality and delays repeated failed upgrades. Skip samples across pauses and overlays. Recalibrate when the viewport, cell geometry, transport or target rate changes. Custom hosts can pass their own measurements directly to `Observe`.

`ImageTiles` maps a smaller sample grid to a full-size cell rectangle. For example, with 9×21 physical pixels per cell, use `new ImageTiles(120, 38, new(4, 8), new(9, 21), ImageProtocol.Sixel)` to draw 480×304 samples over 1,080×798 pixels. Keep the grid until geometry changes. Borrow `frame.Surface(grid.SurfaceColumns, grid.SurfaceRows)`, paint across it once and call `grid.Capture(surface)`. Call `grid.Present(frame.Canvas)` every frame, skipping capture when held. Only changed RGB24 tiles receive a new image identity. Tile edges and protocol limits use the destination cells, so padding never appears between tiles. Smaller optional `tileColumns` and `tileRows` help with localized motion; a dense full-screen effect often benefits from fewer palettes and packets.

The grid uses `ImageFit.FastStretch`. Sixel expands runs and row masks without allocating a destination bitmap. At 2× and 4× horizontal enlargement it limits the palette to 128 and 64 colors respectively, reducing the number of planes to send. Kitty and iTerm2 can scale the smaller source in the terminal. Software rendering uses nearest neighbors. See [ArtworkLayer](../src/Masrah/Rendering/ArtworkLayer.cs) for the bounded presentation path.

For animated Sixel tiles, keep the same grid across frames. The artwork background occupies the same reserved color register on every tile. Colors already represented in a tile's palette take precedence over nearby shades in other bins. Once a tile uses the full color budget, the writer reuses its palette so moving objects don't recolor stationary gradients. It checks up to 1,024 fixed sample positions against the original color error and fits a new palette when the light or scene changes enough. Fragments around captions share the same source and history. A new grid starts a fresh history.

## Transport and diagnostics

`AnsiWriter.RenderUtf8` returns a borrowed span of the changed runs, with cursor motion, style changes and optional OSC 8 links, synchronized updates and Sixel. Use a separate writer per target. `Render` and `Snapshot` return strings for convenience. `Invalidate` requests a full repaint next time. The writer exposes `Stats` and a borrowed `Damage` mask. Send returned deltas in order and call `Invalidate` if the destination is reset.

`EnableDiagnostics` arms the inspector. When hidden it reads the live writer's measurements; headless frames defer encoding until `Scene` or `Damage` is read. Press X for a heat map or F for the meter. The visible inspector compares the real UTF-8 lengths of the scene diff and a forced full repaint at the same capabilities. The HUD is excluded; its overlay uses cell art. The measurements describe the encoder, not network or terminal display time. Inspecting costs additional rendering work. Changing the bindings is as simple as `EnableDiagnostics(xray: ConsoleKey.F8, stats: ConsoleKey.F9)`.

## Consumers

`Masrah` owns the only definitions of rendering, time, scene lifetime and input primitives. Each extension assembly depends directly on that core. There is no dependency from the core on widgets in Workspaces, serialization in Creative, model readers in ThreeD, native ICU loading in Globalization, or the optional Stb decoder. Image transport and offline exports share the small RGB24 PNG writer. The Playground combines libraries as a tool, and references Testing to replay traces. The browser example links only the core and the relevant example sources. It builds separately so console users need no browser SDK packages.

`RegisterScene<T>(factory)` adds an optional destination whose instance is created on first navigation. `AddScene` remains the eager default. `Stage.Push<T>`, `Back`, `Forward` and `PushAsync<T, TResult>` use the same registered instances, restoring focused IDs while starting a new scene lifetime. `NavigateTo` directly replaces history. See [Workspaces](Workspaces.md) and [Creative](Creative.md).

* The card uses `Stage.Draw` with its own input mapping and application-specific 3D monogram, depth-tested lights, portrait asset and About view. Masrah owns the render loop, pixel conversion, ANSI output and image transport.
* Shofli uses `Terminal.TryOpen`, `Poll`, `Input` and `Present` directly so its existing video pipeline can keep its own message loop. It consumes Masrah's `Sketch`, widgets, text fields, multiple images, scene wipes, curtains and confetti, plus `Masrah.Imaging.Stb` for decoding. The engine doesn't import a model SDK or video toolchain.
* `examples/Soundings` and `examples/NightTrain` link only Masrah. Their scene sources are compiled into the Playground and embedded for the F2 viewer. The `--film` scripts and `--frames` exporter use the live compositor and a deterministic frame time. Soundings caches masks for open sky and foreground silhouettes. The distant flight passes behind the skyline; the water samples the live lights and aurora before the ferry, near flight, breaches and rain are composited. Each breach uses a fixed world-space contact point for its geometry and particles, selected from the animation clock rather than the number of frames drawn.
* `examples/Acre` shares the illustrated tours' drawing helper, `examples/Shared/Plate.cs`, with Soundings. Its pointed-arch transition composites two pixel surfaces before converting them to cells. The tunnel caches ray intersections and shades each sample independently; the postcards reuse immutable stamp images.
* `examples/PrismRelay` separates the optical simulation from the renderer. It propagates each RGB channel at most once per directed edge, including inside a splitter loop. Tile materials and beam halos are cached per arrangement. The custom board registers one `IControlInput` with multiple indexed hit regions and uses the same turn logic for mouse, keyboard and replay.
