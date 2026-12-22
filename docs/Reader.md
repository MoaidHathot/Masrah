# Masrah · مسرح

This is a regular Markdown file. Try it at **120 columns**, then narrow the window until the gallery stacks. Follow the [field notes](#field-notes) or jump to [Midnight Express](#midnight-express).

> [!TIP]
> Press `V` for source. In readmd, `Ctrl+wheel` resizes pictures. Click a picture or press `v` to inspect it, then use the wheel to zoom and `0` to fit.

```csharp title="Reader.cs" {2}
var page = new MarkdownReader("page", markdown);
await Stage.RunAsync(f => f.Widget(page, f.Bounds));
```

## Gallery

| [Ray tracing](Playground.md) | [Multiple Sixel images](Architecture.md) |
| --- | --- |
| ![Reflective spheres](raytracing.png) | ![Three native images](native-images.png) |
| Vector drawing | Text entry and focus |
| ![Solar system](solar-system.png) | ![Box office form](widgets.png) |
| Sprites and layers | Source viewer |
| ![Aquarium](aquarium.png) | ![Live source viewer](source.png) |
| Reel Club | King Street |
| ![Form with a live preview](forms.png) | ![Tabs, table, menu and chart](station.png) |

## Field notes

Search for **interactive terminal** and try resizing the page. The phrase should still be one match when split across two visual lines.

In readmd, press `i` to edit. To paste a screenshot on Windows, try `Ctrl+V` or use `F6` if your terminal takes the shortcut. `F7` inserts an image file. Press `Esc` and choose `D` to discard your experiment.

| Mode | Rendering | Network requests |
| :--- | :---: | ---: |
| Local photographs | Native pixels or blocks | 0 |
| Article | Text cells | 0 |
| `--offline` | Local assets | 0 |

- [x] Open the [gallery](#gallery)
- [x] Read *English*, العربية and 日本語 together
- [ ] Select a passage across a line break

## Midnight Express

![The train crossing the night skyline](midnight-express.gif)

Try pausing this illustration with `P` in readmd.[^1]

### A typesetting sample

$$
\int_0^\infty e^{-x^2}\,dx = \frac{\sqrt{\pi}}{2}
$$

[^1]: Masrah draws Midnight Express. This document embeds a recording beside the Markdown file, so the animation also works offline in ordinary Markdown previews.
