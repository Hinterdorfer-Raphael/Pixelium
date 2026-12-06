using BenchmarkDotNet.Attributes;
using ILGPU;
using ILGPU.Runtime;
using ILGPU.Runtime.Cuda;
using Pixelium;
using static SDL.SDL3;

[MemoryDiagnoser]
public class CudaRenderingBenchmarks
{
	private Context? context;
	private CudaAccelerator? accelerator;
	private MemoryBuffer1D<byte, Stride1D.Dense>? allocation;
	private RawSdlDisplay? raw;
	private Display? pixelium;
	private ulong devicePointer;

	[ParamsAllValues]
	public FrameSize Size { get; set; }

	[Benchmark(Baseline = true)]
	public void RawSdl3Cuda() => raw!.UploadCuda(devicePointer);

	[Benchmark]
	public void PixeliumCuda() => pixelium!.DrawCudaRgba(allocation!.View);

	[GlobalSetup(Target = nameof(RawSdl3Cuda))]
	public void SetupRaw() => Setup(usePixelium: false);

	[GlobalSetup(Target = nameof(PixeliumCuda))]
	public void SetupPixelium() => Setup(usePixelium: true);

	private void Setup(bool usePixelium)
	{
		var (width, height) = BenchmarkDisplay.GetDimensions(Size);
		byte[] expected = new BenchmarkFrame(width, height).Rgba;
		BenchmarkDisplay.Configure(RenderBackend.OpenGL);
		try
		{
			context = Context.Create(builder => builder.Cuda());
			accelerator = context.CreateCudaAccelerator(0);
			allocation = accelerator.Allocate1D<byte>(expected.Length);
			allocation.CopyFromCPU(expected);
			accelerator.Synchronize();
			devicePointer = unchecked((ulong)allocation.NativePtr.ToInt64());

			if (usePixelium)
			{
				pixelium = BenchmarkDisplay.CreatePixelium(width, height, RenderBackend.OpenGL, cuda: true);
				SDL_PumpEvents();
				PixeliumCuda();
				BenchmarkFrame.Validate(pixelium, expected);
			}
			else
			{
				raw = new RawSdlDisplay(width, height, "opengl", accelerator);
				SDL_PumpEvents();
				RawSdl3Cuda();
				raw.ValidateFrame(expected, width);
			}
		}
		catch
		{
			Cleanup();
			throw;
		}
	}

	[GlobalCleanup]
	public void Cleanup()
	{
		try
		{
			raw?.Dispose();
			pixelium?.Dispose();
		}
		finally
		{
			raw = null;
			pixelium = null;
			allocation?.Dispose();
			allocation = null;
			accelerator?.Dispose();
			accelerator = null;
			context?.Dispose();
			context = null;
		}
	}
}
