# WebStage

Run `dotnet run --project examples/WebStage` and open the URL printed by the development server. Select **Prism Relay**, click the gold mirror or press Space, then Enter. Choose **Soundings** to return to the bay. The sample respects the browser's reduced motion preference at scene selection.

![Soundings in native mode](../../docs/webstage.png)

Use the quality picker for **Native** (device resolution), **Ultra** (supersampling on lower-density screens), **Economy** (one pixel per CSS pixel) or **Terminal** (the original block renderer). Set the target to 24, 30, 60 or 120 FPS. The meter counts actual paint calls. The display refresh rate and device determine attainable throughput. Use Fullscreen to fill the browser. The keyboard and visible view, weather, pause and puzzle buttons drive the same C# scenes.

The standalone Blazor WebAssembly host links the original C# example sources. In Native mode, Soundings emits transformed artwork in one batched draw list. The browser caches two landscape layers, draws paths and lights at fractional coordinates, and composites reflections, weather and shafts of light. A separate high-DPI canvas presents the terminal controls and Prism Relay's changed cells. The terminal mode and diagnostics exercise the original pixel and cell passes. Tab stays available for browser focus navigation.

The C# adapter now runs on `Masrah.Hosting.BrowserDriver`. `Tick` consumes time, input and viewport geometry on the browser thread. A static view skips paint until input, resize, a scheduled wake or invalidation. Switching exhibits stops the old driver and cancels its scene lifetime.

### Field guide

Press **G** or click a sighting. The six illustrations use the original C# paths at the selected artwork density, including in Economy and Ultra. Switch quality or resize while paused: the footer shows the new resolution of the **illustration**, while the player meter reports the **whole scene**. Each illustration is cached independently of the moving bay. Terminal mode uses the block-art fallback.

<img src="guide.png" width="360" alt="WebStage's orca field guide rendered from vector paths at Ultra quality">

To reproduce the browser check, install the dependencies described in [Development](../../docs/Development.md), then from the repository root:

```sh
dotnet publish examples/WebStage -c Release -o artifacts/webstage
node tools/terminal-tests/verify-webstage.mjs
node tools/terminal-tests/verify-webstage.mjs --measure
```

Deploy the contents of `artifacts/webstage/wwwroot` at the web root. Serve `.wasm` as `application/wasm`. The import map in the published HTML resolves fingerprinted framework assets.
