using System.Runtime.InteropServices;

namespace Pixelium.Rendering;

internal static unsafe class CudaTextureCopy
{
	private const uint SurfaceLoadStore = 4;
	private const int DeviceMemory = 2;
	private const int ArrayMemory = 3;

	private static readonly Lazy<bool> hasCudaDevice = new(CheckCudaDevice);

	internal static bool HasCudaDevice => hasCudaDevice.Value;

	private static bool CheckCudaDevice()
	{
		try
		{
			var driver = Driver.Instance;
			int count;
			return driver.GetOpenGlDevices != null && driver.Initialize(0) == 0 &&
				driver.GetDeviceCount(&count) == 0 && count > 0;
		}
		catch (Exception error) when (error is PlatformNotSupportedException or EntryPointNotFoundException)
		{
			return false;
		}
	}

	internal static bool HasCurrentOpenGlDevice()
	{
		const uint allDevices = 1;
		uint count;
		int device;
		var getDevices = Driver.Instance.GetOpenGlDevices;
		return getDevices != null && getDevices(&count, &device, 1, allDevices) == 0 && count > 0;
	}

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

	internal static void UnregisterTextures(Dictionary<uint, nint> registrations, Action<nint> unregister)
	{
		// Dictionary permits removal during enumeration. A failed handle stays registered for retry.
		foreach (var (texture, resource) in registrations)
		{
			unregister(resource);
			registrations.Remove(texture);
		}
	}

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

		internal readonly delegate* unmanaged<uint, int> Initialize;
		internal readonly delegate* unmanaged<int*, int> GetDeviceCount;
		internal readonly delegate* unmanaged<uint*, int*, uint, uint, int> GetOpenGlDevices;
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
				Initialize = (delegate* unmanaged<uint, int>)NativeLibrary.GetExport(handle, "cuInit");
				GetDeviceCount = (delegate* unmanaged<int*, int>)NativeLibrary.GetExport(handle, "cuDeviceGetCount");
				if (NativeLibrary.TryGetExport(handle, "cuGLGetDevices_v2", out nint getOpenGlDevices) ||
					NativeLibrary.TryGetExport(handle, "cuGLGetDevices", out getOpenGlDevices))
				{
					GetOpenGlDevices = (delegate* unmanaged<uint*, int*, uint, uint, int>)getOpenGlDevices;
				}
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
