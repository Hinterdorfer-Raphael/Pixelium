# Pixelium benchmarks

This .NET 10 project uses the same BenchmarkDotNet version as Kernelium.
It compares the Pixelium checkout with calls directly to SDL3, with VSync
disabled. [Historical results](../benchmarks/results/2026-12-06.md)

| Scenario | Resolution and workload |
| --- | --- |
| `Hd` | One 1280×720 display |
| `FullHd` | One 1920×1080 display |
| `UltraHd8K` | One 7680×4320 display. A single RGBA8 frame is about 127 MiB. |
| `MultiDisplayBenchmarks` | One or ten independent 1280×720 displays, updated sequentially on the same display thread |

## Run

From the repository root, run the suite in Release mode.

```sh
dotnet run --project Pixelium.Benchmarks -c Release
```

In Visual Studio, set `Pixelium.Benchmarks` as the startup project, select
**Release**, and start without debugging (**Ctrl+F5**).

The suite runs the offscreen software renderer and detects available windowed
OpenGL, Direct3D 11 (Windows), and Metal (macOS) renderers. CUDA runs when
ILGPU finds a compatible NVIDIA device and CUDA can register an OpenGL
texture on the desktop GPU. Windowed 8K requires a primary desktop mode of at
least 7680×4320 and support for 7680-pixel textures. Offscreen 8K can run on a
smaller desktop or without a desktop session. The console reports progress
and BenchmarkDotNet writes reports to `BenchmarkDotNet.Artifacts/results`.

Use standard BenchmarkDotNet options to focus a run or check setup quickly.

```sh
dotnet run --project Pixelium.Benchmarks -c Release -- --filter "*UltraHd8K*"
dotnet run --project Pixelium.Benchmarks -c Release -- --filter "*MultiDisplayBenchmarks*"
dotnet run --project Pixelium.Benchmarks -c Release -- --filter "*Size: Hd*"
dotnet run --project Pixelium.Benchmarks -c Release -- --filter "*CudaRenderingBenchmarks*"
dotnet run --project Pixelium.Benchmarks -c Release -- --job Dry
```

Use a regular run for timing comparisons. Dry runs verify setup and frame
output with a short measurement.

## What is measured

| Workload | Comparison |
| --- | --- |
| Present only | Render and present an existing texture on both sides |
| RGBA upload and dynamic RGBA | Upload the same RGBA bytes through SDL3, the typed Pixelium API, or Pixelium's runtime array API |
| Framebuffer lock | Lock the texture, copy the same RGBA rows, unlock, and present |
| Region update | Upload a 64×64 patch and present the full frame |
| Grayscale, parallel grayscale, and Turbo heatmap | Convert and draw in Pixelium, with a preconverted RGBA upload as the SDL3 reference |
| CUDA RGBA | Copy the same device-resident frame into an SDL3 OpenGL texture and present through each endpoint |
| One or ten displays | Present all existing textures, or upload and present one RGBA frame per display |

One operation in the multi-display benchmark updates every configured display.
Its mean is the time for the whole batch. Compare the one- and ten-display
means within the same backend and workload to see how the cost scales.
Windowed cases use separate windows on the current desktop. Offscreen cases
use separate software surfaces.

Compare rows with the same size, workload, and backend. BenchmarkDotNet's
`Ratio` uses raw SDL3 as the baseline. For grayscale and heatmaps, the ratio
includes conversion and upload. The parallel grayscale case requests up to
four conversion threads. The CUDA cases share the same low-level CUDA copy
and synchronization. The initial device upload and producer kernels happen
outside the measurement.

Each case checks the captured RGB frame before measurement. Timing covers
wall-clock submission and presentation, and the allocation column measures
managed memory.
