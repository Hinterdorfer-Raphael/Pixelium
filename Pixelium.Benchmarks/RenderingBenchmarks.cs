using BenchmarkDotNet.Attributes;
using Pixelium;
using Pixelium.Rendering;
using static SDL.SDL3;

public enum RenderWorkload
{
	PresentOnly,
	RgbaUpload,
	DynamicRgba,
	ByteGrayscale,
	ParallelByteGrayscale,
	FloatGrayscale,
	TurboHeatmap,
	FramebufferLock,
	RegionUpdate
}

[MemoryDiagnoser]
public class RenderingBenchmarks
{
	private const int RegionSize = 64;
	private RawSdlDisplay? raw;
	private Display? pixelium;
	private Action render = null!;

	[ParamsAllValues]
	public FrameSize Size { get; set; }

	[ParamsAllValues]
	public RenderBackend Backend { get; set; }

	[ParamsAllValues]
	public RenderWorkload Workload { get; set; }

	[Benchmark(Baseline = true)]
	public void RawSdl3() => render();

	[Benchmark]
	public void Pixelium() => render();

	[GlobalSetup(Target = nameof(RawSdl3))]
	public void SetupRaw() => Setup(usePixelium: false);

	[GlobalSetup(Target = nameof(Pixelium))]
	public void SetupPixelium() => Setup(usePixelium: true);

	private void Setup(bool usePixelium)
	{
		var (width, height) = BenchmarkDisplay.GetDimensions(Size);
		var frame = Workload is RenderWorkload.PresentOnly or RenderWorkload.RegionUpdate
			? new BenchmarkFrame(RegionSize, RegionSize)
			: new BenchmarkFrame(width, height);
		byte[] expected = GetExpectedFrame(frame, width, height);
		float[]? normalized = Workload is RenderWorkload.FloatGrayscale or RenderWorkload.TurboHeatmap
			? frame.Normalized : null;
		byte[]? region = Workload == RenderWorkload.RegionUpdate ? frame.Rgba : null;
		BenchmarkDisplay.Configure(Backend);
		try
		{
			if (usePixelium)
			{
				int threads = Workload == RenderWorkload.ParallelByteGrayscale ? Math.Min(4, Environment.ProcessorCount) : 1;
				var display = pixelium = BenchmarkDisplay.CreatePixelium(width, height, Backend, threads);
				render = Workload switch
				{
					RenderWorkload.PresentOnly => display.Present,
					RenderWorkload.RgbaUpload => () => display.DrawAsRgba(expected),
					RenderWorkload.DynamicRgba => () => display.Draw(expected),
					RenderWorkload.ByteGrayscale or RenderWorkload.ParallelByteGrayscale => () => display.DrawAsGrayscale(frame.Gray),
					RenderWorkload.FloatGrayscale => () => display.DrawAsGrayscale(normalized!),
					RenderWorkload.TurboHeatmap => () => display.DrawAsHeatmap(normalized!, ColorMap.Turbo),
					RenderWorkload.FramebufferLock => () => LockAndCopy(display, expected),
					RenderWorkload.RegionUpdate => () => display.DrawRegion(0, 0, RegionSize, RegionSize, region!),
					_ => throw new ArgumentOutOfRangeException(nameof(Workload))
				};
				SDL_PumpEvents();
				render();
				BenchmarkFrame.Validate(display, expected);
			}
			else
			{
				var display = raw = new RawSdlDisplay(width, height, BenchmarkDisplay.GetRenderer(Backend));
				render = Workload switch
				{
					RenderWorkload.PresentOnly => display.Present,
					RenderWorkload.FramebufferLock => () => display.LockAndCopy(expected),
					RenderWorkload.RegionUpdate => () => display.UploadRegion(region!, RegionSize, RegionSize),
					_ => () => display.Upload(expected)
				};
				SDL_PumpEvents();
				render();
				display.ValidateFrame(expected, width);
			}
		}
		catch
		{
			Cleanup();
			throw;
		}
	}

	private byte[] GetExpectedFrame(BenchmarkFrame frame, int width, int height)
	{
		switch (Workload)
		{
			case RenderWorkload.PresentOnly:
				return new byte[width * height * 4];
			case RenderWorkload.RegionUpdate:
				byte[] expected = new byte[width * height * 4];
				for (int y = 0; y < RegionSize; y++)
					frame.Rgba.AsSpan(y * RegionSize * 4, RegionSize * 4).CopyTo(expected.AsSpan(y * width * 4));
				return expected;
			case RenderWorkload.FloatGrayscale:
			case RenderWorkload.TurboHeatmap:
				using (var conversion = new PixelBuffer(width, height, 1))
				{
					if (Workload == RenderWorkload.FloatGrayscale)
						conversion.SetGrayscale(frame.Normalized, validate: true);
					else
						conversion.SetHeatmap(frame.Normalized, HeatmapPalettes.Get(ColorMap.Turbo), validate: true);
					return conversion.Rgba.ToArray();
				}
			default:
				return frame.Rgba;
		}
	}

	private static void LockAndCopy(Display display, byte[] rgba)
	{
		using var frame = display.LockFramebuffer();
		int rowLength = frame.Width * 4;
		for (int y = 0; y < frame.Height; y++)
			rgba.AsSpan(y * rowLength, rowLength).CopyTo(frame.GetRow(y));
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		raw?.Dispose();
		raw = null;
		pixelium?.Dispose();
		pixelium = null;
	}
}
