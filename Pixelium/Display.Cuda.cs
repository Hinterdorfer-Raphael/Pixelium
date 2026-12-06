using System.Diagnostics;
using ILGPU;
using ILGPU.Runtime;
using ILGPU.Runtime.Cuda;
using Pixelium.Rendering;
using SDL;
using static SDL.SDL3;

namespace Pixelium;

public readonly record struct CudaFramebuffer(nint Array, int Width, int Height);

public unsafe partial class Display
{
	private CudaAccelerator? registeredAccelerator;
	private Dictionary<uint, nint>? cudaTextures;

	/// <summary>Copies interleaved RGBA bytes from a CUDA allocation into the OpenGL texture and draws the frame.</summary>
	/// <remarks>
	/// Requires a display created with CUDA interoperability. Call on the display thread
	/// after producer work has completed, and keep the allocation alive and unchanged until this call returns.
	/// </remarks>
	public void DrawCudaRgba(ArrayView<byte> image)
	{
		EnsureCudaReady();

		if (!image.IsValid || image.Length != (long)pixels.Pitch * Height)
			throw new ArgumentException("The view must contain exactly four RGBA bytes per display pixel.", nameof(image));

		var (buffer, offset) = GetViewStorage(image);
		if (buffer.Accelerator is not CudaAccelerator accelerator)
			throw new ArgumentException("The view must refer to a CUDA allocation.", nameof(image));

		ObjectDisposedException.ThrowIf(buffer.IsDisposed || accelerator.IsDisposed, buffer);
		if (offset < 0 || offset > buffer.LengthInBytes - image.Length)
			throw new ArgumentException("The view extends beyond its CUDA allocation.", nameof(image));
		DrawCudaRgbaCore(accelerator,
			unchecked((ulong)buffer.NativePtr.ToInt64()) + (ulong)offset, pixels.Pitch);
	}

	/// <summary>Draws a native CUDA RGBA8 framebuffer without a CPU readback.</summary>
	/// <remarks>
	/// The caller owns the pointer and must ensure it references at least
	/// (Height - 1) * rowPitch + Width * 4 accessible bytes in the accelerator's CUDA context.
	/// Finish producer work before calling and keep the allocation alive and unchanged until this returns.
	/// Rows start at the top left and use straight alpha. Call on the display thread.
	/// </remarks>
	public void DrawCudaRgba(CudaAccelerator accelerator, ulong devicePointer, int rowPitch)
	{
		EnsureCudaReady();
		ArgumentNullException.ThrowIfNull(accelerator);
		ObjectDisposedException.ThrowIf(accelerator.IsDisposed, accelerator);
		ArgumentOutOfRangeException.ThrowIfZero(devicePointer);
		ArgumentOutOfRangeException.ThrowIfLessThan(rowPitch, pixels.Pitch);
		DrawCudaRgbaCore(accelerator, devicePointer, rowPitch);
	}

	private void DrawCudaRgbaCore(CudaAccelerator accelerator, ulong devicePointer, int rowPitch)
	{
		long updateStarted = Stopwatch.GetTimestamp();
		SDL_Texture* destination = spareTexture != null ? spareTexture : texture;
		var (name, target) = PrepareCudaTexture(destination);
		UseCudaAccelerator(accelerator);
		using (accelerator.BindScoped())
		{
			nint resource = GetCudaResource(name, target);
			CudaTextureCopy.Copy(devicePointer, resource, rowPitch, pixels.Pitch, Height);
		}

		CommitTexture(destination, updateStarted);
	}

	/// <summary>Lets a CUDA producer write directly into the presentation texture.</summary>
	/// <remarks>
	/// The callback receives a CUDA array handle valid only for the duration of the callback.
	/// The accelerator's CUDA context is bound during the callback. Fully initialize the
	/// straight-alpha RGBA8 frame. A failed write leaves the previous frame available.
	/// </remarks>
	public void WriteCudaFramebuffer(CudaAccelerator accelerator, Action<CudaFramebuffer> write)
	{
		EnsureCudaReady();
		ArgumentNullException.ThrowIfNull(accelerator);
		ArgumentNullException.ThrowIfNull(write);
		ObjectDisposedException.ThrowIf(accelerator.IsDisposed, accelerator);

		long updateStarted = Stopwatch.GetTimestamp();
		if (spareTexture == null)
		{
			SDL_ScaleMode mode;
			CheckSdl(SDL_GetTextureScaleMode(texture, &mode));
			spareTexture = CreateTexture(mode == SDL_ScaleMode.SDL_SCALEMODE_NEAREST
				? ScaleMode.Nearest : ScaleMode.Linear);
		}

		SDL_Texture* destination = spareTexture;
		var (name, target) = PrepareCudaTexture(destination);
		UseCudaAccelerator(accelerator);
		gpuWriting = true;
		try
		{
			using var binding = accelerator.BindScoped();
			using var mapped = CudaTextureCopy.Map(GetCudaResource(name, target));
			try
			{
				write(new CudaFramebuffer(mapped.Array, Width, Height));
			}
			finally
			{
				accelerator.Synchronize();
			}
		}
		finally
		{
			gpuWriting = false;
		}

		CommitTexture(destination, updateStarted);
	}

	private void UseCudaAccelerator(CudaAccelerator accelerator)
	{
		if (ReferenceEquals(registeredAccelerator, accelerator))
			return;

		ReleaseCudaTextures();
		registeredAccelerator = accelerator;
	}

	private nint GetCudaResource(uint name, uint target)
	{
		cudaTextures ??= new();
		if (!cudaTextures.TryGetValue(name, out nint resource))
		{
			resource = CudaTextureCopy.Register(name, target);
			cudaTextures.Add(name, resource);
		}
		return resource;
	}

	private void ReleaseCudaTextures()
	{
		var accelerator = registeredAccelerator;
		registeredAccelerator = null;
		if (cudaTextures is not { Count: > 0 } registrations)
			return;

		cudaTextures = null;
		// ILGPU destroys its CUDA context when the accelerator is disposed,
		// which also releases its graphics registrations.
		if (accelerator is null || accelerator.IsDisposed)
			return;

		CheckSdl(SDL_GL_MakeCurrent(window, glContext));
		using var binding = accelerator.BindScoped();
		Exception? failure = null;
		foreach (nint resource in registrations.Values)
		{
			try
			{
				CudaTextureCopy.Unregister(resource);
			}
			catch (InvalidOperationException error)
			{
				failure ??= error;
			}
		}

		if (failure != null)
			throw failure;
	}

	private static (MemoryBuffer Buffer, long Offset) GetViewStorage<TView>(TView view)
		where TView : struct, IContiguousArrayView => (view.Buffer, view.IndexInBytes);

	private void EnsureCudaReady()
	{
		EnsureReady();
		if (glContext == null)
			throw new InvalidOperationException("CUDA drawing requires a display created with UseCudaInterop enabled.");
	}

	private (uint Name, uint Target) PrepareCudaTexture(SDL_Texture* destination)
	{
		CheckSdl(SDL_GL_MakeCurrent(window, glContext));
		CheckSdl(SDL_FlushRenderer(renderer));
		var properties = SDL_GetTextureProperties(destination);
		long name = SDL_GetNumberProperty(properties, "SDL.texture.opengl.texture"u8, 0);
		long target = SDL_GetNumberProperty(properties, "SDL.texture.opengl.target"u8, 0);
		if (name == 0 || target == 0)
			throw new InvalidOperationException("SDL did not expose a compatible OpenGL texture.");
		return (checked((uint)name), checked((uint)target));
	}
}
