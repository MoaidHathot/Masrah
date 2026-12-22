# Folio and the readmd renderer

## Run the experiment

From this checkout, run `dotnet run -c Release --project src/Masrah.Playground -- markdown` to read the offline Gallery. Use `--document docs/Reader.md` to open a [sample file](Reader.md) instead. Press `/` to find text, `n` or `N` to change match, `V` to view source and `T` to switch theme. Drag to select and press `y` for an OSC 52 copy request. A click on a picture opens the full-screen view; Esc closes it. Folio resolves bounded local raster files below the document directory. It displays external targets instead of opening them.

For the complete reader, run `dnx readmd@0.10.0-preview.2 -- --masrah --offline --background solid docs/Reader.md` or use the companion readmd checkout with the Masrah adapter. From the **Masrah** root in PowerShell:

```powershell
$masrah = (Get-Location).Path
$readmd = (Resolve-Path ../Readmd).Path
dotnet build "$readmd/Readmd.slnx" -c Release "-p:MasrahRoot=$masrah"
$env:READMD_DLL = "$readmd/src/Readmd.Cli/bin/Release/net10.0/readmd.dll"
dotnet $env:READMD_DLL --masrah --offline --background solid docs/Reader.md
```

![Actual readmd terminal output at 120×40](markdown.png)

Press `V` for the source pane, `E` to inspect the top code block or table, `v` to inspect an image and `P` to pause or resume GIFs. Try `--graphics none` and `--ascii` to exercise text fallback. Local KaTeX typesetting uses readmd's existing Playwright driver with installed Chromium, or `READMD_MATH_BROWSER=msedge` / `chrome`. The browser is started only when a display formula reaches the viewport. The document stays usable while it starts. No browser installation is triggered by this feature.

| Source and preview | Paused GIF with typeset math |
| --- | --- |
| ![Synchronized source pane](markdown-source.png) | ![Soundings and a Gaussian integral](markdown-media.png) |

## Editing a local document

Press **V** to inspect the syntax-colored Markdown and **i** to edit. In readmd, `:edit` with no path also starts the editor. The source stays literal: markers, square brackets, links and fences are colored but remain editable. `EDIT*` indicates an unsaved draft. The left preview follows the cursor. On narrow screens use **Ctrl+P** or **F4** to switch between editing and the full preview.

![Live Markdown editing in readmd](markdown-editor.png)

| Command suggestions | Image navigation |
| --- | --- |
| ![Completing a graphics setting](markdown-completion.png) | ![First of eight pictures](markdown-inspect.png) |

* Use arrow keys, Home/End, Page Up/Down, Ctrl+Left/Right, Shift selection, Ctrl+A, Ctrl+Z and Ctrl+Y. Click the editor to position the caret. In readmd a click on the preview moves to its source line.
* **Ctrl+S** or **F2** saves. Esc returns to reading. For unsaved changes choose S to save, D to discard, or Esc to continue editing. The embedded Folio example is a scratch document; launch `markdown --document file.md` for a saveable one. Record and replay sessions do not write documents.
* `MarkdownEditor` is an input and rendering component. Feed `Handle` events and draw via `Draw(Canvas, Rect, Theme)`. Use `Text`, `Line`, `Column` and `Modified` to update a preview. The host decides when to call `MarkdownFile.Save` and `MarkSaved`. Opening validates the root and displayed text. Replacement checks the file against the original bytes and retains the BOM, tabs and newline convention. Changed files block saving. The editor accepts up to two million UTF-16 units. In readmd new external images and diagrams wait until edit mode closes.
* In readmd the **:** prompt offers suggestions as you type. Tab completes the token at the caret; arrows or the wheel select a suggestion. Ctrl+P/N recall history, Ctrl+W deletes the previous word, Ctrl+Delete deletes the next, Ctrl+U/K erases to the start/end. Click to place the caret or choose a suggestion.

### Inserting an image in readmd

In the local editor, position the caret on a blank line, or select a short piece of text to use as the image description. On Windows, **Ctrl+V** pastes a screenshot if the terminal forwards the keystroke. Windows Terminal normally handles Ctrl+V itself for text, so **F6** explicitly pastes the clipboard image. Use **F7** on any platform to type or paste a local PNG, JPEG, WebP or BMP path and press Enter. Relative paths start beside the document. Quoted paths with spaces work. Normal terminal paste remains text.

The helper inserts a standard relative link such as `![Evening sky](assets/image-1b83ae4e61aa.png)` and previews the image in memory. Edit the description between the square brackets as usual. Ctrl+Z undoes the whole insertion. Ctrl+S writes the referenced still images as new PNG files in `assets/` beside the document. Discarding the draft or removing the reference before saving leaves no image behind. The helper does not overwrite existing assets or write through a linked `assets` folder.

![Offline image preview and the generated editable link](markdown-insert.png)

### Zoom in readmd

* **On the page:** Ctrl+wheel or `+`/`-` resizes pictures and diagrams, including galleries. `:zoom reset` restores the default scale. `:image-rows 12` sets a smaller base height; `:image-rows auto` returns to automatic sizing.
* **In the inspector:** click an unlinked picture or press `v`. Wheel or Ctrl+wheel zooms around the pointer from 25% to 800% of the fitted size. Eight notches double the scale. `+`/`-` zoom at the center; `0` returns to fit. Drag or use the arrows to pan. `n`/`p` and PageDown/PageUp change pictures. Left/right also navigate at or below fit. Esc returns to the page.
* **Text size:** use the terminal's font controls. Windows Terminal defaults to Ctrl+plus, Ctrl+minus and Ctrl+0. To use native Ctrl+wheel where supported, enter `:mouse off` in the reader. `:mouse on` restores reader clicks, drag and scrolling.

## Wide terminals

The default reader uses small symmetric gutters instead of stopping at 100 columns. At **270×70** the preview spans **261 columns** with four columns on either side plus a reserved terminal column. `w` switches to a compact reading width and back. A gallery of two-column caption/picture pairs can display four pictures across, so all eight pictures in [Reader.md](Reader.md) fit in two rows. Ordinary data tables keep their columns. Click or drag the scrollbar to scrub through a document. In readmd, `V` opens the source panel; drag the divider, or click a wrapped source line to jump.

| Previous 100-column default | Responsive layout | Source and preview |
| --- | --- | --- |
| ![Previously](markdown-wide-before.png) | ![Wide](markdown-wide.png) | ![Wrapped source](markdown-wide-source.png) |

* **readmd:** `--width auto`, `--width full` (or `0`), `--width 180`, or `--width 90%`. Use `:width` to inspect the live geometry. `:width reset` restores the startup policy. `:image-rows 28` limits image height; `:image-rows auto` adapts it again. For a persistent preference, use `{ "maxWidth": "90%", "maxImageRows": 0 }` in `.readmd.json`.
* **Folio:** `markdown --reading-width 180 --image-rows 28`. Pass `--reading-width 0` for the full pane. The separate Playground `--width` and `--height` flags size a snapshot.
* **Library:** `MarkdownOptions.ReadingWidth` controls the entire page. Its default is zero (use all supplied columns). `MaximumImageRows = 0` lets `MarkdownReader` use one third of the viewport, bounded to 6–18 rows. `SourceWindow` returns the original one-based line number for each wrapped piece. `MarkdownRow.JoinedSource` identifies the second source line and its starting column in a packed gallery.

The 270×70 PTY probe compares the same local images at fixed terminal geometry. On this emulator each thumbnail measured **504×342 px** by default, **369×247 px** after three Ctrl+wheel-down steps, and **1,098×741 px** with `:image-rows 46`. It checks the Sixel packets, not only the zoom indicator. For the older layout, set `READMD_PREVIOUS_DLL` to the `0.9.2-masrah.2` DLL before running `--markdown-wide`. Set `READMD_EXE` to the installed executable to exercise the full sample through the tool shim as well.

The inspector renders the visible crop. During a wheel or drag gesture it uses a smaller working bitmap and refines after 120 ms. A viewport wider than a Sixel packet is split at cell edges. For fractional font advances the measured text-area dimensions determine the physical tile widths, avoiding a gap between tiles.

With the page capped at 160, resizing the window between 270 and 271 columns now recenters the existing layout. For 10,000 paragraphs, the median of six headless resize calls dropped from **68 ms** on `0.9.2-masrah.2` to **0.035 ms** on `0.9.2-masrah.3`. Allocation fell from ~32 MiB per resize to below 0.01 MiB after warm-up. This measures the resize handler alone; a physical terminal still repaints its resized screen. A change to the actual wrapping width still requires reflow.

## Use the control

Run `dotnet add package Masrah.Markdown --version 0.6.0-alpha.1` or reference `src/Masrah.Markdown/Masrah.Markdown.csproj`. This optional assembly includes `Masrah.Documents` and references Markdig, Masrah and Masrah.Globalization. `MarkdownView` remains available in the dependency-free core.

```csharp
using Masrah;
using Masrah.Markdown;

var reader = new MarkdownReader("manual", MarkdownDocument.FromFile("README.md"))
{
    Options = new MarkdownOptions { Theme = MarkdownThemes.GitHubDark, ReadingWidth = 84 },
    Bidirectional = true
};
return await Stage.Create().WithDisplay(new DisplayOptions(NoMouse: false) { ProbeTextSizing = true })
    .Draw(f => f.Widget(reader, f.Bounds)).RunAsync();
```

* Assign `Source` or `Document` on the UI thread. A revision holds the parse tree. `Layout` measures it for a width; `Page.Rows` includes source lines, anchors, text runs and media rectangles. Scrolling only paints visible rows. A width change still measures the whole document. `Find`, `JumpTo`, `ScrollTo` and `GoToSourceLine` use the active layout.
* Provide `ResolveImage` with cached `RgbImage` instances. Use `Options.AspectRatio` to reserve space before decoding (zero means unavailable); `Options.Illustration` can replace a math/diagram fence with an image, and `Options.Highlight` colors code. Keep disk access, decoding, network and process launches outside drawing. Bind `LinkClicked`, `ImageClicked` and `CopyRequested` to application policy.
* The control handles ordinary Markdown, tables, task lists, alerts, footnotes and `[[_TOC_]]`. For rich HTML, TextMate, diagrams, file watching, wiki navigation, presentation mode and export use readmd. It adapts its existing styled spans to the same canvas, shares `MarkdownTable.Layout` and `DocumentImage.Draw`, and owns the terminal lease. The two projects can also be built independently.
* `Canvas.ImageWindow` takes a **full** cell rectangle and the writer's pixel pitch. Pass an encoder-sized image or use `DocumentImage.Draw` for fitting. It clips the fitted raster, reuses stationary placements and repositions an existing Kitty upload. `RgbImage.FromRgba` retains alpha for pixel-exact Kitty/iTerm2 placements and a matte composite for RGB rendering. Sixel still sends pixels for moved placements. `TryScaledText` requires a positive sizing probe; call `Occlude` before covering its rectangle. Native text sizing and graphics are separate capabilities.

## Experiment and verification plan

The reference applications are Masrah `b91b877` and readmd `5fe3367` (0.9.2). The target is a readable, searchable document in a real terminal. Use Masrah's README Gallery, readmd's `samples/demo.md`, `diagrams.md` and `slides.md`, and long generated prose as fixtures. A terminal session has one owner. Keep document content separate from escape sequences, and give every rich element a usable text representation.

## Initial evidence

* Windows x64, .NET 10, Release: 443 Masrah tests passed; 465 readmd tests passed, four skipped. A 120-column headless readmd layout produced **zero** image requests for the eight images under `## Gallery`. The core `MarkdownView` rendered table punctuation. The lower-level canvas successfully displayed the first two PNGs together.
* In readmd's headless viewer the phrase `interactive terminal` in the introductory paragraph matched once at 80 columns and zero times at 50. `RecomputeSearch` operated on wrapped rows. Reflow reparsed Markdown; the four observed resizes of 10,000 repetitions of this paragraph took 417, 413, 290 and 197 ms. This is an exploratory probe, including GC, not a CI threshold.
* A highlighted 101-character row took 4,184 bytes in the readmd capture. The Masrah writer needed 68 bytes for the equivalent eight-cell style change. These isolate two encoding paths, not two complete applications. With 120×40 cells, 10×20 px each, and two 54×16 Sixel placements, Masrah wrote 111,624 bytes on first paint, zero on repeat, 93 for a caption change, and 108,657 to move both up one row. A partially clipped placement lost native resolution.

## Implementation checks

1. **Terminal transport.** Preserve styles and terminal paper. Test native crops, movement, eviction and a genuinely unchanged frame. Confirm clipped images retain their scale. Test plain/ASCII fallback, geometry changes and cleanup.
2. **Document semantics.** Reuse the parse on reflow; map logical search/selection to display runs. Test soft versus hard breaks, wide graphemes, folds, reload, and very long documents. Check the hot path for whole-document scans.
3. **Reusable reader.** Package an optional Markdown control with a Markdig front end, styled, measured blocks, responsive media/tables, link targets, code, navigation and an offline Playground example. Validate narrow and wide screens, source positions, clipping and interaction headlessly.
4. **readmd integration.** Use an opt-in Masrah presenter under the existing viewer, preserving the viewer's input, tools, themes, file and link policies. Verify the eight Gallery images, code actions, rich typography, math and animation, including missing media and unsupported protocols.
5. **Compare and ship locally.** Run both suites, exercise the packaged APIs and real PTY, inspect rendered output, measure bytes and latency on the same input, and record limitations. Revisit any mismatch after each step.

## Verification notes

* A test of the 50-column search now finds one phrase, paints both fragments and copies it as a single line. Regex, explicit hard breaks, CJK, Arabic targets, emoji, folded sections and selection through resize have separate checks.
* The live harness resolves the eight Gallery images from local copies. It exercises the alternate buffer, native Sixel, image inspection, source preview, animation pause/resume and return to the shell. Inspect [the 48-column capture](markdown-compact.png). An earlier run exposed stale window pixels after resize; the viewer now queries fresh geometry and the test checks the physical raster bounds as well as the text.
* Used a local 21-package feed to test the independent downstream consumer and the readmd adapter. Kitty repositioning, multi-placement deletion, iTerm2, alpha, tmux escaping and OSC 66 are checked at the protocol/encoder level. The live rendering comparison uses Windows ConPTY, xterm.js with the image addon, and Edge. Physical Kitty, iTerm2, tmux and native text scaling require separate terminal checks.

### Reproducing the measurements

Build readmd `5fe3367` in Release to a separate directory for the reference. Set `READMD_BASELINE_DLL` to that `readmd.dll`, and `READMD_DLL` as above. Use `npm ci` under `tools/terminal-tests` and an installed Playwright browser. Run one measurement at a time from the Masrah root:

```powershell
$env:MASRAH_BROWSER = 'msedge'
$env:READMD_MATH_BROWSER = 'msedge'
node tools/terminal-tests/verify.mjs --markdown
node tools/terminal-tests/verify.mjs --markdown-wide
node tools/terminal-tests/verify.mjs --markdown-edit
node tools/terminal-tests/measure-markdown.mjs --varied
$env:DOTNET_TieredCompilation = '0'
pwsh -NoProfile -File tools/measure-markdown.ps1 -ReadmdDll $env:READMD_BASELINE_DLL
pwsh -NoProfile -File tools/measure-markdown.ps1 -ReadmdDll $env:READMD_DLL -Masrah
pwsh -NoProfile -File tools/measure-markdown.ps1 -ReadmdDll $env:READMD_DLL -Masrah -FixedWidth 160 -Columns 270
```

The last two commands use fresh .NET 10 PowerShell processes to call the existing headless viewer harness. Alternating 100 and 101 columns six times after warm-up on 10,000 paragraphs gave median reflow **271 ms → 80 ms**, with managed allocations on that thread **108 MiB → 36 MiB** per resize. Live managed heap after collection for the whole test process, including PowerShell, was **84 MiB → 33 MiB**. These are machine-specific observations.

The headless capture path has a tradeoff: a forced unchanged draw averaged **401 µs** with the original string capture versus **506 µs** including the Masrah cell diff, with about **17.5 KiB → 14.4 KiB** allocated per draw. The original capture skips flush/encoding. An earlier probe found high redraw overhead; the adapter now retains at most 192 measured rows or 32,768 cells and bypasses them on selection, search, theme change or a changed syntax-highlight revision. Both live readers wait for input or changes when stationary.

### Terminal measurements

Windows x64, Release, 120×40 ConPTY with xterm.js headless decoding, truecolor, 96-column reading width, no graphics. The `--varied` fixture cycles six different lines of prose, links, code and emphasis across 500 lines. Two runs per mode in forward/reverse order; excluding the first two interactions per run yields 20 search samples and 44 scroll samples per mode. Times measure key injection through observed emulator text (the match count or the new top item), not physical display scan-out. Bytes cover the whole PTY update, including status, with a 12 ms tail. The local package was `readmd.0.9.2-masrah.2` built against `Masrah.Markdown.0.5.0-md.2`.

| Mode | Search median bytes | Search p50 / p95 ms | One line median bytes | Scroll p50 / p95 ms | First body text ms |
| --- | ---: | ---: | ---: | ---: | ---: |
| Original readmd | 115,638 | 41.59 / 95.45 | 39,686 | 16.37 / 48.09 | 435, 452 |
| Updated classic | 15,127 | 29.46 / 46.89 | 12,003 | 15.87 / 16.38 | 514, 532 |
| `--masrah` | 773 | 15.66 / 31.97 | 5,468 | 15.67 / 17.31 | 502, 532 |

All six runs were silent in the sampled idle window. The strongest difference is output volume during interaction. Startup was slower in this pair of locally installed package runs than with the original reference build; location, caches and scheduling matter. These text results do not predict Sixel bandwidth. The live harness writes raw trials to `artifacts/markdown/pty-varied.json` and captures to `artifacts/preview`.

## Protocol references

* [GitHub Flavored Markdown](https://github.github.com/gfm/#tables-extension-): cells contain inlines, including images. Soft breaks and hard breaks have distinct semantics.
* [Kitty graphics](https://sw.kovidgoyal.net/kitty/graphics-protocol/#display-images-on-screen): a new placement with the same image and placement IDs replaces the previous one. Source rectangles use pixels; destinations use cells.
* [Kitty text sizing](https://sw.kovidgoyal.net/kitty/text-sizing-protocol/): scaling is separate from graphics and width support; the three cursor reports distinguish them. A multi-cell glyph must be overwritten as a unit.
* [xterm controls](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html) and [iTerm2 inline images](https://iterm2.com/documentation-images.html): SGR reset, Sixel scrolling, and inline image geometry have different state and lifetime rules.
* Windows Terminal [font actions](https://learn.microsoft.com/windows/terminal/customize-settings/actions), [wheel routing](https://github.com/microsoft/terminal/blob/main/src/cascadia/TerminalControl/ControlInteractivity.cpp) and [ConPTY's synthetic wheel delta](https://github.com/microsoft/terminal/blob/main/src/terminal/parser/InputStateMachineEngine.hpp). The Windows image helper reads registered PNG and [bitmap clipboard formats](https://learn.microsoft.com/windows/win32/dataxchg/standard-clipboard-formats).
