using Kernelium.Memory;

namespace Pixelium;

public static class KerneliumDisplayExtensions
{
	/// <summary>Presents a CUDA-backed Kernelium RGBA buffer without a CPU download.</summary>
	public static void DrawAsRgba(this Display display, GPUBuffer<byte> buffer)
	{
		ArgumentNullException.ThrowIfNull(display);
		ArgumentNullException.ThrowIfNull(buffer);
		display.DrawCudaRgba(buffer.View);
	}
}
