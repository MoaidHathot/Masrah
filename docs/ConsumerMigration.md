# Consumer migration decisions

## Package changes in 0.6.0-alpha.1

Replace the package or project references below, keep the `using` directives, and rebuild with all Masrah dependencies on `0.6.0-alpha.1`. Each combined package now ships one assembly. There are no forwarding packages. Do not reference a 0.5 assembly alongside its replacement.

| Old package or development project | Install instead | C# namespaces |
| --- | --- | --- |
| `Masrah.Elm`, `Masrah.Reactive` | `Masrah.State` | `Masrah.Elm`, `Masrah.Reactive` |
| `Masrah.Automation` | `Masrah.Testing` | `Masrah.Testing`, `Masrah.Automation` |
| `Masrah.Export` | `Masrah.Creative` | `Masrah.Creative`, `Masrah.Export` |
| `Masrah.Documents` (local preview) | `Masrah.Markdown` | `Masrah.Markdown`, `Masrah.Documents` |
| `Masrah.Clipboard` (local preview) | `Masrah.Hosting` | `Masrah.Hosting`, `Masrah.Clipboard` |

`Masrah.Media` is a separate opt-in for Skia, HarfBuzz and SVG. The smaller `Masrah.Imaging.Stb` decoder and the dependency-free `Masrah` core work without it. `Masrah.Extensions.Hosting` remains the Microsoft.Extensions adapter. `Masrah.Mcp` still requires a separate opt-in.

## Earlier integration decisions

Reference builds: Masrah `ed147ac`, Shofli `a94a856` (.NET 11), MoaidHathot `83ee764` (.NET 10). The earlier Shofli prototype targets a different product version. Compare against current `main`, with the same app version and clock.

| Request | Decision and acceptance criterion |
| --- | --- |
| M1 live settings | `Terminal.Reconfigure` keeps the lease, input queue and writer. Invalidating the writer preserves the previous Kitty IDs for cleanup. Change mouse and image settings without popping the alternate screen. Keyboard protocol and plain startup are session decisions. |
| M2 budget | Default limits stay at 400×160. `new Viewport(262_144)` reserves one physical column and caps width **before** dividing the budget. Test ultrawide, portrait and extreme reports. |
| M3 direction | `Masrah.Globalization` owns ICU; `Canvas.TextTransform` is optional. `Bidi.Layout` maps sanitized logical offsets and terminal columns for a whole line. Resolve Markdown styles and links by logical offset. Search, export and clipboard remain logical. Check both ICU and fallback builds. |
| M4 image limits | `ImageGeometry.Fit` centers a rectangle after applying the encoder budget and physical cell aspect. Block rendering uses 2×4 samples. |
| M5 fitted pixels | `RgbImage.Fit` returns an unpadded thumbnail; `Resize(..., ImageFit.Contain)` still creates an exact-size matte. The app keeps JPEG quality, captions, timestamps and sheet placement. |
| M6 editing | Use the engine's grapheme-aware editor with a key map. Map Ctrl+A to Home in Shofli. The default remains select-all elsewhere. |
| M7 controls | Limit labels and hints by column width. Allow backdrop exclusion. Card geometry, branding and motion stay under application control. |
| M8 runs | Preserve style and link information during reordering. Keep product Markdown parsing and timestamp linking in the consumer. |
| M9 reflow | `ScrollState` offers clamp, relative and pinned-end behavior plus page overlap. A selected business item is a stronger anchor than a percentage; keep that identity in the consumer. |
| M10 pacing | Use `FramePacer` for deadlines and a disposable `FrameWait` for polling. A producer can call `Wake`; a native animation wait checks within an eight-millisecond slice. Preserve Shofli's update, input, watch-event order. |
| M11 tests | `CanvasCapture` retains cell styles, targets, placements and transport counters; a plain owner loop can drive the public parser and reports. Use real PTYs for mouse, image, mode and cleanup behavior. |
| M12 approval | Opt-in explicit dialog keys in Masrah. Keep one-shot decisions and work cancellation in Shofli. Invalidate stale click targets on resize, new proposal and resolution. Enter denies. |

## Review 01 · custom owner loops

The first review used `0.4.0-dev.204`. By `0.5.0-alpha.1`, Masrah had full-line visual mapping and Shofli used package references by default. `0.5.0-alpha.2` introduces these opt-in policies:

```csharp
var display = new DisplayOptions(Ascii: true)
{
    AsciiDecorationsOnly = true,
    AutomaticImages = ImageProtocols.Sixel,
    Viewport = new Viewport(262_144)
};
var canvas = new Canvas(132, 42)
{
    Ascii = display.Ascii,
    AsciiDecorationsOnly = display.AsciiDecorationsOnly
};
canvas.Box(canvas.Bounds, Rgb.Cyan);
canvas.Text(2, 1, "café · 180°C · 界", Rgb.White);
```

- **SM-02.** `Ascii` by itself retains strict ASCII. With `AsciiDecorationsOnly`, `Text` and text editors keep sanitized Unicode and its cell widths. Use `Set`, borders, pixel surfaces and ASCII UI labels for decoration. `DisplayText.Prefix(text, columns)` fits whole graphemes without a marker; `DisplayText.Truncate(text, width, asciiEllipsis: true)` changes only the generated suffix. Native images remain off in either ASCII mode. `Stage` propagates the policy to its canvas and layers.
- **SM-03/04.** Custom fields that show no selection should map Shift+navigation to movement with `TextField.KeyMap`. Keep a visual window for the last presented string: `var view = Bidi.Layout(text).Window(width, cursor, Bidi.RightToLeft(text));`. Draw with `view.Draw(canvas, x, y, ink)`, highlight `view.CaretWidth` columns starting at `x + view.CaretColumn`, and pass `mouse.X - x` to `view.HitTest`. A negative hit indicates a clipped grapheme. Logical indices refer to sanitized UTF-16. `Direction.Logical` exercises the non-reordering fallback without ICU.
- **SM-05.** `AutomaticImages` limits auto-detection, including positive Kitty reports. `Sixel` as an allowed transport still requires terminal support and fresh or configured geometry. `Image: "sixel"` explicitly forces it. Use `terminal.ActiveImageProtocol` for labels, `ImageGeometry.Fit` and placement decisions, and `terminal.Writer.ImagePixels` for the cell size. A null protocol means cells. `NativeImageProtocol.Select` alone is only a preference.
- **SM-06/07/08/09.** Elapsed deadlines, operation-owned drafts, review authorization, theme names and CLI output contracts remain in Shofli. A confirm key or click is valid only for a presented proposal. The monochrome snapshot contract is UTF-8 without BOM, one LF per row, no ANSI.

## Review 02 · scrollback and native artwork

**SM-10.** Compatibility with old tool releases belongs in the consumer's backfill workflow. The new monochrome contract remains strict for both commands. Only a verified historical build may use its original styling and CRLF convention.

**SM-11.** Capture the live `TerminalCapabilities` after the final `Reconfigure`. Once the terminal session closes, use `AnsiText` for a report that stays in scrollback:

```csharp
var ansi = new AnsiText(display, Console.IsOutputRedirected);
Console.WriteLine(ansi.Style(" READY ", theme.Background, CellStyle.Bold, theme.Primary));
Console.WriteLine(ansi.Style("Finished.", theme.Text));
```

The formatter sanitizes text, keeps LF line breaks, uses the same 16/256/truecolor mapping as fullscreen cells, and resets styled spans. It emits no controls in plain mode. `InlineWriter` is for updating a live region instead. `node tools/terminal-tests/verify.mjs --shofli` checks the bytes on both sides of alternate-buffer exit, including an F5 change to no color.

**SM-12.** For procedural artwork on a native terminal, draw at the pixel dimensions of the placement. Each `PixelSurface` cell holds 2×4 samples, so round the surface **up** and capture just the usable pixels:

```csharp
int width = area.Width * cell.Width, height = area.Height * cell.Height;
var surface = new PixelSurface((width + 1) / 2, (height + 3) / 4);
var sketch = new Sketch(surface);
sketch.Circle(width / 2f, height / 2f, Math.Min(width, height) / 3f, Rgb.Cyan.ToVector());
var image = RgbImage.FromSurface(surface, new Rect(0, 0, width, height));
canvas.Image(area, image);
```

Use the terminal's active protocol, encoder limits and reported cell size before allocating. Reuse the surface and hold onto the immutable image between animation poses: recreating it at text frame rate causes a full native retransmission each time. Shofli keeps the cell renderer for ASCII, blocks, overlays and transitions. Run `node tools/terminal-tests/measure-shofli.mjs --verdict` with both DLL paths set to compare native frame gaps, navigation, output volume and paused redraws.

## Validation sequence

1. Build and test both production checkouts. Capture each Shofli scene at 40×16, 80×24, 132×42 and 266×69, `--time 9`, before editing. Record the time-sensitive history fixture on the same date.
2. Use `dotnet test --solution Shofli.slnx -c Release -p:CopilotSkipCliDownload=true --no-progress` for the pinned packages. Repeat with `-p:UseMasrahSource=true` in the checkout next to Masrah. Set `SHOFLI_TEST_CLIP` to an approved local clip for the real Replay and FFmpeg integration test. Test the card with `dotnet test MoaidHathot.slnx -c Release`, and again with `-p:UseMasrahSource=true`.
3. Set `SHOFLI_DLL` to the migrated `net11.0/shofli.dll` and run `node tools/terminal-tests/verify.mjs --shofli`. This exercises editing, resize, paused notices, settings, native graphics, navigation, Ask, export and terminal restoration. On a machine with Edge installed, `MASRAH_BROWSER=msedge` selects it.
4. Set `SHOFLI_BASELINE_DLL` to the original Shofli 0.4.1 DLL and run `node tools/terminal-tests/compare-shofli.mjs --verdict`. This preserves every raw capture and compares all decoded cells, counting block or ASCII ramp substitutions and the intentional `Esc x` label separately. `--color none` deliberately drops legacy styles. For the taller 266×69 portrait, `--verdict` independently checks the relocated text, a matched-height reference body and fixed overlay bounds. Inspect `artifacts/shofli-verdict-comparison/diff.json` and the paired ANSI files. Omit `--verdict` for the original fixed-height migration test.
5. Build `tools/FrameProbe` in Release, then run `node tools/terminal-tests/measure-shofli.mjs --watches` separately from other loads. It records synchronized output intervals, key-to-decoded-text latency, idle CPU and output, and working sets after three complete offline watches. The Windows PTY needs ConPTY with synchronized updates. These are local measurements, not CI thresholds.
6. **SM-01.** Pin a public package set and run an empty-cache package-only restore from an isolated checkout. Check the six target RIDs, both tool names, bundled Copilot runtime files, live review permissions, evidence linkage and cleanup using authorized material. Use `tools/smoke-test.ps1 -Full` in the Shofli checkout for both command names, specifying the corresponding package directory.
7. On Windows, `./tools/capture-windows-terminal.ps1 -Scene shofli-candidate -ShofliDll $env:SHOFLI_DLL` captures both native filmstrip and verdict from an offline Windows Terminal demo. Use `-Scene shofli-original -ShofliDll $env:SHOFLI_BASELINE_DLL` for the reference.
