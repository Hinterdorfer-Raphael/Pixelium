using Kernelium;
using Kernelium.Enums;

namespace Pixelium.Test;

[TestFixture]
[NonParallelizable]
internal static class KerneliumDisplayTests
{
	[Test]
	public static void RejectsCpuBackendForGrayscaleConversion()
	{
		using var gpu = new GPU(new() { ComputeBackend = ComputeBackend.Cpu });
		using var display = new OffscreenDisplay(2, 2);

		var error = Assert.Throws<ArgumentException>(() => new KerneliumGrayscaleDisplay(display, gpu));

		Assert.That(error!.ParamName, Is.EqualTo("gpu"));
	}

	[Test]
	public static void RejectsNullKerneliumBuffer()
	{
		using var display = new OffscreenDisplay(2, 2);

		var error = Assert.Throws<ArgumentNullException>(() =>
			KerneliumDisplayExtensions.DrawAsRgba(display, null!));

		Assert.That(error!.ParamName, Is.EqualTo("buffer"));
	}
}
