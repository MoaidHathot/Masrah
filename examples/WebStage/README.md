# WebStage

Open [WebStage](https://moaidhathot.github.io/Masrah/) or run `dotnet run --project examples/WebStage` and open the URL printed by the development server. Select **Prism Relay**, click the gold mirror or press Space, then Enter. Choose **Soundings** to return to the bay. The sample respects the browser's reduced motion preference at scene selection.

Choose **Lanterns of Acre** for the port, courtyard and tunnel. All three exhibits support Native, Ultra, Adaptive, Economy and Terminal. **Adaptive** switches between Economy and Native after sustained changes in frame cost. Toggle **WebGL blocks** to present the quadrant layer through a GPU texture while glyphs stay on the text canvas. Expand **Developer guide** for interactive examples, API search and a viewer for FrameProbe JSON reports.

![Soundings in native mode](../../docs/webstage.png)

Use the quality picker for **Native** (device resolution), **Ultra** (supersampling on lower-density screens), **Economy** (one pixel per CSS pixel) or **Terminal** (the original block renderer). Set the target to 24, 30, 60 or 120 FPS. The meter counts actual paint calls. The display refresh rate and device determine attainable throughput. Use Fullscreen to fill the browser. The keyboard and visible view, weather, pause and puzzle buttons drive the same C# scenes.

The standalone Blazor WebAssembly host links the original C# sources. Soundings and Acre emit transformed artwork in batched draw lists. The browser caches landscape layers and paints the moving shapes, lanterns, reflections and transitions at display resolution. Prism Relay projects the C# board and beam routes onto a cached optical bench. A separate canvas presents the terminal controls. Terminal mode and diagnostics exercise the original pixel and cell passes. Tab stays available for browser focus navigation.

The C# adapter now runs on `Masrah.Hosting.BrowserDriver`. `Tick` consumes time, input and viewport geometry on the browser thread. A static view skips paint until input, resize, a scheduled wake or invalidation. Switching exhibits stops the old driver and cancels its scene lifetime.

### Field guide

Press **G** or click a sighting. The six illustrations use the original C# paths at the selected artwork density, including in Economy and Ultra. Switch quality or resize while paused: the footer shows the new resolution of the **illustration**, while the player meter reports the **whole scene**. Each illustration is cached independently of the moving bay. Terminal mode uses the block-art fallback.

<img src="guide.png" width="360" alt="WebStage's orca field guide rendered from vector paths at Ultra quality">

To reproduce the browser check, install the dependencies described in [Development](../../docs/Development.md), then from the repository root:

```sh
pwsh ./tools/build-site.ps1
node tools/terminal-tests/verify-webstage.mjs --site --shots
node tools/terminal-tests/verify-webstage.mjs --measure
```

The full site build adds a package API index, FrameProbe report and a separate C# compiler worker. The worker and Roslyn download only on **Run C#**. Each run has its own runtime and ends after 45 seconds. Paste drawing statements into the editor; the site supplies the current frame, canvas, theme, content bounds and slider value. Serve `artifacts/webstage/wwwroot` with `.wasm` as `application/wasm`. The relative base also works under the GitHub Pages repository path.
