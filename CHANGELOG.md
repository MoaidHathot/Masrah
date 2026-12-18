# Changelog

## Unreleased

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
