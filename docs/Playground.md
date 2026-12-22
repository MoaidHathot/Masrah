# Playground field guide

From a clone: `dotnet run -c Release --project src/Masrah.Playground -- workshop`. Replace `workshop` with any key from `--list`. A truecolor terminal around 120×40 is a good starting point. `F1` opens the gallery, `F2` the source viewer and `F12` the inspector. The original [Soundings](../examples/Soundings) remains the opening scene.

## Adaptive artwork

The Playground starts in **Auto**. It measures drawing, encoding, output and gaps between live frames. On a graphics-capable terminal the artwork can move between **Cells → Low → Medium → High → Native** as the load changes. Auto also sharpens held views. Text and controls keep their cell layout.

![Side-by-side exports of Midnight Express, Lanterns of Acre, Prism Relay and Chromatic Tide at Cells, Medium and Native quality](artwork.jpg)

Press **F9** in a scene with artwork to adjust it while it runs. **− / +** or **Left / Right** locks a lower or higher level. **A** resumes Auto and **H** jumps between cells and the highest level that fits. **Enter**, **Esc** or **F9** closes the bar. Your preference follows you through the gallery; each new scene starts its own measurements. Try `--fps 30` to allow more detail per frame.

```sh
dotnet run -c Release --project src/Masrah.Playground -- acre --view port --detail auto
dotnet run -c Release --project src/Masrah.Playground -- train --detail medium
dotnet run -c Release --project src/Masrah.Playground -- prism --detail high --fps 30
dotnet run -c Release --project src/Masrah.Playground -- plasma --detail native --export tide.png --width 144 --height 46
```

| Artwork | Scene keys |
| --- | --- |
| Illustrated scenes | `soundings`, `train`, `acre`, `aquarium` |
| Shaders, particles and space | `plasma`, `particles`, `solar-system`, `raytracing`, `observatory`, `afterglow` |
| Interactive worlds | `prism`, `workshop`, `flight`, `city`, `turntable` |
| Artwork inside a user interface | `dashboard`, `studio`, `lumina`, `atelier`, `skyport` |

Outside the bar, Soundings and Acre also take **− / +**, **A**, **H** directly. Midnight Express keeps **− / +** for speed, Prism keeps **H** for hints, and the map and mesh views retain their zoom keys. Studio and Turntable honor explicitly selected character modes. For deterministic PNG, SVG and GIF output choose a fixed bitmap level (`low` through `native`). See [sample sizes](../examples/Soundings#seeing-the-fine-details) and the [application API](Architecture.md#adaptive-artwork).

## Hands-on feature tour

[Patchwork](../examples/Patchwork) reads real Git history with `patchwork --repo .`. Omit `--repo` for an offline sample. Press `?` for keys, `/` to filter, `F` for files and `Ctrl+F` to search a patch. The standalone example uses the current repository by default.

| Exhibit | Try this |
| --- | --- |
| `turntable` | Open the orrery or use `--mesh part.stl`. Orbit with arrows or drag, Shift to pan, wheel or +/- to zoom. W wireframe, P projection, A auto-orbit, R fit, N pick, M material, L light, F6 pixel mode. |
| `lumina` | Play a live light show. Change looks with L. Fire a burst with B, the cue list, the shortcut bar, the button, F3 search or a right-click on the stage. J rebinds the burst. G then F launches the finale. G then X opens a blackout confirmation; G then R resets. Drag the mixer divider. |
| `atelier` | Create a personalized festival pass with the searchable city list, numeric input, date picker, range handles, tags and color picker. F4 cycles steps, F5 toggles the full preview, F3 issues a demo pass. |
| `skyport` | Work a simulated 10,000-flight departure board. Arrows choose a cell, Space sorts, Shift+left/right resizes, Enter edits the gate. F4 dispatches, F5 filters and F6 assigns a gate. F7 selects notes on a wide screen or switches panes on a compact screen. Drag the splitters to resize. |

## Prism Workshop

The editor starts with the first Prism Relay layout. `1`–`8` load other templates, `N` clears the bench. Select a tool from the tray or press `B` to cycle. Drag from the tray to place it or paint a stroke across the board. Arrows move the cursor; Space paints, Delete erases. A stroke is a single undo step. `U` undoes, `Y` redoes. `P` opens commands.

The toolbar reports the number of solutions and par, the fewest turns to reach one. Empty, solved and impossible arrangements are editable. `T` starts a test of a solvable, unsolved arrangement. Click a mirror to rotate it or move with the arrows and press Space. `H` selects a useful turn. Press `T` again to restore the design.

Share the **entire `PR1:` line** from design mode, including trailing dots. Paste it into a focused bench with bracketed paste. A diagram has 54 symbols in reading order: `.`, `/`, `\`, `S`, `Z`, `#`, `+`, uppercase `RGB` sources and lowercase `rgybmcw` receivers. `S` and `Z` are splitters. The 12-rotor limit bounds exhaustive analysis to 4,096 orientations. Import errors preserve the current work. [Optical rules](../examples/PrismRelay).

## Masrah Studio

The `studio` exhibit is the motion editor. `examples/Studio` is still the small introductory workflow sample. Press **H** for an in-app walkthrough. Select a layer directly on the artwork or from the list, move the playhead, then drag the actor to create a key automatically. Click a diamond on the timeline and drag it to retime a key. The inspector appears when there is room for three panes. `Tab` changes focus. In the preview, arrows scrub, Shift+arrows nudge, `Home`/`End` jump, and dragging the timeline seeks directly.

| Keys | Action |
| --- | --- |
| `P`, `K`, `Delete` | Play/hold, set a key, remove the key at this time |
| `A`, `D`, `B`, `T` | Add a star, disc, box or triangle |
| `O`, `Z`, `Y`, `I`, `R` | Add ring or diamond, duplicate, toggle visibility or rename |
| `C`, `W`, `J`, `L` | Copy and paste poses, seek previous or next key |
| `G`, `E`, `S`, `F5`, `N` | Snap to a 10-unit grid, cycle easing, change playback speed, focus the preview, or try another starter scene |
| `Ctrl+D`, `Ctrl+Z`, `Ctrl+Y` | Delete a layer, undo, redo |
| `Shift+↑/↓` on the layer list | Reorder layers, also available via drag |
| `M`, `V` | Preview in a different cell mode or toggle preview-only grading |
| `F3`, `F6` | Commands, file prompt |

**Files:** `F6` accepts a path relative to the working directory or an absolute path. A new `.json` saves the document, `.cs` generates project source, `.gif` renders the 320×180 animation and `.png` exports the current frame at 960×540. Enter an existing `.json` to load it or an existing PNG/JPEG/GIF to import a still. Use a new filename for every export. The editor embeds imported RGB data. Run generated `Program.cs` in a .NET 10 console project referencing the matching `Masrah.Creative` package. The CLI can also export the initial project: `studio --export scene.cs` or `studio --export scene.json`.

## More exhibits

| Key | Interaction |
| --- | --- |
| `flight` | Use short taps of the arrow keys to steer through gold gates. W/S throttle, V wireframe, R restart, P hold. |
| `observatory` | Select a star, wheel to zoom around the pointer, arrows to pan. +/- zoom, N next star, Enter center, R reset. |
| `switchyard` | Route each service before the switch locks. 1/2/3 or click a platform. An occupied platform blocks the train. P pause, N step. |
| `workbench` | Paint a 20×14 sprite. Shift+drag selects a rectangle, G fills, E erases, I samples, L changes layer, U/Y undo/redo. Tab to the RGB/HSV picker. S writes a new `sprite.png` in the working directory. |
| `afterglow` | A synthesized, silent PCM visualizer. 1–3 select the oscillator. Up/down change tempo, left/right seek. P hold. |
| `city` | Click or use arrows and Enter to build. 1 home, 2 turbine, 3 tower, 0 sell. Reach 40 residents while maintaining power. Wheel or +/- zoom, P pause. |
| `archive` | Search the embedded documentation offline. Tab to results, Enter read, F3 search, Backspace history from the reader. |
| `markdown` | [Folio](Markdown.md): `/` or F3 find, `V` colored source, `i` live edit, Ctrl+S save, `w` width, `T` light/dark. Ctrl+wheel or `+`/`-` to resize. `v` or click to inspect; wheel zoom, drag pan, `0` fit, `1` original, `n`/`p` next/previous. Try `--document docs/Reader.md --reading-width 180 --image-rows 28`. |
| `desk` | [Field Desk](Content.md): F3 interactive logbook, F4 diff (Space for unified), F5 streaming messages, F6 notebook (F9 to run), F7 source. F12 inspects cached regions. |
| `backstage` | See CPU, working set and managed heap of the running Playground. Arrows switch graphs. Tab to history, End follows, P freezes. |
| `doctor` | Inspect hints, geometry and live terminal reports. `L` opens the compatibility lab, `M` toggles mouse capture. Arrows and `Y`/`N` record visual checks. Only paste length is displayed. |

## Terminals

`--image auto` chooses Kitty for `xterm-kitty` with `KITTY_WINDOW_ID`, iTerm2 for `TERM_PROGRAM=iTerm.app`, otherwise the existing negotiated Sixel path. Automatic APC/OSC selection is skipped under tmux and screen. Kitty and iTerm2 are inferred, not positively probed. Override with `--image kitty`, `iterm`, `sixel` or `blocks`. Forced protocols require support in the terminal and any intermediate multiplexer. Snapshots use portable cells.

`NO_COLOR=1` and `--color none` allow keyboard interaction with cursor positioning on a live terminal. `--plain`, redirection, CI and `TERM=dumb` preserve snapshot behavior. `--linear` prints semantic control labels when present. `--inline 30` uses a keyboard-only region without the alternate screen. Keep the region's output stream exclusive, and leave room for it in the terminal.

## Record and export

Pass these as Playground arguments. Export and recording paths must be new.

```sh
prism --record session.masrah --record-text
prism --replay session.masrah
workshop --export bench.svg
flight --time 1 --export flight.png
prism --film --fps 12 --frames 120 --export circuit.gif
afterglow --fps 12 --frames 36 --export pulse.html
train --fps 24 --frames 72 --export train.cast
```

Replay feeds recorded input, sizes and frame times through the same scene and prints the final screen. Use the same exhibit and initial options. Recording is opt-in. Regular text, including printable shortcuts and paste, requires `--record-text` in this checkout. Protected editors always redact payloads. File operations in the editors require a live session. Network data, wall-clock samples and external file contents are not reconstructed by an input trace. For output-only playback use HTML or asciicast. PNG/GIF use Masrah's portable pixel font; SVG/HTML preserve text. Use the browser-based [recording harness](Development.md) for screenshots with terminal fonts.
