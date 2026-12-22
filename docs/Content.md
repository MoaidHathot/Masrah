# Content controls and engine experiments

In `0.6.0-alpha.1`, `Masrah.Markdown` includes the document and editing controls, `Masrah.Hosting` includes the clipboard providers and `Masrah.Media` supplies the native codecs. `Masrah` itself still has no runtime package dependencies.

## Try it

```sh
dotnet run -c Release --project src/Masrah.Playground -- desk
dotnet run -c Release --project src/Masrah.Playground -- markdown --document docs/Reader.md
dotnet run -c Release --project tools/DevTools -- compatibility
dotnet run -c Release --project examples/MediaLab
dotnet run -c Release --project examples/MediaLab -- docs/solar-system.png
dotnet run -c Release --project examples/MediaLab -- docs/midnight-express.gif
```

![Field Desk virtual logbook](desk-logbook.png)

Field Desk uses F3 for a logbook, F4 for comparison, F5 for a streaming conversation, F6 for a notebook and F7 for the editable source. The notebook counts station names; **F9** or Ctrl+Enter invokes a specific C# function supplied by the sample. Editing cancels the old job. There is no general-purpose script execution. Press Esc to leave.

| Synchronized changes | Notebook result |
| --- | --- |
| ![Inline diff highlights](desk-diff.png) | ![Executed station count](desk-notebook.png) |

## Core controls

- `TerminalReports` consumes CSI 14 t (text area) and 16 t (cell size). `Terminal.Geometry` reconciles fresh reports using the **physical** terminal dimensions. Explicit `CellSize` wins. `TerminalGeometry.PixelBounds` subtracts two rounded edges; adjoining tiles share an edge. Input, crop and presentation use the same `ImageViewport`. `TerminalGeometry.Blocks` is the 2×4 fallback.
- `MouseInput.WheelDelta` is positive up, `HorizontalWheelDelta` positive right, in detents. `Steps` is a magnitude. `WindowsSteps` accepts Win32 multiples/fractions of 120 and ConPTY's synthetic ±128. Timestamps use the input source's monotonic seconds. `WheelAccumulator` belongs to one pane. `DisplayOptions.CoalescePointer` merges adjacent equivalent wheel reports or moves, never across another key, button or modifier. Leave it off for freehand drawing. `Stage.WithMouse(false)` releases reporting and `WithMouse(true)` resumes it. The terminal owns its font and can intercept shortcuts.
- Keep an `ImageInspector` per view. Call `Handle` from your input handler, then `Draw(frame, area, image)`. The wheel anchors to the pointer; ± zoom at the center, arrows/drag pan, 0 fits and 1 selects original size. `Reset(ViewScale.Fill)` selects cover. `Annotate` uses normalized source coordinates. `Canvas.Cutout` preserves native fragments around sparse labels, falling back to blocks for non-stretched or very fragmented placements. `Canvas.Occlude` keeps its original behavior.
- For arbitrary artwork use `frame.Viewport(area, camera, worldWidth, worldHeight, draw)`, where `camera` is a `ViewportController`. Route input to `camera.Handle` before drawing; explicitly opt into `Inertia`. `ZoomTo(zoom, animate: true)` uses the frame clock. `View.ToScreen` and `ToSource` invert each other in normalized coordinates. `Drawing2D.Viewport` works with adaptive sample densities. Existing `Camera2D` still supports free movement and rotation.
- `InteractionQuality` uses 320k preview samples by default, halves that budget when the previous write took over 32 ms, and schedules one refined frame after 120 ms. This bounds the sampling surface, not Sixel's destination area. Turn `Active` off to stop motion. The normal artwork adaptive controller still handles continuous animation.
- `Frame.Region(id, bounds, revision, paint)` caches local canvas content. `InvalidateRegion` refreshes touched rows, widening to whole rows for wide-character safety. Native placements, hotspots and scaled titles force full region repaint on damage. Data, cursor or animation changes must be included in the caller's revision or invalidated explicitly. Keep control registration and side effects outside the callback. Use stable IDs and `ReleaseRegion` for retired regions. `Frame.Layer` remains useful for full-screen effects.
- `Command.Alternate`, `WithPriority`, `CommandMap.Conflicts`, `Complete` and `Frame.CommandBar` share the command model with menus and keyboard dispatch. Set bindings and priorities before constructing the map. A host-supplied forwarding predicate determines which shortcut the bar displays. No reliable terminal query can discover all reserved keys.
- Enable `DisplayOptions.ScrollRegions` or `AnsiWriter.AllowScrollRegions` **only for a host that owns the margins and full terminal width**. Draw the final state normally and call `canvas.HintScroll(area, lines)` with positive lines for upward motion. The writer checks every overlapping cell, including colors, links and continuations, and rejects partial-width, sparse, resized or graphics-bearing updates. Unknown terminals should keep the default diff. No terminal-assisted scrolling of Sixel is assumed.

![Folio inspecting a visible crop at 200 percent](folio-camera.png)

## Documents and editing

`VirtualFlow<T>` stores height corrections in a generation-stamped Fenwick tree. First measurement uses estimated heights. It measures the visible range with bounded overscan, then corrects the offset. `StartOf`, `IndexAt` and `UpdateHeight` use logarithmic walks. `MeasureMore` amortizes further work on the owner loop. For background measurement, pass immutable content to a worker, post the result, check revision and width and call `UpdateHeight` on the owner. Capture stable keys before replacing a collection and restore by key. `PinEnd` follows additions only if the viewport was already at the end. `ScrollState` also supports smooth movement and a host-resolved `Anchor`.

```csharp
using Masrah;
using Masrah.Markdown;

var components = new ComponentRegistry().Register("station", cell =>
    TextInput.Create($"station-{cell.Index}").Label(cell.Body.Trim()));
using var view = new VirtualDocument("notes", new MarkdownDocument(
    "# Survey\n\n```station\nName\n```\n\nUse Tab to enter the field."), components);
await Stage.Create().WithMouse().Draw(f => f.Widget(view, f.Bounds)).RunAsync();
```

`VirtualDocument` retains the Markdig tree and measures top-level blocks independently. Unknown fences remain code. The host explicitly registers trusted component factories, with lifetime per view. `JumpTo`, `GoToSourceLine`, `FindSource`, `Invalidate`, `ResolveImage` and `ImageClicked` operate without laying out the entire document. Full-document parsing is still required for references, fences and other cross-block Markdown rules. A single huge table, list or paragraph is still one block. Use the ordinary `MarkdownReader` for full logical selection, wrapped match highlighting, and small pages. Its Ctrl+wheel reflow follows the image occurrence under the pointer.

`Masrah.Globalization.TextLayout` lays out styled `LayoutSpan` runs and inline objects. `Text`, `Find`, `TextMark`, `HitTest`, `InsertionAt`, `CaretBounds` and `Bounds` share UTF-16 offsets. A hard line ending has a source offset; a soft wrap never inserts one. Inline objects occupy U+FFFC. The wrap modes are word, character, code (also favors punctuation) and none. This is a terminal wrapping policy, not a claim of full Unicode line-breaking conformance. Bidirectional rows use the existing optional ICU integration. Hosts with built-in reordering can request `Direction.Logical`.

`TextBuffer` uses immutable AVL pieces and an indexed newline count. `Snapshot` is safe to retain on a worker. `Text` materializes the entire revision and should be reserved for an actual parse, export or save. Use `Length`, `Revision`, `GetLine` or `GetText` on the hot path. `Apply` expects sorted disjoint edits in original snapshot coordinates and creates a single undo unit. `Changed` supplies a range and a mapping for other views. `DocumentCursor` and `MarkdownEditor` can share a buffer. Dispose attached views. The existing short `TextField` stays compact. The editor caches fence state, and invalidates the suffix on changes. Folio defers serialization of large live drafts during rapid typing.

Add the `Masrah.Markdown` package and import the `Masrah.Documents` namespace for:

- `CodeEditor`: wrap-aware movement, gutter, guides, minimap, selection, Alt+click additional insertion points, grouped replace, Ctrl+F find, Ctrl+R replace in the prompt, folding, highlighting, diagnostics, completion and read-only viewing. Use `ILanguageService` or `LanguageServer` on an initialized `ILspTransport`. The LSP adapter uses full synchronization, UTF-16 positions, optional pull diagnostics and folding ranges, and plain text completions. The host owns JSON-RPC transport, initialization, authorization and shutdown. The widget ignores stale responses.
- `DiffView`: patience anchors, bounded exact subsequence matching inside gaps, replacement hunks for very large ambiguous gaps. Side-by-side panes share row positions. Space toggles unified mode. `Diff.ChangedRange` expands changes to whole graphemes.
- `ChatView.Append`, `AppendText` and `ToolResult` support streaming Markdown, clickable attachments and host-provided output widgets. Append deltas on the UI loop. `Notebook.Markdown`, `CodeCell` and `Widget` compose content and explicit cancellable evaluators. Evaluators must honor cancellation. External output widgets belong to the host.

## Media and clipboard

`MediaPipeline` takes an `IMediaDecoder`, a `ResourceBudget` and limits on pending/concurrent jobs. Key requests by stable asset ID **including origin**, resolution, paper and revision. Visible items precede nearby items and background work. Multiple waiters share a decode; canceling the final waiter retires it. A `MediaSlot` holds a current occurrence, requests work, wakes the owner and keeps the previous preview during refinement. Dispose it when removed. The host supplies all I/O. `StbDecoder` lives in the existing portable adapter. The optional `Masrah.Media` assembly brings Skia, SVG and HarfBuzz without adding them to the Playground. `ResourceCache<TKey,TValue>` shares byte-weighted eviction across cache types; `Stats` reports hits, misses, evictions, entries and estimated bytes. Weights describe retained payloads, not native heaps or total process memory.

![Typography, Hebrew and Arabic text, a structured equation and a rotated label](media-typography.png)

`SkiaDecoder` supports probing, size-limited raster decoding, GIF and animated WebP frame enumeration, and explicitly enabled local SVG. `AnimationPlayer` uses the frame clock. `Typography` shapes text and supports fallback faces, rotation, transparent paper and a selectable text fallback. `Equation` composes symbols, fractions, roots and scripts. It is a math layout API; readmd still uses KaTeX for TeX input. `DiagramRenderers.Register` accepts a host renderer. Explicit CLI adapters use argument arrays, bounded I/O, cancellation and timeouts. Only enable external renderers and SVG for trusted input. They run under the user's account.

```sh
# Install the relevant tools separately. Poppler binaries may also be in MASRAH_POPPLER.
dotnet run -c Release --project examples/MediaLab -- guide.pdf
dotnet run -c Release --project examples/MediaLab -- --text guide.pdf
dotnet run -c Release --project examples/MediaLab -- --diagram d2 diagram.d2
```

`PdfDocument` uses pdfinfo, pdftoppm and pdftotext. `PdfViewer` page navigation uses PgUp/PgDn and n/p. Page renders are bounded and canceled on navigation. The source document is read once, up to 128 MiB. `--diagram` also accepts `dot` or `mermaid` when the corresponding executable is available. A custom provider can supply Node and the path to its CLI script.

The `Masrah.Hosting` package includes the `Masrah.Clipboard` namespace with `IClipboard`, `ClipboardService.ReadAsync`, `WriteAsync` and `TerminalCopy`. It supports text, PNG and file lists via Windows clipboard formats, macOS utilities or Wayland/X11 helpers. Availability depends on the host. A forwarded key and a bracketed `PasteInput` are different: insert supplied text directly. Use the local clipboard only in response to an explicit command. On SSH, OSC 52 requests text copy from the client terminal; it does not read the client clipboard. The application owns storage policy.

## Verification and review

The [performance notes](ContentMeasurements.md) record the probes, constraints and checks. F12 shows the reason for a region refresh and timing samples. Enable `stage.Diagnostics.Profiling` to capture without displaying the inspector. `using (f.Diagnostics.Measure("layout"))` adds a section. `TransportStats` separates image bytes, moved and reused placements, and text/control traffic. `LastInputToPresent` measures from input processing to completion of the synchronous write, not physical display latency. In the compatibility lab, reported capabilities and observed or manually confirmed behavior are separate. The lab records no clipboard text.
