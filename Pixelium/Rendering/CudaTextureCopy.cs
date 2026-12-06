using System.Runtime.InteropServices;

namespace Pixelium.Rendering;

internal static unsafe class CudaTextureCopy
{
	private const uint SurfaceLoadStore = 4;
	private const int DeviceMemory = 2;
	private const int ArrayMemory = 3;

	internal static void Copy(ulong source, nint resource, int sourcePitch, int widthInBytes, int height)
	{
		using var mapped = Map(resource);
		CopyToArray(source, mapped.Array, sourcePitch, widthInBytes, height);
	}

	internal static void CopyToArray(ulong source, nint array, int sourcePitch, int widthInBytes, int height)
	{
		var copy = new Copy2D
		{
			SourceType = DeviceMemory,
			SourceDevice = source,
			SourcePitch = (nuint)sourcePitch,
			DestinationType = ArrayMemory,
			DestinationArray = array,
			WidthInBytes = (nuint)widthInBytes,
			Height = (nuint)height
		};
		var driver = Driver.Instance;
		Check(driver.CopyToArray(&copy), "copy CUDA pixels into the texture");
		Check(driver.SynchronizeStream(0), "finish copying CUDA pixels");
	}

	internal static nint Register(uint texture, uint target)
	{
		nint resource;
		Check(Driver.Instance.RegisterImage(&resource, texture, target, SurfaceLoadStore), "register OpenGL texture");
		return resource;
	}

	internal static void Unregister(nint resource) =>
		Check(Driver.Instance.UnregisterResource(resource), "unregister OpenGL texture");

	internal static MappedTexture Map(nint resource)
	{
		var driver = Driver.Instance;
		Check(driver.MapResources(1, &resource, 0), "map OpenGL texture");
		try
		{
			nint array;
			Check(driver.GetMappedArray(&array, resource, 0, 0), "retrieve mapped texture");
			return new MappedTexture(resource, array);
		}
		catch
		{
			Check(driver.UnmapResources(1, &resource, 0), "unmap OpenGL texture");
			throw;
		}
	}

	internal readonly ref struct MappedTexture(nint resource, nint array)
	{
		internal nint Array { get; } = array;

		public void Dispose()
		{
			nint handle = resource;
			Check(Driver.Instance.UnmapResources(1, &handle, 0), "unmap OpenGL texture");
		}
	}

	private static void Check(int result, string operation)
	{
		if (result != 0)
			throw new InvalidOperationException($"CUDA could not {operation} (driver error {result}).");
	}

	// Matches CUDA_MEMCPY2D from the CUDA Driver API.
	[StructLayout(LayoutKind.Sequential)]
	private struct Copy2D
	{
		internal nuint SourceXInBytes;
		internal nuint SourceY;
		internal int SourceType;
		internal nint SourceHost;
		internal ulong SourceDevice;
		internal nint SourceArray;
		internal nuint SourcePitch;
		internal nuint DestinationXInBytes;
		internal nuint DestinationY;
		internal int DestinationType;
		internal nint DestinationHost;
		internal ulong DestinationDevice;
		internal nint DestinationArray;
		internal nuint DestinationPitch;
		internal nuint WidthInBytes;
		internal nuint Height;
	}

	private sealed class Driver
	{
		private static readonly Lazy<Driver> driver = new(() => new Driver());
		internal static Driver Instance => driver.Value;

		internal readonly delegate* unmanaged<nint*, uint, uint, uint, int> RegisterImage;
		internal readonly delegate* unmanaged<uint, nint*, nint, int> MapResources;
		internal readonly delegate* unmanaged<nint*, nint, uint, uint, int> GetMappedArray;
		internal readonly delegate* unmanaged<Copy2D*, int> CopyToArray;
		internal readonly delegate* unmanaged<nint, int> SynchronizeStream;
		internal readonly delegate* unmanaged<uint, nint*, nint, int> UnmapResources;
		internal readonly delegate* unmanaged<nint, int> UnregisterResource;

		private Driver()
		{
			if (!Environment.Is64BitProcess || !(OperatingSystem.IsWindows() || OperatingSystem.IsLinux()))
				throw new PlatformNotSupportedException("CUDA/OpenGL interoperability requires 64-bit Windows or Linux.");

			string library = OperatingSystem.IsWindows() ? "nvcuda.dll" : "libcuda.so.1";
			if (!NativeLibrary.TryLoad(library, out nint handle))
				throw new PlatformNotSupportedException("The NVIDIA CUDA driver is unavailable.");

			try
			{
				RegisterImage = (delegate* unmanaged<nint*, uint, uint, uint, int>)NativeLibrary.GetExport(handle, "cuGraphicsGLRegisterImage");
				MapResources = (delegate* unmanaged<uint, nint*, nint, int>)NativeLibrary.GetExport(handle, "cuGraphicsMapResources");
				GetMappedArray = (delegate* unmanaged<nint*, nint, uint, uint, int>)NativeLibrary.GetExport(handle, "cuGraphicsSubResourceGetMappedArray");
				CopyToArray = (delegate* unmanaged<Copy2D*, int>)NativeLibrary.GetExport(handle, "cuMemcpy2DUnaligned_v2");
				SynchronizeStream = (delegate* unmanaged<nint, int>)NativeLibrary.GetExport(handle, "cuStreamSynchronize");
				UnmapResources = (delegate* unmanaged<uint, nint*, nint, int>)NativeLibrary.GetExport(handle, "cuGraphicsUnmapResources");
				UnregisterResource = (delegate* unmanaged<nint, int>)NativeLibrary.GetExport(handle, "cuGraphicsUnregisterResource");
			}
			catch
			{
				NativeLibrary.Free(handle);
				throw;
			}
		}
	}
}
