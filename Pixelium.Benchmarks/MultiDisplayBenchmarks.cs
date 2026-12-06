using BenchmarkDotNet.Attributes;
using Pixelium;
using static SDL.SDL3;

[MemoryDiagnoser]
public class MultiDisplayBenchmarks
{
	private readonly List<RawSdlDisplay> raw = new();
	private readonly List<Display> pixelium = new();
	private byte[] expected = null!;
	private Action render = null!;

	[Params(1, 10)]
	public int Displays { get; set; }

	[ParamsAllValues]
	public RenderBackend Backend { get; set; }

	[Params(RenderWorkload.PresentOnly, RenderWorkload.RgbaUpload)]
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
		var (width, height) = BenchmarkDisplay.GetDimensions(FrameSize.Hd);
		bool upload = Workload == RenderWorkload.RgbaUpload;
		expected = upload ? new BenchmarkFrame(width, height).Rgba : new byte[width * height * 4];

		try
		{
			BenchmarkDisplay.Configure(Backend);
			if (usePixelium)
			{
				for (int i = 0; i < Displays; i++)
					pixelium.Add(BenchmarkDisplay.CreatePixelium(width, height, Backend));

				render = upload ? UploadPixelium : PresentPixelium;
				SDL_PumpEvents();
				render();
				foreach (var display in pixelium)
					BenchmarkFrame.Validate(display, expected);
			}
			else
			{
				string? renderer = BenchmarkDisplay.GetRenderer(Backend);
				for (int i = 0; i < Displays; i++)
					raw.Add(new RawSdlDisplay(width, height, renderer));

				render = upload ? UploadRaw : PresentRaw;
				SDL_PumpEvents();
				render();
				foreach (var display in raw)
					display.ValidateFrame(expected, width);
			}
		}
		catch
		{
			Cleanup();
			throw;
		}
	}

	private void PresentRaw()
	{
		foreach (var display in raw)
			display.Present();
	}

	private void UploadRaw()
	{
		foreach (var display in raw)
			display.Upload(expected);
	}

	private void PresentPixelium()
	{
		foreach (var display in pixelium)
			display.Present();
	}

	private void UploadPixelium()
	{
		foreach (var display in pixelium)
			display.DrawAsRgba(expected);
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		for (int i = pixelium.Count - 1; i >= 0; i--)
			pixelium[i].Dispose();
		pixelium.Clear();

		for (int i = raw.Count - 1; i >= 0; i--)
			raw[i].Dispose();
		raw.Clear();
	}
}
