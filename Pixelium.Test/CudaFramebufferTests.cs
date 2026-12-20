using ILGPU;
using ILGPU.Runtime;
using ILGPU.Runtime.Cuda;
using Pixelium.Rendering;
using static SDL.SDL3;

namespace Pixelium.Test;

[TestFixture]
[NonParallelizable]
internal sealed unsafe class CudaFramebufferTests
{
	[TestCase(null)]
	[TestCase(true)]
	[Explicit("Requires an NVIDIA CUDA device and a desktop OpenGL context on that device.")]
	public void DrawsOutputFromAnOffsetCudaView(bool? useCudaInterop)
	{
		using var context = Context.Create(builder => builder.Cuda());
		using var cuda = context.CreateCudaAccelerator(0);
		using var display = CreateDisplay(useCudaInterop);
		Assert.That(display.IsCudaInteropEnabled, Is.True);
		using var rgba = cuda.Allocate1D<byte>(20);
		ArrayView<byte> frame = rgba.View.SubView(4, 16);
		var fill = cuda.LoadAutoGroupedStreamKernel<Index1D, ArrayView<byte>>(FillFrame);
		fill(4, frame);
		cuda.Synchronize();

		display.DrawCudaRgba(frame);

		AssertRightEdge(display, (0, 255, 0), (255, 255, 255));
	}

	[TestCase(8)]
	[TestCase(12)]
	[Explicit("Requires an NVIDIA CUDA device and a desktop OpenGL context on that device.")]
	public void DrawsNativeCudaRowsUsingTheSuppliedPitch(int rowPitch)
	{
		using var context = Context.Create(builder => builder.Cuda());
		using var cuda = context.CreateCudaAccelerator(0);
		using var display = CreateDisplay();
		byte[] source = new byte[rowPitch + 8];
		byte[] top = [255, 0, 0, 255, 0, 0, 255, 255];
		byte[] bottom = [255, 255, 255, 255, 255, 255, 0, 255];
		top.CopyTo(source, 0);
		bottom.CopyTo(source, rowPitch);
		using var rgba = cuda.Allocate1D<byte>(source.Length);
		rgba.CopyFromCPU(source);
		ulong pointer = unchecked((ulong)rgba.NativePtr.ToInt64());

		Assert.Throws<ArgumentOutOfRangeException>(() => display.DrawCudaRgba(cuda, pointer, 7));
		Assert.Throws<ArgumentOutOfRangeException>(() => display.DrawCudaRgba(cuda, 0, rowPitch));

		for (int frame = 0; frame < 3; frame++)
			display.DrawCudaRgba(cuda, pointer, rowPitch);

		AssertRightEdge(display, (0, 0, 255), (255, 255, 0));
	}

	[Test]
	[Explicit("Requires an NVIDIA CUDA device and a desktop OpenGL context on that device.")]
	public void PreservesThePreviousFrameWhenTheProducerThrows()
	{
		using var context = Context.Create(builder => builder.Cuda());
		using var cuda = context.CreateCudaAccelerator(0);
		using var display = new Display(2, 2, isResizable: false, useCudaInterop: true);
		using var rgba = cuda.Allocate1D<byte>(16);
		rgba.CopyFromCPU(new byte[]
		{
			255, 0, 0, 255, 255, 0, 0, 255,
			255, 0, 0, 255, 255, 0, 0, 255
		});
		ulong pointer = unchecked((ulong)rgba.NativePtr.ToInt64());

		// Register the first texture through the ordinary draw path.
		display.DrawCudaRgba(rgba.View);
		byte[] previous = [0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255, 0, 255];
		display.DrawAsRgba(previous);
		var failure = new InvalidOperationException("Producer failed.");

		var error = Assert.Throws<InvalidOperationException>(() =>
			display.WriteCudaFramebuffer(cuda, frame =>
			{
				CudaTextureCopy.CopyToArray(pointer, frame.Array, 8, 8, 1);
				throw failure;
			}));

		Assert.That(error, Is.SameAs(failure));
		Assert.That(display.Statistics.FramesPresented, Is.EqualTo(2));
		AssertRightEdge(display, (0, 255, 0), (0, 255, 0));

		display.WriteCudaFramebuffer(cuda, frame =>
		{
			Assert.That(frame.Array, Is.Not.Zero);
			Assert.That((frame.Width, frame.Height), Is.EqualTo((2, 2)));
			Assert.Throws<InvalidOperationException>(display.Present);
			CudaTextureCopy.CopyToArray(pointer, frame.Array, 8, 8, 2);
		});
		Assert.That(display.Statistics.FramesPresented, Is.EqualTo(3));
		AssertRightEdge(display, (255, 0, 0), (255, 0, 0));

		// The initial texture's cached copy registration also supports direct writes.
		display.WriteCudaFramebuffer(cuda, frame =>
			CudaTextureCopy.CopyToArray(pointer, frame.Array, 8, 8, 2));
		AssertRightEdge(display, (255, 0, 0), (255, 0, 0));
	}

	private static Display CreateDisplay(bool? useCudaInterop = true) => new(new()
	{
		Width = 2,
		Height = 2,
		UseCudaInterop = useCudaInterop,
		DoubleBuffered = true
	});

	private static void FillFrame(Index1D index, ArrayView<byte> output)
	{
		if (index >= output.Length / 4)
			return;

		int offset = index * 4;
		output[offset] = index == 1 ? (byte)0 : (byte)255;
		output[offset + 1] = 255;
		output[offset + 2] = index == 1 ? (byte)0 : (byte)255;
		output[offset + 3] = 255;
	}

	private static void AssertRightEdge(Display display, (byte, byte, byte) top, (byte, byte, byte) bottom)
	{
		string directory = Directory.CreateTempSubdirectory("pixelium-cuda-").FullName;
		try
		{
			string path = Path.Combine(directory, "frame.png");
			display.SaveScreenshot(path);
			var surface = SDL_LoadPNG(path);
			Assert.That(surface != null, Is.True, (string?)SDL_GetError());
			try
			{
				AssertPixel(0, top);
				AssertPixel(surface->h - 1, bottom);

				void AssertPixel(int y, (byte, byte, byte) expected)
				{
					byte red, green, blue, alpha;
					bool read = SDL_ReadSurfacePixel(surface, surface->w - 1, y, &red, &green, &blue, &alpha);
					Assert.That(read, Is.True, (string?)SDL_GetError());
					Assert.That((red, green, blue), Is.EqualTo(expected));
				}
			}
			finally
			{
				SDL_DestroySurface(surface);
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
