# Content engine: investigation and verification

Goal: reduce work during a user gesture, preserve the logical item under the pointer, keep the app usable on text terminals, and expose enough evidence to distinguish rendering, transport and input costs. Baseline is `825024a` (Masrah 0.5.0-alpha.5); the companion readmd starting point is `20e8461`.

## Research and decisions

1. **Geometry, input and camera.** [xterm reports and mouse protocol](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html), [Win32 wheel deltas](https://learn.microsoft.com/windows/win32/inputdev/wm-mousewheel) and [ConPTY's constants](https://github.com/microsoft/terminal/blob/main/src/terminal/parser/InputStateMachineEngine.hpp) explain the different input units. The emulator showed a 9.375 px advance. The lab initially reported 9.454 because one column had been reserved to prevent wrapping. Measure the full terminal, then apply drawable bounds. PTY regression checks both the pitch and eight detents reaching 200%.
2. **Diff and diagnostics.** [Kitty graphics](https://sw.kovidgoyal.net/kitty/graphics-protocol/) separates uploads from placement and cropping. [iTerm2](https://iterm2.com/documentation-images.html) accepts cell dimensions. Sixel needs physical raster sizes. Repeated placement searches were expensive even when the terminal received nothing. Compare in order first, index sufficiently large sets on a miss, preserve separate identities for duplicate occurrences. For text-only bands test the actual DECSTBM + SU/SD byte stream by replaying it in xterm.js. The PTY can translate those instructions; transmission after ConPTY is a separate measurement.
3. **Text and document scale.** [VS Code's piece tree](https://code.visualstudio.com/blogs/2018/03/23/text-buffer-reimplementation), [CodeMirror's immutable snapshots](https://codemirror.net/docs/guide/), and [TanStack's virtualizer](https://github.com/TanStack/virtual/blob/main/packages/virtual-core/src/index.ts) motivated persistent pieces and estimated heights with anchor correction. The first jump-to-end check exposed premature clamping before measurement. Preserve the requested index until the target is measured. Check edits against a string model, and keep caret offsets distinct from cells using [grapheme clusters](https://www.unicode.org/reports/tr29/), [line breaks](https://www.unicode.org/reports/tr14/) and [bidi layout](https://www.unicode.org/reports/tr9/). [CommonMark](https://spec.commonmark.org/0.31.2/) has document-level definitions; the virtual reader shares one parse tree.
4. **Media, typography and clipboard.** Use [HarfBuzz](https://harfbuzz.github.io/what-is-harfbuzz.html) for glyph placement, immutable RGB/RGBA rasters for the terminal and explicitly selected local tools for PDF or diagrams. Verify D2 pixels, two-page PDF extraction and render dimensions, animation timing, transparent edge resampling, and cancellation of duplicate and obsolete requests. Windows [clipboard formats](https://learn.microsoft.com/windows/win32/dataxchg/standard-clipboard-formats) require different ownership, strides and alpha handling. Unit tests use synthetic data. No desktop clipboard read is needed for the ordinary suite.
5. **Application controls.** Test both panes of a diff against the original strings. Notebook callbacks have explicit registration and revision lifetimes. A late result after editing must not replace current output. [LSP 3.17](https://microsoft.github.io/language-server-protocol/specifications/lsp/3.17/specification/) uses negotiated positions; tests simulate a UTF-16 service, including an emoji before the cursor. The host supplies the transport. Field Desk tests switch tabs, edit, run the station count, and return to the original scroll position.
6. **Integration.** Keep desktop assets out of the core and test the actual packages. A cold package restore exhausted the source volume with native debugging assets. The test project now resolves the current host RID, and the consumer can use a separate scratch volume. Run the live terminal tests against a consistent output directory, separately from repacking it. The readmd fixture tests now also work with `--artifacts-path` on another volume.

## Measurements

Windows x64, .NET 10 Release, tiered compilation disabled, seven timed batches after warm-up. Elapsed numbers refer to these workloads on this machine. Allocations are managed bytes on the caller thread only. They exclude terminal rendering, subprocesses, worker threads and native memory. Re-run on the intended target.

| ContentProbe operation | Baseline median | Development median | Other result |
| --- | ---: | ---: | --- |
| Unchanged 120×40 canvas, 1 placement | 48.68 µs | 44.60 µs | zero bytes emitted |
| Same, 256 placements | 233.29 µs | 53.42 µs | zero bytes emitted |
| Same, 1,024 placements | 2,969.01 µs | 82.25 µs | zero bytes emitted |
| Scroll 120×40 dense text by one row | 97.90 µs | 56.06 µs | 5,126 → 200 encoded bytes |
| Edit and look up cursor line, 100k ASCII lines | 6,361 µs | 1.05 µs | 8,400,586 → 1,019 B |
| Same, Arabic, CJK and emoji | 37,536 µs | 5.15 µs | 12,801,176 → 1,294 B |

The edit experiment inserts a single character at the middle line. It does **not** materialize the string, parse a Markdown preview or present a frame. A separate 100k-line edit **including** source painting at 120×40 measured 149.49 µs and 38,323 B with a warm syntax cache.

The scroll experiment measures raw writer output. The test browser also applies a sequence of verified upward and downward scrolls to a 96×25 xterm.js screen and checks the header, body, wide glyphs and footer. In the companion readmd test the Windows PTY delivered 4,711 characters for a scroll down and up. That stream did not preserve explicit SU/SD commands, so the encoder's byte reduction should not be treated as a prediction for the PTY or for all readers.

Two different tasks on an already parsed 10,000-paragraph document: complete layout took 27.43 ms, 12.0 MB and produced 19,999 rows. Reflowing **and painting the visible 40 rows** with `VirtualDocument` took 0.175 ms, about 174 KB and measured 24 blocks. Complete layout remains available. The mixed-script 100,000-paragraph stress sample took 404 ms to parse and initialize; subsequent random jumps plus reflow and painting took 0.944 ms median. Virtualization does not eliminate parsing.

A 384×108 grid at 10×20 pixels, zoomed to 8×, used four tiles. Under a simulated 50 ms previous write, the preview sampled 159,367 pixels. After settling it sampled 8,294,400 pixels (one 3840×2160 viewport). This is a sample count, not a measured 4K terminal frame rate. The budget is for source samples, not final Sixel bytes.

### Existing scenes

An initial five-pair comparison was noisy (Soundings ranged from 1.32 to 1.69 ms in the changed build). Following an in-place cell comparison optimization, seven alternating before/after processes produced these medians in µs/frame at 120×40. Managed allocations and total encoded byte counts agreed in all six pairs of workloads. Small time differences are not statistically conclusive.

| Scene | Baseline | Development | UI bytes/frame | Total wire bytes |
| --- | ---: | ---: | ---: | ---: |
| Station | 130.8 | 122.9 | 200 | 0 |
| Forms | 155.2 | 139.8 | 312 | 1,305,177 |
| Prism | 340.5 | 320.7 | 192 | 8,149,864 |
| Train | 935.5 | 869.7 | 152 | 8,945,462 |
| Acre | 1,553.2 | 1,525.6 | 3,034 | 48,334,938 |
| Soundings | 1,690.7 | 1,689.5 | 256 | 34,061,431 |

## Reproduce

```powershell
dotnet build Masrah.slnx -c Release
dotnet test Masrah.slnx -c Release --no-build
$env:DOTNET_TieredCompilation = '0'
dotnet tools/ContentProbe/bin/Release/net10.0/ContentProbe.dll --stress artifacts/content-current.json
./tools/compare-frames.ps1 -Baseline 'path/to/baseline/FrameProbe/bin/Release/net10.0' -Runs 7
node tools/terminal-tests/verify.mjs --content
```

To run package checks with isolated space for native libraries and debug assets:

```powershell
./tools/pack.ps1 -Version 0.5.0-content.2 -OutputDirectory artifacts/content/feed2
./tools/smoke-test.ps1 -Version 0.5.0-content.2 -Feed artifacts/content/feed2 -Scratch $env:TEMP
```

Build the original `tools/FrameProbe` in its own checkout. For ContentProbe comparisons, run only the common cases on the baseline: omit `AllowScrollRegions`, `HintScroll`, `VirtualDocument`, `--scroll-sample` and `--stress`. Use `npm ci` under `tools/terminal-tests` and an installed Playwright browser. `MASRAH_BROWSER=msedge` selects a local Edge. Set `MASRAH_MEDIA_DLL` to the built MediaLab DLL for live shaping and zoom, `READMD_DLL` for the companion reader. `MASRAH_TEST_D2` names the D2 executable and `MASRAH_TEST_POPPLER` names the Poppler binary directory for the integration test. The local checks used D2 0.12 and Poppler 26.09. The CLI media providers require separate installations. Observations on ConPTY and xterm.js do not establish behavior on physical Kitty/iTerm2, alternate fonts or all clipboard providers.

| Repaint reasons | Terminal evidence |
| --- | --- |
| ![Spotlight regions](desk-inspector.png) | ![Compatibility checks](doctor-compatibility.png) |
