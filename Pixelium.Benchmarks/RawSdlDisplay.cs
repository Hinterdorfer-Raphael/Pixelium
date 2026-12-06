using ILGPU.Runtime.Cuda;
using Pixelium.Rendering;
using SDL;
using static SDL.SDL3;

internal sealed unsafe class RawSdlDisplay : IDisposable
{
	private readonly int height;
	private readonly int pitch;
	private readonly CudaAccelerator? cuda;
	private SDL_Window* window;
	private SDL_Surface* surface;
	private SDL_Renderer* renderer;
	private SDL_Texture* texture;
	private SDL_GLContextState* glContext;
	private nint cudaResource;
	private bool initializedVideo;

	internal RawSdlDisplay(int width, int height, string? rendererName, CudaAccelerator? cuda = null, bool hidden = false)
	{
		this.height = height;
		this.cuda = cuda;
		pitch = width * 4;
		try
		{
			if (rendererName is null)
			{
				surface = SDL_CreateSurface(width, height, RgbaFormat);
				Check(surface != null);
				renderer = SDL_CreateSoftwareRenderer(surface);
			}
			else
			{
				Check(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));
				initializedVideo = true;
				var flags = cuda is null ? 0 : SDL_WindowFlags.SDL_WINDOW_OPENGL;
				if (hidden)
					flags |= SDL_WindowFlags.SDL_WINDOW_HIDDEN;
				window = SDL_CreateWindow("Raw SDL3 benchmark", width, height, flags);
				Check(window != null);
				renderer = SDL_CreateRenderer(window, rendererName);
			}
			Check(renderer != null);
			if (rendererName is not null && (string?)SDL_GetRendererName(renderer) != rendererName)
				throw new InvalidOperationException($"Raw SDL3 did not select the expected renderer ({rendererName}).");

			texture = SDL_CreateTexture(renderer, RgbaFormat, SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, width, height);
			Check(texture != null);
			Check(SDL_SetTextureScaleMode(texture, SDL_ScaleMode.SDL_SCALEMODE_NEAREST));
			Check(SDL_SetTextureBlendMode(texture, SDL_BlendMode.SDL_BLENDMODE_BLEND));
			var blank = new byte[pitch * height];
			fixed (byte* pixels = blank)
				Check(SDL_UpdateTexture(texture, null, (nint)pixels, pitch));

			if (cuda is not null)
			{
				glContext = SDL_GL_GetCurrentContext();
				Check(glContext != null);
				var props = SDL_GetTextureProperties(texture);
				uint name = checked((uint)SDL_GetNumberProperty(props, "SDL.texture.opengl.texture"u8, 0));
				uint target = checked((uint)SDL_GetNumberProperty(props, "SDL.texture.opengl.target"u8, 0));
				using var binding = cuda.BindScoped();
				cudaResource = CudaTextureCopy.Register(name, target);
			}
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	internal long MaxTextureSize => SDL_GetNumberProperty(SDL_GetRendererProperties(renderer),
		"SDL.renderer.max_texture_size"u8, 0);

	internal static SDL_PixelFormat RgbaFormat => BitConverter.IsLittleEndian
		? SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888
		: SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888;

	internal void Present()
	{
		RenderFrame();
		Check(SDL_RenderPresent(renderer));
	}

	internal void ValidateFrame(byte[] expected, int width)
	{
		RenderFrame();
		SDL_Surface* captured = SDL_RenderReadPixels(renderer, null);
		Check(captured != null);
		try
		{
			BenchmarkFrame.Validate(captured, expected, width, height);
		}
		finally
		{
			SDL_DestroySurface(captured);
		}
	}

	private void RenderFrame()
	{
		Check(SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255));
		Check(SDL_RenderClear(renderer));
		Check(SDL_RenderTexture(renderer, texture, null, null));
	}

	internal void Upload(ReadOnlySpan<byte> rgba)
	{
		fixed (byte* pixels = rgba)
			Check(SDL_UpdateTexture(texture, null, (nint)pixels, pitch));
		Present();
	}

	internal void LockAndCopy(ReadOnlySpan<byte> rgba)
	{
		nint memory;
		int rowPitch;
		Check(SDL_LockTexture(texture, null, &memory, &rowPitch));
		try
		{
			for (int y = 0; y < height; y++)
				rgba.Slice(y * pitch, pitch).CopyTo(new Span<byte>((void*)(memory + y * rowPitch), pitch));
		}
		finally
		{
			SDL_UnlockTexture(texture);
		}
		Present();
	}

	internal void UploadRegion(ReadOnlySpan<byte> rgba, int width, int height)
	{
		SDL_Rect region = new() { w = width, h = height };
		fixed (byte* pixels = rgba)
			Check(SDL_UpdateTexture(texture, &region, (nint)pixels, width * 4));
		Present();
	}

	internal void UploadCuda(ulong devicePointer)
	{
		Check(SDL_GL_MakeCurrent(window, glContext));
		Check(SDL_FlushRenderer(renderer));
		using (cuda!.BindScoped())
			CudaTextureCopy.Copy(devicePointer, cudaResource, pitch, pitch, height);

		Present();
	}

	public void Dispose()
	{
		try
		{
			if (cudaResource != 0)
			{
				using var binding = cuda!.BindScoped();
				CudaTextureCopy.Unregister(cudaResource);
			}
		}
		finally
		{
			if (texture != null)
				SDL_DestroyTexture(texture);
			if (renderer != null)
				SDL_DestroyRenderer(renderer);
			if (surface != null)
				SDL_DestroySurface(surface);
			if (window != null)
				SDL_DestroyWindow(window);
			if (initializedVideo)
				SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_VIDEO);
		}
	}

	internal static void Check(bool success)
	{
		if (!success)
			throw new InvalidOperationException(SDL_GetError());
	}
}
