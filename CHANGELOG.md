# Changelog

## Unreleased

## 0.6.0-alpha.1

- **Package changes:** The 19-package release keeps the existing C# namespaces but consolidates assemblies. Replace `Masrah.Elm` and `Masrah.Reactive` references with `Masrah.State`, `Masrah.Export` with `Masrah.Creative`, and `Masrah.Automation` with `Masrah.Testing`. The document controls ship in `Masrah.Markdown` and clipboard support in `Masrah.Hosting`. Rebuild all consumers against the same release. See the [migration table](docs/ConsumerMigration.md#package-changes-in-060-alpha1).
- Added variable-height virtual documents, content anchors, interactive fences, a persistent text buffer, rich text layout, and the **Field Desk** source, chat, diff and notebook exhibit. See [content controls and measurements](docs/Content.md).
- Added `Masrah.Media` as an optional assembly. The Media Lab sample exercises shaping, math, raster/vector media, local renderers and PDF pages.
- Added precise terminal geometry, wheel magnitudes, camera gestures, bounded zoom and tile sampling, cached regions, optional text scroll regions, resource budgets, and the compatibility lab. F12 shows what a region repainted and why.

## 0.5.0-alpha.5

- Added [Masrah.Markdown](docs/Markdown.md), an optional Markdig-based reader and editor with wrapped search and selection, local editing with disk conflict checks, syntax-colored source, responsive galleries and source-line navigation. The core library still has no runtime dependencies.
- Explore the new **Folio** exhibit with `dnx Masrah.Playground@0.5.0-alpha.5 -- markdown`. Open your own file with `--document file.md`. Inline pictures default to one third of the viewport, bounded to 6–18 rows.
- Added clipped image windows, alpha-preserving Kitty and iTerm2 output, reuse of Kitty uploads, and measured Sixel tile sizes for fractional cell widths. Added opt-in text sizing negotiation and support for reverse and strikethrough styles.

## 0.5.0-alpha.4

- `Stage.WithAdaptiveQuality()` brings automatic and manual detail to pixel, shader and 2D drawing. `Frame.Artwork` and `ArtworkLayer` support mixed text/graphics, per-region policies and custom owner loops. The Playground's **F9** detail bar and `--detail` presets cover 20 scenes, including Acre, Midnight Express, Prism Relay, Studio and Turntable.
- Soundings adapts to live rendering and output costs. Use **− / +** to set detail, **A** to resume Auto, **H** for native HD or cells and **Space** to hold. Fixed `--detail` presets also work for PNG, SVG and GIF artwork. The field guide follows terminal pixel density.
- Added `Frame.PreviousTiming`, `Terminal.PresentTimed`, `AdaptiveQuality`, `ImageTiles` and `ImageFit.FastStretch` for [adaptive artwork](docs/Architecture.md#adaptive-artwork), including scaled Sixel runs, terminal-side raster scaling and reuse of unchanged regions.
- The Playground's **F2** source panel keeps visible artwork at its selected detail. Sixel tiles use a consistent artwork background, preventing the flickering vertical seam in Circuit City.
- Stabilized Sixel colors across animated artwork frames. Boats and waves in Acre no longer make the sunset shimmer at Low detail; lighting and scene changes can still refresh the palette.

## 0.5.0-alpha.3

- Added `AnsiText.Style` for scrollback and command output. It shares the fullscreen palette encoder, supports foreground, background and text attributes, and emits plain text for disabled color or redirected output.
- Added `RgbImage.FromSurface` to capture procedural artwork at sample resolution, including odd pixel crops. Reuse the immutable result for stable native image placements. See the [consumer guide](docs/ConsumerMigration.md).

## 0.5.0-alpha.2

- Added `AsciiDecorationsOnly` for ASCII drawing with Unicode content, `DisplayText.Prefix` for grapheme-safe cell budgets, and an ASCII truncation marker. `Ascii` alone remains strict.
- Added `VisualLine.Window` and `Direction.Logical` in Masrah.Globalization. Custom editors can now use one projection for scrolling, caret placement and pointer hits. Standard fields also reserve space for a wide grapheme under the caret.
- Added automatic image protocol filtering and `Terminal.ActiveImageProtocol` for applications that need transport-aware sizing and labels. See the [consumer integration guide](docs/ConsumerMigration.md).

## 0.5.0-alpha.1

- Added live terminal settings, configurable viewport budgets, custom editor bindings, scroll reflow policies, explicit dialog confirmation, grapheme-level bidirectional layout and unpadded image fitting.
- Added MasrahApp and optional Masrah.Reactive, Masrah.Extensions.Hosting and Masrah.Charts packages. Explore market data, spatial plots, offline maps and force-directed networks.
- Added Masrah.Pulse with EventPipe process monitoring and a loopback OTLP/HTTP JSON receiver, and Masrah.DevTools with live opt-in local frame inspection, timing, replay scrubbing and comparisons.
- WebStage renders Lanterns of Acre, its postcards and Prism Relay at display resolution with an adaptive option and terminal fallback. Try the WebAssembly component gallery, C# worker, API index and performance viewer.
- Added creative brushes, SVG paths and transforms, skinning, morph targets, sparse glTF, GLB, cubic animation, metallic-roughness shading, atmosphere and environment maps.
- Added frame-cost and terminal-latency reports in CI. See [application guide](docs/Applications.md) for commands and current constraints.

## 0.4.0-alpha.1

- Added opt-in semantic trees, hierarchical test locators, real Patchwork row and checkbox interactions, semantic CLI output, failure artifacts and policy-controlled development automation over stdio MCP.
- Added the optional Elm model loop with registered-message verification, pluggable drivers, an interactive CueList sample, and eight Roslyn diagnostics with fixes for animation scheduling and missing labels.
- Added opt-in terminal probes, enhanced keyboard negotiation with press/repeat/release reports, and safe default input-trace redaction. Pass `--record-text` for ordinary printable events.
- Added sextant rendering, joined panel borders, STL import and `turntable`, an interactive 3D mesh inspector. Optimized truecolor formatting, quadrant fitting, clipped fills and static table redraws.
- Soundings gulls cross the bay in one direction with staggered wingbeats and glides. WebStage now draws all six field guide illustrations at the selected scene quality and reports the actual illustration size, even when paused.
- Added `patchwork`, a keyboard-first local Git review desk with history and file search, colored hunks, pins, session notes, pending filters and Markdown export. Run `examples/Patchwork` directly, or try `patchwork --repo .` in the Playground.

## 0.3.0-alpha.1

- Added three hands-on exhibits: `lumina` for commands, `atelier` for controls and `skyport` for responsive workspaces. The gallery now contains 29 exhibits.
- Studio adds a clickable toolbar, on-canvas shape selection, grid snapping, retiming, per-layer easing, pose copy/paste, starter projects, duplicate/rename, focus mode and PNG export.
- WebStage now draws Soundings from the original C# paths at device resolution. The player includes quality, frame-rate, playback and fullscreen controls.
- Added scoped commands, focus groups, nested modals, pointer capture, drag selection, cancellable operations, bounded streaming, navigation history and typed results. Scene factories let the gallery load editors and simulations only on demand.
- Added interactive monochrome output, inline keyboard sessions, Kitty and iTerm2 image transport, PNG output and animated GIF decoding in the optional Stb adapter. `--plain` still requests an escape-free snapshot.
- Added 2D cameras, transformed clipping and picking, dirty-region artwork caching, retargetable layouts, explicit motion policies and bounded fixed-step updates.
- Added optional Workspaces, Creative, ThreeD, Export and Globalization libraries plus six project templates. Extended Testing with trace replay, cell snapshots and visual differences. `F12` inspects focus, hit regions, input and timing.
- Added `workshop`, `studio`, `flight`, `observatory`, `switchyard`, `workbench`, `afterglow`, `city`, `archive`, `backstage` and `doctor`; added a standalone WebAssembly example. Soundings remains first.
- Added `prism`, an eight-room optical puzzle with keyboard and mouse controls, color mixing, undo, shortest-route hints and a replay. Use `prism --level 8` to try the finale.
- Added `acre`, a three-view tour of the Old Port, Khan al-Umdan and the Templars' Tunnel. Includes interactive illustrated postcards, sunset and moonlight, animated lanterns and a parallel ray-cast tunnel.

## 0.2.0-alpha.2

- Soundings opens the Playground with a Puget Sound tour, a clickable field guide, breach particles, animated aurora and wind-driven rain. Use `1`/`2`/`3` for camera views and `R`/`N` for weather and light. Midnight Express remains available as `train`.
- The Playground now uses the engine's 60 FPS default. Use `--fps 30` or `--fps 24` for slower terminals.
- The Great Wheel turns, the Space Needle and downtown windows light up, and a lighthouse beam sweeps the waterfront. Breaching orcas are clipped at the waterline so reflected light continues across the foreground.
- Water reflections now follow the Space Needle elevator, city lights and aurora. Orcas breach at different distances and two floatplanes cross on independent near and far routes.

## 0.2.0-alpha.1

- Added composable inputs, choice controls, menus, command palettes, modal dialogs, tooltips, notifications, tables, trees, virtual lists, read-only file browsing, charts and a Markdown viewer.
- Added fluent forms, two-way binding, sync/async validation and more headless input helpers. Try the `forms` and `station` Playground exhibits.
- Control routing now consumes handled events before scene shortcuts and draws. `Stage.Intercept` still sees inputs first. Use unique control IDs. Ctrl+A now selects all text; Home moves to the beginning.
- Corrected focus changes in batched input, empty field cursors covering placeholders, and native images covering controls. Reused text state across draws.

## 0.1.0-alpha.2

- Added opt-in `Frame.ParallelShader` and `PixelSurface.ParallelShader` for independent pixel functions, plus faster cell conversion and ANSI output.
- Reused Sixel scratch buffers, quantized colors on demand and cached native packets as wire bytes. Hidden Spotlight now uses the live writer's measurements.
- Improved animation pacing on Windows with a session-local high-resolution timer.

## 0.1.0-alpha.1

- First .NET 10 alpha of the Masrah renderer, optional Stb adapter, headless testing package and Playground .NET tool.
- Added terminal input, responsive layout, native Sixel images, differential UTF-8 output, animated text, scenes and custom pixel graphics.
- Added Midnight Express, the Spotlight diff inspector, a source viewer and nine other interactive exhibits.
