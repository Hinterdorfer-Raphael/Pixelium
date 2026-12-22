# Pixelium

Pixelium renders pixel arrays in a desktop window or to an offscreen surface.
Install it in a .NET 10 project with `dotnet add package Pixelium`.

## Save your first frame

Run this example in a console app to write a two-pixel PNG to the working
directory. It uses the software renderer and needs no window or CUDA device.

```csharp
using Pixelium;

using var display = new OffscreenDisplay(2, 1);
display.DrawAsRgb(new byte[] { 255, 0, 0, 0, 255, 0 });
display.SaveScreenshot("frame.png");
```

## Frame formats

`Display` draws a frame from a rectangular array, flat array, or row-major `ReadOnlySpan<T>`.

| Method | Element type and range | Rectangular shape | Flat length |
| --- | --- | --- | --- |
| `DrawAsGrayscale` | `float` 0.0–1.0, `byte` or `int` 0–255 | `[height, width]` | `width * height` |
| `DrawAsBlackAndWhite` | `byte` or `int`, 0 for black and 1 for white | `[height, width]` | `width * height` |
| `DrawAsRgb` | `byte` 0–255 | `[height, width, 3]` | `width * height * 3` |
| `DrawAsRgba` | `byte` 0–255 | `[height, width, 4]` | `width * height * 4` |
| `DrawAsHeatmap` | `float` 0.0–1.0 | `[height, width]` | `width * height` |
| `DrawAsIndexed` | `byte` indices into an `Rgba32` palette | `[height, width]` | `width * height` |

Frames must match the display dimensions. Arrays start at the top-left pixel and
store rows from top to bottom. Flat color arrays interleave channels per pixel
in RGB or RGBA order. RGBA uses straight alpha and blends over black.

```csharp
using Pixelium;

using var display = new Display(width: 2, height: 1);

display.DrawAsGrayscale(new float[] { 0.25f, 1f });
display.DrawAsBlackAndWhite(new int[,] { { 0, 1 } });
display.DrawAsRgb(new byte[,,] { { { 255, 0, 0 }, { 0, 255, 0 } } });
display.DrawAsRgba(new byte[] { 255, 0, 0, 128, 0, 255, 0, 255 });

ReadOnlySpan<float> values = stackalloc float[] { 0.25f, 0.75f };
display.DrawAsHeatmap(values, ColorMap.Turbo);

Rgba32[] palette = [new(0, 0, 0), new(255, 128, 0)];
display.DrawAsIndexed(new byte[] { 0, 1 }, palette);
```

Normalize scientific values to 0–1 before drawing a heatmap. Turbo uses Google's
polynomial approximation. Indexed frames use zero-based palette entries and
accept up to 256 colors.

## Draw arrays by shape

Use `Draw` when you receive an `Array` or want Pixelium to infer the layout.
Flat arrays use the display dimensions. If your producer supplies dimensions
separately, pass them to `Draw` to validate them against the display.

```csharp
Array grayscale = new float[,] { { 0.25f, 1f } };
display.Draw(grayscale);
display.Draw(grayscale, PixelArrayFormat.Heatmap);

byte[] bgr = [0, 0, 255, 0, 255, 0];
display.Draw(bgr, width: 2, height: 1, format: PixelArrayFormat.Bgr);

int[] packed = [0xFF0000, 0x00FF00];
display.Draw(packed, PixelArrayFormat.PackedRgb);
display.Draw(new Rgba32(12, 24, 48)); // Fill the whole frame.
```

| Layout | Formats and element types |
| --- | --- |
| One value per pixel, flat or `[height, width]` | Grayscale or heatmap with `byte` and `int` values in 0–255, or `float` values in 0–1 |
| Interleaved channels, flat or `[height, width, channels]` | RGB, BGR, RGBA, or BGRA with `byte` and `int` channels in 0–255, or `float` channels in 0–1 |
| One packed color per pixel, flat or `[height, width]` | `PackedRgb` (`0xRRGGBB`) or `PackedBgr` (`0xBBGGRR`) with `int` or `uint` |
| One typed color per pixel, flat or `[height, width]` | `Rgba32` with straight alpha |

Automatic mode infers grayscale, RGB, or RGBA from the shape and element count.
It treats `uint` arrays as packed RGB and `Rgba32` arrays as RGBA. Select
heatmaps, blue-first layouts, and packed `int` colors explicitly. Use
`Draw(uintColor, PixelArrayFormat.PackedRgb)` or `PackedBgr` to fill with a
packed color.

Pixelium reads rectangular arrays in place, uploads RGBA bytes directly, and
reuses its existing framebuffer buffer for formats that require conversion.

## Display configuration

```csharp
using var display = new Display(new()
{
    Width = 1920,
    Height = 1080,
    Title = "Simulation",
    Resizable = true,
    VSync = false,
    TargetFps = 120,
    RenderTrigger = RenderTrigger.OnUpdate,
    ScaleMode = ScaleMode.Nearest,
    ValidateInput = false
});
```

| Mode | When pending updates appear |
| --- | --- |
| `OnUpdate` | On a draw or the next eligible `PollEvents()` call if the frame rate limit delayed it |
| `Manual` | Only on `Present()` |
| `Periodic` | On `PollEvents()` at up to `TargetFps`, which must be positive |
| `Batched` | When the outermost `BeginBatch()` scope ends, with immediate updates outside a batch |

Call `PollEvents()` in the loop at the desired cadence. Windowed displays use
the SDL main thread for creation, events, drawing, and disposal. A tick presents
only pending updates. Explicit `Present()` bypasses the software FPS limit and
still honors VSync. A `TargetFps` of zero disables software limiting for modes
other than periodic. `AutoPresent` still selects immediate or manual presentation.

Nearest scaling preserves hard pixel edges. Linear scaling smooths them.
Resizing the window changes the output size and keeps the framebuffer dimensions
fixed. Disabling value validation trusts the producer to supply values in range.
Array shapes, span lengths, palette lengths, and buffer bounds are checked in
both modes.

## Direct writes and partial updates

```csharp
using (var frame = display.LockFramebuffer())
{
    for (int y = 0; y < frame.Height; y++)
        GenerateRow(y, frame.GetRow(y));
}

using (display.BeginBatch())
{
    display.DrawRegion(x: 0, y: 0, width: 16, height: 16, rgba: patch);
    display.DrawRegion(x: 32, y: 0, width: 16, height: 16, rgba: patch);
}
```

A framebuffer lock exposes write-only RGBA8 texture memory. Fully initialize the
frame, respect `Pitch` when using `Pixels`, and finish using any spans before the
lock ends. Disposing the lock commits the update and follows the selected render
trigger. Region updates accept tightly packed RGBA8 and preserve the rest of the
frame. Set `DoubleBuffered = true` to alternate two persistent textures on full
frame updates. Partial updates apply to the current texture.

Byte grayscale uses SIMD where supported. Set `ConversionThreads` above one to
parallelize sufficiently large byte-grayscale frames with reusable workers.
Other CPU conversions use a reusable staging buffer and RGBA spans upload
directly.

## Benchmarks

Run from the repository root in Release mode.

```sh
dotnet run --project Pixelium.Benchmarks -c Release
```

The [benchmark guide](Pixelium.Benchmarks/README.md) describes the raw SDL3
baselines, available backends, and standard BenchmarkDotNet filters.
See the [December 2026 Windows results](benchmarks/results/2026-12-06.md)
for measured overhead.

## Input and capture

```csharp
display.OnKeyDown += key =>
{
    if (key == Key.Space)
        paused = !paused;
};

display.OnMouseDown += mouse => simulation.AddParticle(mouse.X, mouse.Y);
display.Fullscreen = true;
display.ColorMap = ColorMap.Viridis;
display.SaveScreenshot("frame.png");
```

Pixels in mouse events are framebuffer-relative. Use
`MapWindowToFramebuffer()` for independent window coordinates. Pixelium
also exposes key release, mouse release, mouse movement, wheel, and resize
events. The event pump routes events by SDL window ID when multiple displays
are open. Call `PollEvents()` for each display that uses scheduled presentation.

`Statistics` reports the number of successful presents and the most recent
frame-to-frame FPS. `OffscreenDisplay` uses a software surface and supports
frame drawing, presentation, and capture without a window. Screenshots support
PNG and BMP at the renderer output size. `StartRecording(directory)` writes a
numbered PNG sequence synchronously, one image per successful present, until
`StopRecording()`. Use a new or empty directory. Capture incurs readback and
encoding work.

## Frame timings

Read `LastFrameTimings` after a present to see where time went.

```csharp
var frame = display.LastFrameTimings;
Console.WriteLine($"Frame {frame.FrameInterval.TotalMilliseconds:F1} ms, " +
                  $"updates {frame.FrameUpdateTime.TotalMilliseconds:F1} ms, " +
                  $"present {frame.PresentationTime.TotalMilliseconds:F1} ms");
```

`FrameUpdateTime` adds up committed updates between presents, including CPU
conversion, uploads, and time inside framebuffer locks or CUDA write callbacks.
`PresentationTime` measures wall-clock time in SDL rendering and presentation,
including any VSync wait and recording readback. PNG encoding and writes happen
after presentation. A long frame interval with short update and presentation
times points to time elsewhere in the loop, such as producer work, frame
limiting, or recording output. The first present has a zero frame interval.

## CUDA interoperability

On 64-bit Windows or Linux, Pixelium can copy a CUDA buffer directly into an
SDL OpenGL texture without downloading the frame to the CPU. CUDA and OpenGL
must run on the same NVIDIA GPU. The display must use SDL's desktop OpenGL
renderer and the installed NVIDIA driver must support CUDA/OpenGL interoperability.

Windowed displays select CUDA/OpenGL automatically when a CUDA device is
associated with the OpenGL context and the renderer can initialize the
requested framebuffer and VSync settings. Otherwise Pixelium uses SDL's
normal renderer selection. Automatic selection honors an explicit non-OpenGL
`SDL_RENDER_DRIVER` hint. Check `display.IsCudaInteropEnabled` to see which
path was selected.

| `UseCudaInterop` | Renderer choice |
| --- | --- |
| `null` (default) | Automatically select CUDA-compatible OpenGL when available |
| `true` | Force desktop OpenGL for CUDA interoperability |
| `false` | Let SDL choose the renderer and use CPU frame entry points |

To render with Kernelium, reference the [Pixelium.Kernelium](Pixelium.Kernelium/Pixelium.Kernelium.csproj)
project. Kernelium runs the kernel on CUDA, and the adapter passes the RGBA
buffer to Pixelium without downloading it to the CPU. The kernel uses ILGPU's
`Grid` and `ArrayView` types for indexing and buffer access.

```csharp
using ILGPU;
using Kernelium;
using Kernelium.Enums;
using Pixelium;

using var gpu = new GPU(new() { ComputeBackend = ComputeBackend.Cuda });
using var display = new Display(new() { Width = 1920, Height = 1080, UseCudaInterop = true });
int pixelCount = display.Width * display.Height;
using var rgba = gpu.Allocate<byte>(pixelCount * 4);
var render = gpu.CreateKernel(FillFrame);

render.Execute(pixelCount, rgba);
display.DrawAsRgba(rgba);

while (display.IsOpen)
    display.PollEvents();

static void FillFrame(ArrayView<byte> output)
{
    int pixel = Grid.GlobalIndex.X;
    if (pixel >= output.Length / 4)
        return;

    int offset = pixel * 4;
    output[offset] = 40;
    output[offset + 1] = 120;
    output[offset + 2] = 220;
    output[offset + 3] = 255;
}
```

Choose the CUDA device that drives the display. Reuse the allocation and
kernel across frames, and call `PollEvents()` in the display loop. Complete
producer work before drawing on the display thread. Keep the allocation
and accelerator alive throughout the draw. Presentation follows the configured
render trigger. OpenCL and CPU buffers can be downloaded and drawn through the
array overloads.

A native CUDA producer can write the presentation texture itself with
`WriteCudaFramebuffer(accelerator, write)`. The callback runs with the
accelerator's CUDA context bound and receives the mapped CUDA array and
dimensions. Use a CUDA surface-writing kernel to fill the entire frame.
The array handle is valid only inside the callback. Pixelium synchronizes the
accelerator and returns the texture to OpenGL before presenting. Pixelium
creates a second texture on first use if needed, so a failed producer leaves
the previous frame available. This path shares the texture without a frame
copy. Linear CUDA allocations use the device-to-device path above.

Pixelium reuses CUDA texture registrations across frames with the same
accelerator. Switching accelerators or disposing the display releases them.
If the driver reports a cleanup error, retry the switch or `Dispose()` on the
display thread. Pixelium keeps the handles it still needs to release.

Native renderers can pass a linear device allocation to
`display.DrawCudaRgba(accelerator, devicePointer, rowPitch)`. The pointer must
belong to the accelerator's CUDA context. Supply the row pitch in bytes,
including any padding, and complete the producer's GPU work before drawing.
Use the same path for ray-traced output after resolving or tone-mapping it
to RGBA8.

The explicit CUDA smoke test requires an NVIDIA device and a desktop OpenGL
context on that device.

```sh
dotnet test Pixelium.slnx --filter FullyQualifiedName~CudaFramebufferTests
```

## Optional Kernelium adapter

The `Pixelium` package and `Pixelium.slnx` build independently of Kernelium.
The separate `Pixelium.Kernelium` source project provides helpers for passing
a Kernelium buffer directly and converting normalized grayscale on CUDA.
Run its tests with `dotnet test Pixelium.Kernelium.Test -c Release`.

## Releases

Develop on `develop` and tag releases on `main`. The NuGet workflow builds
and tests on Linux and Windows and publishes the `Pixelium` package.
Stable tags must match the project version. Preview tags set the package
version for the build. Publishing requires the GitHub `NUGET_USER` variable
and a NuGet.org trusted publishing policy covering `Pixelium` for the
repository's `nuget.yml` workflow. The expected stable tag for this checkout is `v0.1.0`.


## License

Pixelium's own code is under the [MIT license](LICENSE.txt). The Turbo
colormap approximation is under [Apache-2.0](LICENSE-APACHE-2.0.txt).
Both licenses and the [third-party notices](THIRD-PARTY-NOTICES.md) are
included in the NuGet package.
