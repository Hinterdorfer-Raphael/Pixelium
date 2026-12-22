using Pixelium.Rendering;

namespace Pixelium.Test;

[TestFixture]
internal static class CudaTextureCleanupTests
{
	[Test]
	public static void CleanupRetainsHandlesThatStillNeedUnregistering()
	{
		var registrations = new Dictionary<uint, nint> { [1] = 100, [2] = 200, [3] = 300 };
		var unregistered = new List<nint>();
		var failure = new InvalidOperationException("Unregister failed.");

		var error = Assert.Throws<InvalidOperationException>(() =>
			CudaTextureCopy.UnregisterTextures(registrations, resource =>
			{
				if (resource == 200)
					throw failure;
				unregistered.Add(resource);
			}));

		Assert.That(error, Is.SameAs(failure));
		Assert.That(unregistered, Is.EqualTo(new nint[] { 100 }));
		Assert.That(registrations.Values, Is.EquivalentTo(new nint[] { 200, 300 }));

		CudaTextureCopy.UnregisterTextures(registrations, unregistered.Add);

		Assert.That(registrations, Is.Empty);
		Assert.That(unregistered, Is.EqualTo(new nint[] { 100, 200, 300 }));
	}
}
