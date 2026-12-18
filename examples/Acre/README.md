# Lanterns of Acre · عكّا · עכו

An illustrated trip through the Old City of Acre (Akko / Akka), Israel. The harbor, courtyard and underground passage are composed as three postcards. A gold-edged arch opens from one into the next. All the artwork, including the stamps, is drawn in C# without external assets or network access.

![Twenty-second terminal recording of the old port, courtyard and tunnel](tour.gif)

## Run it

From the repository root with the .NET 10 SDK, try a truecolor terminal at 120×40 or larger:

```sh
dotnet run -c Release --project examples/Acre
dotnet run -c Release --project src/Masrah.Playground -- acre --view port --night
dotnet run -c Release --project src/Masrah.Playground -- acre --view khan
dotnet run -c Release --project src/Masrah.Playground -- acre --view tunnel
```

The standalone and Playground versions use the same scene. The Playground also offers **F1** for the gallery, **F2** for the source, and `acre --film` for one 20-second pass.

| [1 · Old Port](OldPort.cs) | [2 · Khan al-Umdan](Khan.cs) |
| --- | --- |
| ![Fishing boat and the lighthouse at sunset](port.png) | ![Clock tower, tiled paving and a passing cat](khan.png) |
| [3 · Templars' Tunnel](Vault.cs) | [G · Postcards](Postcards.cs) |
| ![Lanterns illuminating the vaulted stone passage](tunnel.png) | ![An illustrated postcard printed using Sixel](postcard.png) |

- **1 / 2 / 3** or the camera tabs select a location. **T** returns to the tour, **Space** holds the scene, **N** changes the light, and **L** switches the lanterns.
- **G** opens the postcards. Click the checkered lighthouse, clock tower, green dome or boats to choose a card directly. Use the dropdown or arrow keys to browse all five. The stamp uses a cached native Sixel image on supported terminals and cell art elsewhere.
- Move the mouse across the tunnel to light the stonework. **P** switches between parallel and ordered shading. Try **X** to see changed cells, **F** for statistics, **C** for commands and **Esc** to close or exit.

## Behind the light

[AcreArt.cs](AcreArt.cs) caches the buildings at sunset and by moonlight and interpolates between the two. The clock, birds, boats, lanterns, dust and cat use the animation clock. In the tunnel the camera travels down the passage: each ray's intersection with the vault, cut rock or floor is computed once per viewport. The shader advances the materials and lights along the depth axis. Discrete bands of indirect light keep small changes to a flame from repainting every stone.

The skyline and interior details are artistic interpretations. Background reading: [UNESCO's Old City of Acre](https://whc.unesco.org/en/list/1042/), [Old Akko's Templars' Tunnel](https://www.akko.org.il/en/attraction/the-templars-tunnel/), [Khan al-Umdan](https://en.wikipedia.org/wiki/Khan_al-Umdan), [Al-Jazzar Mosque](https://en.wikipedia.org/wiki/Al-Jazzar_Mosque) and [Akko Light](https://en.wikipedia.org/wiki/Akko_Light).
