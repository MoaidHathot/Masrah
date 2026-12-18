# Prism Relay

An original terminal puzzle for one player. You control an optical bench with eight circuits. Get every receiver to light up in its requested color, then try to match **par** (the fewest turns from the starting layout).

```sh
dotnet run -c Release --project examples/PrismRelay
dotnet run -c Release --project src/Masrah.Playground -- prism --level 4
```

![First light, the opening puzzle](bench.png)

The first room has one dark receiver. Click the mirror at **G5** or press **Space** to turn it. Press **Enter** to advance.

## How light behaves

- Square emitters send light to the right. Rings show the letter of the color they need. A check mark (`*` in ASCII) means the color is correct.
- A single mirror reflects a beam through 90°. A double mirror also lets the original beam continue straight ahead.
- Beams cross through open space independently. A `+` mixer combines its inputs and sends the result right. A `#` block absorbs light.
- Red + green = yellow (**Y**), green + blue = cyan (**C**), red + blue = magenta (**M**). All three together make white (**W**).

| Control | Action |
| --- | --- |
| Click a mirror | Select and turn it |
| Arrows / Tab / Shift+Tab | Select a mirror |
| Space | Turn the selected mirror |
| Enter | Turn, advance after solving, or replay after clearing all eight |
| H | Select one useful turn without making it |
| U / Backspace | Undo a turn, including the winning turn |
| R | Reset this room |
| 1–8 | Jump to a room; solved rooms stay marked for this session |
| I | Open or close the rules |
| P | Hold the animation; the puzzle stays playable |
| X / F | Inspect changed cells / show renderer statistics |
| Esc / Q | Exit (Esc closes the rules first) |

Use a truecolor terminal around 120×40 for the full console. A compact layout and an ASCII view use the same board and hit targets. Try `prism --ascii --no-motion` in the Playground.

## Behind the bench

[RelayBoard.cs](RelayBoard.cs) contains the rooms and simulation. A work queue propagates only new color channels along each direction. That bounds the computation even when light circulates through splitters. The board checks the room's possible orientations on load, so hints pick a shortest route from **your current arrangement**, including after a wrong turn.

[BenchArt.cs](BenchArt.cs) caches the lit grid and draws traveling pulses, mirror rotations and completion sparks. [PrismRelay.cs](PrismRelay.cs) handles the controls; [ConsolePanel.cs](ConsolePanel.cs) lays out the console, hit regions and symbol view.

<details>
<summary>Watch the 20-second replay (includes solutions)</summary>

```sh
dotnet run -c Release --project src/Masrah.Playground -- prism --film
```

![Prism Relay replay](replay.gif)

</details>
