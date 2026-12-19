# Semantic interactivity: design and verification plan

Baseline `b1e3c72`: 304 Release tests pass. Retained the Release FrameProbe binary and its dependencies for serial before/after comparisons. Capture measurements on the same host with the same driver, scene dimensions and simulated time. Compare allocations and encoded bytes as well as timing. No machine-dependent stopwatch limits in CI.

## Research and implementation order

1. **Semantics → locators.** [ARIA roles and state](https://www.w3.org/TR/wai-aria-1.2/), [Playwright strict locators](https://playwright.dev/dotnet/docs/locators) and [actionability](https://playwright.dev/dotnet/docs/actionability) inform an optional, per-frame semantic tree in core. Preserve the existing immediate-mode API. Capture only visible rows, identify parents explicitly, propagate sensitivity, and re-resolve every action. Verify nested names, missing and ambiguous targets, clipping, modals, async updates, idempotence and style assertions.
2. **Terminal reports and keys.** [xterm controls](https://invisible-island.net/xterm/ctlseqs/ctlseqs.html), [Kitty keyboard protocol](https://sw.kovidgoyal.net/kitty/keyboard-protocol/) and [graphics query](https://sw.kovidgoyal.net/kitty/graphics-protocol/). Separate replies from user events, including delayed DCS/APC strings. Expose evidence provenance in Doctor. Enable enhanced input only by agreement, balance mode pushes/pops, never activate on release. Test fragmented replies, malformed input, Unicode, modifiers, repeats and release.
3. **Declarative model and replay.** [Elm's model/update/view boundary](https://guide.elm-lang.org/architecture/) keeps effects out of reducers. Add an optional assembly, retain scene cancellation, dispatch on the owner loop, and record registered messages and expected semantic frames at application order. Verify first divergence and failure reproduction without running recorded effects. Keep sensitive information out of snapshots and default traces.
4. **Development automation and MCP.** The [MCP lifecycle](https://modelcontextprotocol.io/specification/2025-11-25/basic/lifecycle), [stdio transport](https://modelcontextprotocol.io/specification/2025-11-25/basic/transports) and [tools](https://modelcontextprotocol.io/specification/2025-11-25/server/tools) require actual handshake, schemas and structured failures. Use the official .NET SDK outside core. Expose only explicitly supplied app instances. Separate permissions for structure, values, frames and interaction. Exercise both policy and an actual stdio client.
5. **Drivers.** Build on `Stage.RenderAt`, the existing console driver and [cancellable streams](https://learn.microsoft.com/en-us/dotnet/api/system.io.stream.readasync). Provide a common host with isolated console, headless, stream, browser and connected remote transports. Validate resize, input, deterministic clock, independent histories, cancellation, restoration and suspend/resume.
6. **Graphics.** Unicode's [character database](https://www.unicode.org/Public/16.0.0/ucd/UnicodeData.txt) has 60 sextants plus four existing glyphs. Preserve the 2×4 sampling buffer and Unicode cluster width. Opt into shared-edge borders. Implement bounded [binary STL](https://www.loc.gov/preservation/digital/formats/fdd/fdd000505.shtml) and ASCII STL readers plus a reusable interactive 3D viewer. Check all masks, junctions, winding, truncation, controls and picking.
7. **Developer tooling.** Use [Roslyn analyzers and fixes](https://learn.microsoft.com/en-us/dotnet/csharp/roslyn-sdk/tutorials/how-to-write-csharp-analyzer-code-fix) for MAS001–MAS008. Analyze Masrah symbols, test positive and negative examples and verify the packaged analyzer with a downstream compilation. Keep compiler dependencies out of runtime packages.
8. **Integration.** Supply runnable examples, docs, package manifests, package-only checks, and browser/PTY tests. Revisit the baseline, verify small layouts and inspect the resulting diff. Check each stage against these constraints before proceeding.

Comparison: Limoni at [13caf28](https://github.com/thebanri/limoni/tree/13caf285ccad294ed445350728aff875230ee6b1) uses structured widget children for scoped selectors, checks semantic trees during replay and collects capability responses. Its [stability policy](https://github.com/thebanri/limoni/blob/13caf285ccad294ed445350728aff875230ee6b1/docs/stability.md) identifies automation and sessions as experimental. Masrah's API must also support headless rendering, direct cell access and existing applications using raw input.

## Review checkpoints

| Area | Evidence and adjustments |
| --- | --- |
| Tree and queries | The 100,000-row test formats exactly ten visible body cells in a 2×5 viewport. Tests cover scoped duplicate labels, hidden controls under a modal, tree branches, protected groups, failure artifacts, virtual deadlines and posted messages. Patchwork now exposes real file rows and a checkable child per visible commit. Its older package-only build also succeeds. |
| Terminal | Parser tests cover split DCS and APC replies, oversize data, unknown/scalar input, Alt prefixes, extended modifiers, repeats and releases. A real PTY sent a keyboard capability response and CSI-u press and release events into Doctor. Mode changes only follow positive replies and are reversed on teardown. |
| Elm and replay | Recorded an effect that produces another message, undo, redo, resize and a reducer exception. Replaying skipped the effect, matched the failure, and caught an intentionally changed reducer at step 2. Unregistered messages and altered trace files are rejected. |
| Automation | An actual stdio client negotiated with CueList, listed tools, verified mutation and screen access were denied by default, then launched an input-enabled session. It selected a nested checkbox by role, edited and submitted a cue and waited for the resulting list item. |
| Hosting | Two independent streams preserved Unicode and cleanup. A connected duplex test resized a static screen while a read was pending, then cancelled the session. The browser test drove the published WebStage bundle through quality/resize, all six field-guide subjects and a puzzle solve. |
| Rendering | Checked all 64 sextant mappings, clipped wide cells, joined intersections, binary STL with a misleading `solid` header, truncated and invalid meshes, picking and camera interaction. Previewed all 31 exhibits. |
| Compiler tooling | Ran the eight diagnostics on compiled examples and checked both generated fixes by recompiling. The first downstream package check exposed a missed duplicate in an `if` condition. Adjusted branch handling and added a regression case. The packed analyzer now catches the deliberate error in PackageSmoke. |
| Distribution | Release build: zero warnings/errors; 334 tests passed. Local `0.4.0-dev.2` smoke run validated all 15 packages, including the independent application consumer, six templates and generated Studio C#. Checks ran locally on Windows, with CI workflows updated for other platforms. |

## Before and after

`tools/compare-frames.ps1` ran seven separate processes per build, alternating the order of each pair. The reported time is the median of the process medians from `tools/FrameProbe`, in microseconds/frame. Both runs used the same driver, `DOTNET_TieredCompilation=0`, 120×40, 240 warm-up frames and seven batches of 120 measured frames. The baseline was saved before implementation. Each build ran with default semantic capture off. Timing is host-dependent; the samples include scheduling outliers.

| Scene | Baseline µs | Updated µs | UI bytes/frame before → after | Encoded bytes over 840 frames (both) |
| --- | ---: | ---: | ---: | ---: |
| Station | 104.3 | 74.6 | 2464 → 176 | 0 |
| Forms | 97.0 | 83.6 | 288 → 288 | 1,305,177 |
| Prism | 198.0 | 164.5 | 88 → 88 | 8,149,864 |
| Train | 454.6 | 413.0 | 88 → 88 | 8,945,462 |
| Acre | 892.3 | 794.0 | 3050 → 3050 | 48,355,378 |
| Soundings | 945.0 | 937.8 | 88 → 88 | 34,074,332 |

The first comparison after feature integration showed median shifts from −0.21% to +1.07%. Performance work then specialized the six nontrivial quadrant fits, cached the 256 decimal color channel encodings, used clipped span fills, and opted Station into `Table.CacheRows(64)`. A static data source can use the latter with explicit `InvalidateRows()` on edits. The default table still requests fresh data. An independent comparison of 60 truecolor frames per film at 3 FPS for Prism, Acre, Train and Soundings yielded 25,275,836 byte-identical snapshot bytes across the builds.

The live 60 Hz PTY probe measured 60.0 updates/s for Turntable and Prism, and 59.8 for Soundings. A second paired check for Soundings, prompted by variable frame gaps, measured 59.6 and 59.9 on the baseline versus 59.9 and 60.0 on the updated build. Those are stream arrival rates; they do not measure display scan-out. No cross-platform speed claim is inferred.
