using ILGPU;
using ILGPU.Runtime.Cuda;
using Pixelium;
using SDL;
using static SDL.SDL3;

public enum RenderBackend
{
	OffscreenSoftware,
	OpenGL,
	Direct3D11,
	Metal
}

public enum FrameSize
{
	Hd,
	FullHd,
	UltraHd8K
}

internal static class BenchmarkDisplay
{
	internal static (int Width, int Height) GetDimensions(FrameSize size) => size switch
	{
		FrameSize.Hd => (1280, 720),
		FrameSize.FullHd => (1920, 1080),
		FrameSize.UltraHd8K => (7680, 4320),
		_ => throw new ArgumentOutOfRangeException(nameof(size))
	};

	internal static void Configure(RenderBackend backend)
	{
		string? renderer = GetRenderer(backend);
		RawSdlDisplay.Check(SDL_SetHintWithPriority("SDL_RENDER_DRIVER"u8, renderer,
			SDL_HintPriority.SDL_HINT_OVERRIDE));
		RawSdlDisplay.Check(SDL_SetHintWithPriority("SDL_RENDER_VSYNC"u8, "0"u8,
			SDL_HintPriority.SDL_HINT_OVERRIDE));
	}

	internal static unsafe bool CanUse(RenderBackend backend, out bool supports8K)
	{
		supports8K = backend == RenderBackend.OffscreenSoftware;
		if (supports8K)
			return true;
		if (backend == RenderBackend.Direct3D11 && !OperatingSystem.IsWindows() ||
			backend == RenderBackend.Metal && !OperatingSystem.IsMacOS())
			return false;

		try
		{
			Configure(backend);
			using var display = new RawSdlDisplay(64, 64, GetRenderer(backend), hidden: true);
			if ((string?)SDL_GetCurrentVideoDriver() is null or "offscreen" or "dummy")
				return false;

			var mode = SDL_GetCurrentDisplayMode(SDL_GetPrimaryDisplay());
			var (width, height) = GetDimensions(FrameSize.UltraHd8K);
			supports8K = mode != null && mode->w >= width && mode->h >= height &&
				display.MaxTextureSize >= Math.Max(width, height);
			return true;
		}
		catch (InvalidOperationException)
		{
			return false;
		}
	}

	internal static bool CanUseCuda()
	{
		try
		{
			using var context = Context.Create(builder => builder.Cuda());
			if (context.GetCudaDevices().Count == 0)
				return false;

			using var accelerator = context.CreateCudaAccelerator(0);
			using var display = new RawSdlDisplay(64, 64, "opengl", accelerator, hidden: true);
			return true;
		}
		catch (Exception error) when (error is InvalidOperationException or NotSupportedException or CudaException)
		{
			return false;
		}
	}

	internal static string? GetRenderer(RenderBackend backend) => backend switch
	{
		RenderBackend.OffscreenSoftware => null,
		RenderBackend.OpenGL => "opengl",
		RenderBackend.Direct3D11 => "direct3d11",
		RenderBackend.Metal => "metal",
		_ => throw new ArgumentOutOfRangeException(nameof(backend))
	};

	internal static Display CreatePixelium(int width, int height, RenderBackend backend, int threads = 1, bool cuda = false)
	{
		var configuration = new DisplayConfiguration
		{
			Width = width,
			Height = height,
			Title = "Pixelium benchmark",
			Resizable = false,
			ConversionThreads = threads,
			UseCudaInterop = cuda
		};
		var display = backend == RenderBackend.OffscreenSoftware
			? new OffscreenDisplay(configuration)
			: new Display(configuration);
		try
		{
			if (GetRenderer(backend) is string renderer)
				VerifyRenderer(renderer);
			return display;
		}
		catch
		{
			display.Dispose();
			throw;
		}
	}

	private static unsafe void VerifyRenderer(string expected)
	{
		int count;
		SDL_Window** windows = SDL_GetWindows(&count);
		try
		{
			if (windows == null || count == 0)
				throw new InvalidOperationException("SDL did not report a benchmark window.");

			for (int i = 0; i < count; i++)
			{
				if ((string?)SDL_GetRendererName(SDL_GetRenderer(windows[i])) != expected)
					throw new InvalidOperationException($"Pixelium did not select the expected SDL renderer ({expected}).");
			}
		}
		finally
		{
			SDL_free(windows);
		}
	}
}
