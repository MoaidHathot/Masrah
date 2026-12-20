# Soundings · Puget Sound, Washington

Masrah's flagship is a 20-second camera tour across the Seattle waterfront and below the waves. The artwork is drawn in C# using Masrah's public APIs, including the higher-resolution illustrations in the field guide.

![Floatplane over Elliott Bay, an orca breach, and a dive into Puget Sound](tour.gif)

From the repository root, in a truecolor terminal (try 144 columns by 46 rows):

```sh
dotnet run -c Release --project examples/Soundings
dotnet run -c Release --project src/Masrah.Playground -- soundings --film
```

| [1 · Flight](flight.png) | [2 · Waterline](waterline.png) |
| --- | --- |
| ![Seaplane, ferry and breaching orca](flight.png) | ![Orcas below the Seattle skyline](waterline.png) |
| [3 · Dive](dive.png) | [N · Aurora](night.png) |
| ![The pod and salmon in the kelp forest](dive.png) | ![Puget Sound under northern lights](night.png) |

Start the standalone example at a fixed viewpoint with `-- flight`, `-- waterline` or `-- dive`. Its default target is 60 FPS. In the Playground use `--view flight`, `--view waterline` or `--view dive`. Both accept `--night`, `--rain`, `--serial` and `--fps 30`.

## Seeing the fine details

Start with **Auto**, the default. Watch the level and live FPS in the dock. If motion feels uneven, press **−** until it's smooth. Use **+** (or **=**) to bring detail back. Either key locks the level. Press **A** to resume automatic control. The same actions are in **C** → `detail`.

**H** jumps to the highest level that fits (normally native HD) or back to cells. **Space** holds the camera. Auto sharpens the still and restores the motion level on resume. A fixed level stays fixed on hold, so you can compare the same pose as you step through the levels.

![Matching Windows Terminal crops of the floatplane and orca at Cells, Low, Medium, High and Native detail](detail.png)

```sh
dotnet run -c Release --project examples/Soundings -- flight --night --detail medium
dotnet run -c Release --project src/Masrah.Playground -- soundings --view waterline --detail auto --fps 30
dotnet run -c Release --project src/Masrah.Playground -- soundings --view dive --detail native --export dive-hd.png --width 240 --height 70
```

At 120×40 usable cells with a 9×21 pixel font, the bay occupies 120×38 cells. Each preset fills that same area and the camera keeps the same clock:

| `--detail` | Drawing samples | What you see |
| --- | ---: | --- |
| `cells` | 240×152 | Portable characters with foreground and background colors; lowest traffic |
| `low` | 240×152 | Bitmap with independent color samples, 2×4 per cell |
| `medium` | 480×304 | Up to 4×8 per cell |
| `high` | 720×532 | About two thirds of native resolution on each axis |
| `native` | 1,080×798 | Full terminal pixels, including the ferry railings, cockpit glazing, bubbles and salmon fins |

Auto measures drawing, encoding, output time and gaps between frames. Repeated misses lower the level; sustained spare time allows a cautious increase. `--fps` sets the target, normally 60. Try `--fps 30` in a large window to give each picture more time. Terminals can buffer output after accepting a write, so the dock measures app updates, not monitor refreshes. Manual control works even if the terminal feels slower than the meter suggests.

The [image grid](../../docs/Architecture.md#adaptive-artwork) splits wide views at cell boundaries. Sixel expands runs at output time; Kitty and iTerm2 can enlarge a smaller source. Unchanged held views send no more image packets. The drawing budget is 4,194,304 samples with a 16,777,216-pixel output ceiling. Unsupported terminals, over-budget settings, overlays, diagnostics, ASCII and `--image blocks` use cell artwork. `--cell-size 9x21` can supply missing cell geometry; `--image sixel` explicitly forces Sixel.

For reproducible Playground PNG, SVG and GIF exports, choose `low`, `medium`, `high` or `native`. `native` draws at the export's pixel resolution. Auto exports, text snapshots and ANSI recordings retain portable cell output.

## Things to try

- Press **1**, **2**, **3**, or click the camera tabs. **T** toggles the tour. The orange floatplane climbs away from the viewer; a smaller blue one crosses in the opposite direction behind the skyline. Both have their own flight schedules.
- The gulls glide and flap independently as they travel west. Watch from **Flight** through a full tour cycle: the flock re-enters from the right only after the last bird has left the view.
- Stay in **Flight** for several breaches. The orcas jump at different distances across the bay. The arc, launch spray, splashdown and wake all scale together. Press **R** for gusts of rain and expanding rings on the bay.
- Press **N** for night. Watch the Space Needle elevator rise as its reflection moves away from shore. The Great Wheel and lighthouse lights break into scattered highlights, while the aurora casts a softer green and violet reflection across the foreground.
- Click an orca, either floatplane, the ferry, mountain or Space Needle. **G** opens/closes the guide. Use the dropdown to change subjects. Illustrations use the active terminal image protocol or block graphics. [WebStage](../WebStage#field-guide) renders the same poses as vector paths in its high-resolution modes.
- Click open water or press **S** for a sonar pulse. **C** opens the searchable command palette. **Esc** closes a popup, closes the guide or exits.
- In **Waterline**, press **X** to watch the damage map, then **Space** to hold. Once the frame settles the scene delta reads zero bytes. **F** shows the meter without the sweep.
- In **Dive**, **P** switches between the parallel and ordered versions of the same light shader. [Harbor.cs](Harbor.cs) caches the glass reflection paths, then samples the illuminated scene along single-bounce rays for the water. Facets on a wave share the same vertical intersection. The guide reuses image identities across frames.

![Four successive breaches in Flight at night, with the two floatplanes at different depths](flight-depths.png)

| [Native field guide](guide.png) | [Spotlight](ray.png) |
| --- | --- |
| ![Orca field guide with Sixel](guide.png) | ![Changed cells on the waterline](ray.png) |

The Playground's `--film` version cues rain after the breach and surfaces at night. See [recording instructions](../../docs/Development.md#terminal-integration). The standalone example's `--frames 240 --fps 12 --width 144 --height 46` emits the live tour as UTF-8 ANSI updates separated by form feeds. Replay them in order in one emulator, starting from an empty screen. `--at 6.67` sets the initial scene time in seconds.
