# Consumer migration decisions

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

## Validation sequence

1. Build and test both production checkouts. Capture each Shofli scene at 40×16, 80×24, 132×42 and 266×69, `--time 9`, before editing. Record the time-sensitive history fixture on the same date.
2. Exercise the migrated Shofli checkout first with sibling Masrah projects (`-p:UseMasrahSource=true`), then with `-p:MasrahVersion=<private build>` and a feed mapped to the candidate archives. Use `dotnet test --solution Shofli.slnx -c Release -p:CopilotSkipCliDownload=true --no-progress`. Set `SHOFLI_TEST_CLIP` to an approved local clip for the real Replay and FFmpeg integration test. Test the card with `dotnet test MoaidHathot.slnx -c Release`, and again with `-p:UseMasrahSource=true`.
3. Set `SHOFLI_DLL` to the migrated `net11.0/shofli.dll` and run `node tools/terminal-tests/verify.mjs --shofli`. The offline path opens F5, switches mouse tracking twice, starts a demo, watches the filmstrip and navigates the verdict. Use `--tools` for Pulse and DevTools. On a machine with Edge installed, `MASRAH_BROWSER=msedge` selects it.
4. For the local Windows run, 33 of 44 ANSI captures matched exactly. The other 11 differed in escape formatting/colors or block glyphs. Removing SGR and replacing each U+2580–259F glyph with one space preserved every row and all remaining glyph positions. This is a layout check, not pixel identity. Review the photo areas on physical terminals before rollout.
5. Before publishing Shofli, pin a publicly available package with these APIs. Check the six target RIDs, both tool names, bundled Copilot runtime files, live review permissions, evidence linkage and cleanup using authorized material. Private package builds and the demo path alone do not verify that rollout.
