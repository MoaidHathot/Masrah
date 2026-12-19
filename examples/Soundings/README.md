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
