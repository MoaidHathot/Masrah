# Changelog

## 0.1.0-alpha.2

- Added opt-in `Frame.ParallelShader` and `PixelSurface.ParallelShader` for independent pixel functions, plus faster cell conversion and ANSI output.
- Reused Sixel scratch buffers, quantized colors on demand and cached native packets as wire bytes. Hidden Spotlight now uses the live writer's measurements.
- Improved animation pacing on Windows with a session-local high-resolution timer.

## 0.1.0-alpha.1

- First .NET 10 alpha of the Masrah renderer, optional Stb adapter, headless testing package and Playground .NET tool.
- Added terminal input, responsive layout, native Sixel images, differential UTF-8 output, animated text, scenes and custom pixel graphics.
- Added Midnight Express, the Spotlight diff inspector, a source viewer and nine other interactive exhibits.
