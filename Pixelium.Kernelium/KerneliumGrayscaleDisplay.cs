using ILGPU;
using ILGPU.Algorithms;
using ILGPU.Runtime.Cuda;
using Kernelium;
using Kernelium.Memory;

namespace Pixelium;

/// <summary>Converts Kernelium float frames to RGBA on CUDA and presents them without a CPU download.</summary>
public sealed class KerneliumGrayscaleDisplay : IDisposable
{
	private readonly Display display;
	private readonly Kernel convert;
	private readonly GPUBuffer<byte> rgba;
	private readonly int pixelCount;

	public KerneliumGrayscaleDisplay(Display display, GPU gpu)
	{
		ArgumentNullException.ThrowIfNull(display);
		ArgumentNullException.ThrowIfNull(gpu);
		if (gpu.Accelerator is not CudaAccelerator)
			throw new ArgumentException("The GPU must use the CUDA backend.", nameof(gpu));

		this.display = display;
		pixelCount = checked(display.Width * display.Height);
		convert = gpu.CreateKernel(Convert);
		rgba = gpu.Allocate<byte>(checked(pixelCount * 4));
	}

	public void DrawAsGrayscale(GPUBuffer<float> buffer)
	{
		ArgumentNullException.ThrowIfNull(buffer);
		if (buffer.Length != pixelCount)
			throw new ArgumentException("Supply one float per framebuffer pixel.", nameof(buffer));

		convert.Execute(pixelCount, pixelCount, buffer, rgba);
		display.DrawCudaRgba(rgba.View);
	}

	public void Dispose() => rgba.Dispose();

	private static void Convert(int length, ArrayView<float> source, ArrayView<byte> destination)
	{
		int i = Grid.GlobalIndex.X;
		if (i >= length)
			return;

		byte value = (byte)(XMath.Clamp(source[i], 0f, 1f) * 255f);
		int offset = i * 4;
		destination[offset] = value;
		destination[offset + 1] = value;
		destination[offset + 2] = value;
		destination[offset + 3] = 255;
	}
}
