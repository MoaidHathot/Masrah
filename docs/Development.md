# Development

Build from the repository root using the .NET 10 SDK. The solution targets `net10.0`, so .NET 11 applications can consume it too. The optional development tools below are not requirements for library users.

```powershell
dotnet build Masrah.slnx -c Release
dotnet test Masrah.slnx -c Release --no-build
dotnet run --project examples/HelloWorld -c Release
dotnet run --project examples/Acre -c Release
dotnet run --project examples/NightTrain -c Release
dotnet run --project examples/PrismRelay -c Release
dotnet run --project examples/Prompt -c Release
dotnet run --project examples/Soundings -c Release -- waterline --night --rain
dotnet run --project examples/Studio -c Release
./tools/pack.ps1
./tools/smoke-test.ps1
```

The pack script uses the version from `Directory.Build.props` unless given `-Version`. It writes [twenty-one packages](../tools/package-ids.txt) to `artifacts/packages`. Smoke tests inspect the archives, install Playground, DevTools and Pulse in a temporary directory and run the separate `tests/PackageSmoke` consumer without project references. Its test-only NuGet configuration resolves Masrah from those archives and other dependencies from the cache populated by the build. An intentional downstream compiler failure proves that the packaged analyzer emits MAS002. Use matching `-Version` values for both scripts when overriding the default. For an unreleased build use a unique test version, e.g. `-Version 0.5.0-dev.1`.

## Starter projects

After packing locally with `-Version 0.3.0-local.1`:

```powershell
dotnet new install ./artifacts/packages/Masrah.Templates.0.3.0-local.1.nupkg
dotnet new masrah-game -n StarChase
dotnet restore ./StarChase --source ./artifacts/packages
dotnet run --project ./StarChase --no-restore -- --test
dotnet run --project ./StarChase --no-restore
```

The other short names are `masrah`, `masrah-app`, `masrah-cli`, `masrah-dashboard` and `masrah-animation`. The package stamps its own version into the project files. The smoke script uses a temporary template hive, instantiates all six, executes each self-test, and compiles the Studio C# export with the Creative package.

## Terminal integration

Build the full solution in Release first. Use Node 22+, npm and Playwright Chromium. The PTY harness sends real keys and feeds terminal replies back to the process. It checks idle output, menu navigation, source, resize, text input, mouse support, form validation, modal focus, standalone prompt submission and cancellation, Sixel and cleanup. Set `MASRAH_BROWSER=msedge` to use an installed Edge browser.

```powershell
cd tools/terminal-tests
npm ci
npx playwright install chromium
npm test
node verify-mcp.mjs
node verify.mjs --tools
node verify.mjs --artwork
npm run preview
npm run record
```

`MASRAH_PLAYGROUND_DLL` and `MASRAH_PROMPT_DLL` can point the harness at an isolated build. `--artwork` exercises native pixels, overlaid labels and F9 level changes in Chromatic Tide, Midnight Express, Acre, Prism Relay and Turntable, including a hint and a solve. `--soundings` covers the held camera, guide and live controls. The [WebStage](../examples/WebStage) check publishes a separate static bundle and drives it in the browser. See [the engineering log](Evolution.md) for the comparison method, new workspace benchmarks and observed results.

Screenshots are written to `artifacts/preview`. `record` captures a single deterministic 240-frame `soundings --film` session at 144×46 and 12 FPS. Use `npm run record -- --train` for Midnight Express at 120×40. Both use form-feed separators. After recording Soundings, from the repository root with FFmpeg installed:

```powershell
ffmpeg -y -framerate 12 -i artifacts/preview/film/%03d.png -filter_complex "[0:v]fps=8,scale=675:-1:flags=area,split[a][b];[a]palettegen=max_colors=144:stats_mode=diff[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" -loop 0 examples/Soundings/tour.gif
```

For Lanterns of Acre, `npm run record -- --acre` captures the 20-second tour into `artifacts/preview/acre-film`. Use the FFmpeg command above with `acre-film` as the input folder and `examples/Acre/tour.gif` as the output. `node verify.mjs --acre-preview` captures six individual views.

For Prism Relay, `npm run record -- --prism` captures the deterministic hint-driven replay in `artifacts/preview/prism-film`. Use the same FFmpeg command with `prism-film` and `examples/PrismRelay/replay.gif`. `node verify.mjs --prism-preview` captures the starting position, a compact board, a mixed beam and the final celebration. The live PTY test solves a room using both Space and a mouse press on the board.

On Windows, `./tools/capture-windows-terminal.ps1 -Scene soundings` captures only the Windows Terminal window it creates. Use `-XRay` to include Spotlight. This requires an interactive desktop.

## Benchmarks

```powershell
dotnet run --project tools/FrameProbe -c Release
dotnet run --project tools/FrameProbe -c Release -- --report artifacts/performance.json
./tools/compare-frames.ps1 -Baseline artifacts/baseline-b1e3c72 -Runs 7
dotnet run -c Release --project benchmarks -- --filter '*' --job short --inProcess --artifacts artifacts/benchmarks
node tools/terminal-tests/cadence.mjs plasma 60
node tools/terminal-tests/cadence.mjs soundings 60
node tools/terminal-tests/cadence.mjs train 60
```

For comparisons, build the baseline Playground to a separate directory **before** making changes. Build `tools/FrameProbe` in Release, copy only its `FrameProbe.*` files alongside the original baseline assemblies, then run `dotnet <directory>/FrameProbe.dll` in each directory. Run them serially, interleaving the order. The driver references only API available in `39f3520`. See [measurements](Evolution.md#measured-results).

`ShaderBenchmarks` compares ordered and parallel execution of the same procedural field and measures presentation separately. `ImageBenchmarks` varies the number of distinct source colors in a deterministic 320×400 raster. `Encode` and `NativeFrame` start with fresh encoders; `Cached` deliberately reuses a precomputed packet. Check allocation and GC columns as well as time. Run one version at a time on a quiet machine.

The cadence probe uses the terminal test dependencies above and the Release Playground. Set `MASRAH_PLAYGROUND_DLL` to an absolute path to test another build. It requests synchronized output, reserves one column for autowrap (120×40 drawable), and timestamps complete frame markers for six seconds, excluding the first second from interval statistics. Use an animated scene. PTYs can batch reads; these are stream arrival times, not physical display refresh. Compare p95 gaps and intervals over 1.5× budget alongside throughput. There are no timing thresholds in CI.

For historical context, a `RenderBenchmarks` short run on `v0.1.0-alpha.1` (Windows 11 x64, .NET 10.0.16, i9-14900KF, 120×40, three measured iterations) produced:

| Operation | Mean |
| --- | ---: |
| Diff an identical buffer | 34 μs |
| Change and encode one cell | 34 μs |
| Force a complete repaint of the test grid | 176 μs |
| Advance, draw and encode Midnight Express | 420 μs |

These measure in-process CPU work. They exclude PTY transport, terminal display, image encoding and the inspector. The idle test deliberately calls the encoder; a normally idle stage skips drawing altogether. Use the full benchmark job on your target machine before drawing conclusions from small differences.

### Engine comparison against `b153890`

Local Release comparison on the same Windows x64 machine and .NET 10.0.16. BenchmarkDotNet used the same benchmark binary with each version of `Masrah.dll`, in process with four warm-ups, five measured iterations and 180 ms iteration time. The old engine only ran the ordered shader. The test grid for `Repaint` is mostly blank; full-color animation has more work per cell.

| Engine benchmark | Before (mean) | After (mean) |
| --- | ---: | ---: |
| Ordered procedural shader | 2,048 μs | 1,745 μs |
| Same shader with `ParallelShader` | — | 540 μs |
| Present pixel surface as quadrants | 228 μs | 148 μs |
| Identical buffer diff | 34.10 μs | 25.99 μs |
| Single-cell update | 35.78 μs | 30.02 μs |
| Force a repaint of the test grid | 171.99 μs | 56.28 μs |
| Fresh Sixel, 1,024 source colors | 24.77 ms | 6.31 ms |
| Fresh Sixel, 32,768 source colors | 41.91 ms | 23.05 ms |

The following are separate warmed application-level measurements. Each entry is the median of three process medians per build. Gallery timings include `RenderAt` and `RenderUtf8`, diagnostics armed and HUD closed, using a simulated 60 Hz clock. Sixel timings use pre-sized RGB24 input and a fresh encoder per operation so the cache cannot mask work.

| Workload | Before | After |
| --- | ---: | ---: |
| Plasma, 120×40, 240 frames | 13.32 ms | 3.96 ms |
| Plasma, 160×50, 90 frames | 22.34 ms | 6.33 ms |
| Midnight Express, 120×40, 300 frames | 0.90 ms | 0.75 ms |
| Glasshouse, 120×40, 200 frames | 3.51 ms | 2.96 ms |
| Sixel, 320×400 illustration, 60 encodes | 4.46 ms | 1.09 ms |
| Sixel, 320×400 photo, 60 encodes | 20.13 ms | 3.22 ms |
| Sixel, 320×400 random RGB, 60 encodes | 51.10 ms | 30.26 ms |

The 120×40 Plasma run used about 13.35 → 12.76 ms of **total process CPU time per frame**. Most of the latency gain came from executing independent samples concurrently. The photo allocated 1.96 MB → 0.27 MB per uncached string encode. Across 60 of those encodes, Gen 2 collections fell from 20 to 2. In a separate single-writer test cycling distinct photo identities, additional live managed memory after collection was 1.21 → 2.01 MB for the first image (pooled scratch), then 9.56 → 6.18 MB at both 32 and 96 images. These are managed heap deltas, not process working set.

With the PTY probe above at 60 FPS, Plasma went from 30.9 to 59.9 updates/s (p95 interval 46.83 → 18.48 ms) and Midnight Express from 57.6 to 60.1 (31.10 → 18.56 ms). Delivering more frames increases bytes per second. CPU topology, scheduling, terminal transport and viewport size can all change these results.

### Controls comparison against `016823e` (alpha.2)

`InputBenchmarks` draws two fields and a button at 80×16 with a URL longer than the field. `Edit` sends Backspace and a replacement key before the draw. Run the same benchmark source against each library build. The following local Windows x64 measurements used .NET 10.0.16 on an i9-14900KF, four warm-ups, seven measured iterations and a 180 ms iteration time:

```powershell
dotnet run -c Release --project benchmarks -- --filter '*RenderBenchmarks*' '*InputBenchmarks*' '*ShaderBenchmarks*' --inProcess --warmupCount 4 --iterationCount 7 --iterationTime 180 --artifacts artifacts/controls
```

| Operation | Before | With controls | Allocated before → after |
| --- | ---: | ---: | ---: |
| Redraw two fields and button | 11.23 μs | 8.28 μs | 5.99 KiB → 0 B |
| Edit and redraw | 13.69 μs | 7.40 μs | 7.42 KiB → 872 B |
| Idle diff | 14.50 μs | 13.79 μs | 0 B → 0 B |
| One-cell diff | 16.51 μs | 16.10 μs | 0 B → 0 B |
| Repaint | 31.00 μs | 31.91 μs | 1 B → 1 B |
| Midnight Express | 352.21 μs | 341.70 μs | 8 B → 10 B |

Small timing differences are noisy. A separate check alternated 24 pairs of 5,000 `Repaint` calls in one process, reversing assembly load order halfway through. Median batch times were 22.83 and 22.76 μs, with the newer build faster in 14 of 24 pairs. The PTY probe delivered 60.0 updates/s for both Midnight Express and Plasma (p95 gaps 17.29 and 17.63 ms). The measurements apply to this machine and these workloads.

## Releases

See [Releasing Masrah](RELEASING.md) for tag validation, CI, the NuGet.org trusted publishing policy and post-publish verification.

## Real consumers

The card and Shofli migration branches support package references by default. For a side-by-side checkout with `Masrah` as a sibling directory, set `$env:UseMasrahSource = 'true'` to build against source. To test the packages, remove that setting and use `$env:MasrahFeed` pointing to the absolute path of `artifacts/packages` as an additional restore source. If the machine requires package source mapping, map `Masrah` and `Masrah.*` to the local source. Use fresh package versions for iteration: NuGet caches an ID/version pair.

The optional Shofli integration runs the scripted demo with no network, media toolchain or model. Set `SHOFLI_DLL` to its built `net11.0/shofli.dll` and run `node verify.mjs --shofli` from `tools/terminal-tests`.
