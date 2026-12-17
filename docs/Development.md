# Development

Build from the repository root using the .NET 10 SDK. The solution targets `net10.0`, so .NET 11 applications can consume it too. The optional development tools below are not requirements for library users.

```powershell
dotnet build Masrah.slnx -c Release
dotnet test Masrah.slnx -c Release --no-build
dotnet run --project examples/HelloWorld -c Release
dotnet run --project examples/NightTrain -c Release
dotnet run --project examples/Studio -c Release
./tools/pack.ps1
./tools/smoke-test.ps1
```

The pack script uses the version from `Directory.Build.props` unless given `-Version`. It writes four packages to `artifacts/packages`. Smoke tests inspect the archives, install the playground in a temporary directory and run the separate `tests/PackageSmoke` consumer without project references. Its test-only NuGet configuration resolves Masrah from those archives and other dependencies from the cache populated by the build. Use matching `-Version` values for both scripts when overriding the default.

## Terminal integration

Use Node 22+, npm and Playwright Chromium. The PTY harness sends real keys and feeds terminal replies back to the process. It checks idle output, menu navigation, source, resize, text input, mouse support, Sixel and cleanup. Set `MASRAH_BROWSER=msedge` to use an installed Edge browser.

```powershell
cd tools/terminal-tests
npm ci
npx playwright install chromium
npm test
npm run preview
npm run record
```

Screenshots are written to `artifacts/preview`. `record` uses a single deterministic 240-frame `train --film` session at 12 FPS. The frame exporter uses form-feed separators. From the repository root with FFmpeg installed:

```powershell
ffmpeg -y -framerate 12 -i artifacts/preview/film/%03d.png -filter_complex "[0:v]fps=10,scale=800:-1:flags=area,split[a][b];[a]palettegen=max_colors=160[p];[b][p]paletteuse=dither=none:diff_mode=rectangle" -loop 0 docs/midnight-express.gif
```

On Windows, `./tools/capture-windows-terminal.ps1 -Scene train` captures only the Windows Terminal window it creates. Use `-XRay` to include Spotlight. This requires an interactive desktop.

## Benchmarks

```powershell
dotnet run -c Release --project benchmarks -- --filter '*' --job short --inProcess --artifacts artifacts/benchmarks
```

One local BenchmarkDotNet short run (Windows 11 x64, .NET 10.0.16, i9-14900KF, 120×40, three measured iterations) produced:

| Operation | Mean |
| --- | ---: |
| Diff an identical buffer | 34 μs |
| Change and encode one cell | 34 μs |
| Force a complete repaint of the test grid | 176 μs |
| Advance, draw and encode Midnight Express | 420 μs |

These measure in-process CPU work. They exclude PTY transport, terminal display, image encoding and the inspector. The idle test deliberately calls the encoder; a normally idle stage skips drawing altogether. Use the full benchmark job on your target machine before drawing conclusions from small differences.

## Releases

See [Releasing Masrah](RELEASING.md) for tag validation, CI, the NuGet.org trusted publishing policy and post-publish verification.

## Real consumers

The card and Shofli migration branches support package references by default. For a side-by-side checkout with `Masrah` as a sibling directory, set `$env:UseMasrahSource = 'true'` to build against source. To test the packages, remove that setting and use `$env:MasrahFeed` pointing to the absolute path of `artifacts/packages` as an additional restore source. If the machine requires package source mapping, map `Masrah` and `Masrah.*` to the local source. Use fresh package versions for iteration: NuGet caches an ID/version pair.

The optional Shofli integration runs the scripted demo with no network, media toolchain or model. Set `SHOFLI_DLL` to its built `net11.0/shofli.dll` and run `node verify.mjs --shofli` from `tools/terminal-tests`.
