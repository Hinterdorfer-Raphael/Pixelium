using System.Diagnostics;
using Pixelium;

int frames = args.Length == 0 ? 120 : int.Parse(args[0]);
ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frames);
const int width = 1920;
const int height = 1080;
byte[] grayscale = new byte[width * height];
byte[] rgba = new byte[width * height * 4];
float[] values = new float[width * height];
new Random(42).NextBytes(grayscale);
for (int i = 0; i < grayscale.Length; i++)
{
	byte gray = grayscale[i];
	values[i] = gray / 255f;
	rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = gray;
	rgba[i * 4 + 3] = 255;
}

using var display = new OffscreenDisplay(width, height);
using var parallel = new OffscreenDisplay(new()
{
	Width = width,
	Height = height,
	ConversionThreads = Math.Min(4, Environment.ProcessorCount)
});
Measure("RGBA upload", () => display.DrawAsRgba(rgba));
Measure("Byte grayscale", () => display.DrawAsGrayscale(grayscale));
Measure("Parallel byte grayscale", () => parallel.DrawAsGrayscale(grayscale));
Measure("Float grayscale", () => display.DrawAsGrayscale(values));
Measure("Turbo heatmap", () => display.DrawAsHeatmap(values, ColorMap.Turbo));
Measure("Locked framebuffer", () =>
{
	using var frame = display.LockFramebuffer();
	for (int y = 0; y < height; y++)
		rgba.AsSpan(y * width * 4, width * 4).CopyTo(frame.GetRow(y));
});
Measure("64×64 region", () => display.DrawRegion(0, 0, 64, 64, rgba.AsSpan(0, 64 * 64 * 4)));

void Measure(string name, Action render)
{
	for (int i = 0; i < 32; i++)
		render();

	long allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
	long start = Stopwatch.GetTimestamp();
	for (int i = 0; i < frames; i++)
		render();
	TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
	long allocated = GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore;
	Console.WriteLine($"{name,-26} {elapsed.TotalMilliseconds / frames,8:F3} ms/frame  {allocated / (double)frames,7:F2} managed B/frame");
}
