using System.Diagnostics;
using System.Runtime.CompilerServices;
using Pixelium.Rendering;
using SDL;
using static SDL.SDL3;

namespace Pixelium;

public unsafe partial class Display : IDisposable
{
	private SDL_Window* window;
	private SDL_Renderer* renderer;
	private SDL_Texture* texture;
	private SDL_Texture* spareTexture;
	private SDL_Surface* surface;
	private readonly PixelBuffer pixels;
	private readonly SDL_GLContextState* glContext;
	private readonly int ownerThread = Environment.CurrentManagedThreadId;
	private readonly bool validateInput;
	private readonly bool offscreen;
	private bool initializedVideo;

	public int Width { get; }
	public int Height { get; }
	public ColorMap ColorMap { get; set; } = ColorMap.Turbo;

	/// <summary>Whether this display selected its CUDA/OpenGL presentation path.</summary>
	public bool IsCudaInteropEnabled => glContext != null;

	public bool IsOpen { get; private set; } = true;
	public bool AutoPresent
	{
		get => renderTrigger != RenderTrigger.Manual;
		set
		{
			CheckThread();
			renderTrigger = value ? RenderTrigger.OnUpdate : RenderTrigger.Manual;
		}
	}

	public Display(int width = 800, int height = 600, bool isResizable = true)
		: this(new DisplayConfiguration { Width = width, Height = height, Resizable = isResizable })
	{
	}

	public Display(int width, int height, bool isResizable, bool useCudaInterop)
		: this(new DisplayConfiguration
		{
			Width = width,
			Height = height,
			Resizable = isResizable,
			UseCudaInterop = useCudaInterop
		})
	{
	}

	[OverloadResolutionPriority(1)]
	public Display(DisplayConfiguration configuration) : this(configuration, offscreen: false)
	{
	}

	private protected Display(DisplayConfiguration configuration, bool offscreen)
	{
		ArgumentNullException.ThrowIfNull(configuration);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(configuration.Width);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(configuration.Height);
		ArgumentOutOfRangeException.ThrowIfNegative(configuration.TargetFps);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(configuration.ConversionThreads);
		ArgumentNullException.ThrowIfNull(configuration.Title);
		if (!Enum.IsDefined(configuration.RenderTrigger) || !Enum.IsDefined(configuration.ScaleMode))
			throw new ArgumentException("Unknown render trigger or scale mode.", nameof(configuration));
		if (configuration.RenderTrigger == RenderTrigger.Periodic && configuration.TargetFps == 0)
			throw new ArgumentException("Periodic presentation requires a positive TargetFps.", nameof(configuration));
		if (offscreen && (configuration.UseCudaInterop == true || configuration.VSync))
			throw new ArgumentException("Offscreen displays do not support CUDA or VSync.", nameof(configuration));

		Width = configuration.Width;
		Height = configuration.Height;
		this.offscreen = offscreen;
		validateInput = configuration.ValidateInput;
		renderTrigger = configuration.RenderTrigger;
		frameInterval = configuration.TargetFps == 0 ? 0 :
			Math.Max(1, System.Diagnostics.Stopwatch.Frequency / configuration.TargetFps);
		pixels = new PixelBuffer(Width, Height, configuration.ConversionThreads);

		try
		{
			if (offscreen)
			{
				surface = SDL_CreateSurface(Width, Height, RgbaFormat);
				if (surface != null)
					renderer = SDL_CreateSoftwareRenderer(surface);
				InitializeFramebuffer(configuration);
			}
			else
			{
				glContext = InitializeWindow(configuration);
			}

			if (window != null)
			{
				windowId = SDL_GetWindowID(window);
				windows.Add(windowId, this);
			}
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	private SDL_GLContextState* InitializeWindow(DisplayConfiguration configuration)
	{
		CheckSdl(SDL_Init(SDL_InitFlags.SDL_INIT_VIDEO));
		initializedVideo = true;
		if (!SDL_IsMainThread())
			throw new InvalidOperationException("Create windowed displays on the SDL main thread.");

		var flags = configuration.Resizable ? SDL_WindowFlags.SDL_WINDOW_RESIZABLE : 0;
		if (configuration.UseCudaInterop == true)
		{
			CheckSdl(CreateWindowRenderer(configuration.Title, flags, cuda: true));
			InitializeFramebuffer(configuration);
			var context = SDL_GL_GetCurrentContext();
			return context != null ? context : throw new InvalidOperationException("SDL did not activate an OpenGL context.");
		}

		if (configuration.UseCudaInterop is null && CanTryAutomaticCuda())
		{
			var context = TryInitializeCudaWindow(configuration, flags);
			if (context != null)
				return context;
		}

		CheckSdl(CreateWindowRenderer(configuration.Title, flags, cuda: false));
		InitializeFramebuffer(configuration);
		return null;
	}

	private SDL_GLContextState* TryInitializeCudaWindow(DisplayConfiguration configuration, SDL_WindowFlags flags)
	{
		try
		{
			CheckSdl(CreateWindowRenderer(configuration.Title, flags | SDL_WindowFlags.SDL_WINDOW_HIDDEN, cuda: true));
			var context = SDL_GL_GetCurrentContext();
			if (context != null && CudaTextureCopy.HasCurrentOpenGlDevice())
			{
				InitializeFramebuffer(configuration);
				GetCudaTexture(texture);
				if (spareTexture != null)
					GetCudaTexture(spareTexture);
				CheckSdl(SDL_ShowWindow(window));
				return context;
			}
		}
		catch (InvalidOperationException)
		{
			// A renderer or texture may be unsupported even when the desktop has a CUDA device.
		}

		DestroyWindowRenderer();
		return null;
	}

	private void InitializeFramebuffer(DisplayConfiguration configuration)
	{
		if (renderer == null)
			throw new InvalidOperationException(SDL_GetError());

		if (configuration.VSync)
			CheckSdl(SDL_SetRenderVSync(renderer, 1));
		texture = CreateTexture(configuration.ScaleMode);
		if (configuration.DoubleBuffered)
			spareTexture = CreateTexture(configuration.ScaleMode);
	}

	private static bool CanTryAutomaticCuda()
	{
		string? rendererHint = SDL_GetHint("SDL_RENDER_DRIVER"u8);
		return (string.IsNullOrWhiteSpace(rendererHint) || rendererHint.Equals("opengl", StringComparison.OrdinalIgnoreCase)) &&
			CudaTextureCopy.HasCudaDevice;
	}

	private bool CreateWindowRenderer(string title, SDL_WindowFlags flags, bool cuda)
	{
		window = SDL_CreateWindow(title, Width, Height, flags | (cuda ? SDL_WindowFlags.SDL_WINDOW_OPENGL : 0));
		if (window == null)
			return false;

		renderer = cuda ? SDL_CreateRenderer(window, "opengl"u8) : SDL_CreateRenderer(window, (Utf8String)null);
		return renderer != null;
	}

	private static SDL_PixelFormat RgbaFormat => BitConverter.IsLittleEndian
		? SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888
		: SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888;

	private SDL_Texture* CreateTexture(ScaleMode scaleMode)
	{
		SDL_Texture* result = SDL_CreateTexture(renderer, RgbaFormat,
			SDL_TextureAccess.SDL_TEXTUREACCESS_STREAMING, Width, Height);
		if (result == null)
			throw new InvalidOperationException(SDL_GetError());

		try
		{
			CheckSdl(SDL_SetTextureBlendMode(result, SDL_BlendMode.SDL_BLENDMODE_BLEND));
			CheckSdl(SDL_SetTextureScaleMode(result, scaleMode == ScaleMode.Nearest
				? SDL_ScaleMode.SDL_SCALEMODE_NEAREST : SDL_ScaleMode.SDL_SCALEMODE_LINEAR));
			fixed (byte* data = pixels.Rgba)
				CheckSdl(SDL_UpdateTexture(result, null, (nint)data, pixels.Pitch));
			return result;
		}
		catch
		{
			SDL_DestroyTexture(result);
			throw;
		}
	}

	/// <summary>Draws a grayscale frame in a [Height, Width] array.</summary>
	public void DrawAsGrayscale(float[,] image) =>
		DrawAsGrayscale(GetPixels<float>(image, 1));

	/// <summary>Draws a grayscale frame from a flat, row-major array.</summary>
	public void DrawAsGrayscale(float[] image) =>
		DrawAsGrayscale(GetPixels<float>(image, 1));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsGrayscale(ReadOnlySpan<float> image)
	{
		ValidateFrameLength(image.Length, 1);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetGrayscale(image, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws a grayscale frame in a [Height, Width] array.</summary>
	public void DrawAsGrayscale(byte[,] image) =>
		DrawAsGrayscale(GetPixels<byte>(image, 1));

	/// <summary>Draws a grayscale frame from a flat, row-major array.</summary>
	public void DrawAsGrayscale(byte[] image) =>
		DrawAsGrayscale(GetPixels<byte>(image, 1));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsGrayscale(ReadOnlySpan<byte> image)
	{
		ValidateFrameLength(image.Length, 1);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetGrayscale(image, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws a grayscale frame in a [Height, Width] array.</summary>
	public void DrawAsGrayscale(int[,] image) =>
		DrawAsGrayscale(GetPixels<int>(image, 1));

	/// <summary>Draws a grayscale frame from a flat, row-major array.</summary>
	public void DrawAsGrayscale(int[] image) =>
		DrawAsGrayscale(GetPixels<int>(image, 1));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsGrayscale(ReadOnlySpan<int> image)
	{
		ValidateFrameLength(image.Length, 1);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetGrayscale(image, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws a blackandwhite frame in a [Height, Width] array.</summary>
	public void DrawAsBlackAndWhite(byte[,] image) =>
		DrawAsBlackAndWhite(GetPixels<byte>(image, 1));

	/// <summary>Draws a blackandwhite frame from a flat, row-major array.</summary>
	public void DrawAsBlackAndWhite(byte[] image) =>
		DrawAsBlackAndWhite(GetPixels<byte>(image, 1));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsBlackAndWhite(ReadOnlySpan<byte> image)
	{
		ValidateFrameLength(image.Length, 1);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetBlackAndWhite(image, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws a blackandwhite frame in a [Height, Width] array.</summary>
	public void DrawAsBlackAndWhite(int[,] image) =>
		DrawAsBlackAndWhite(GetPixels<int>(image, 1));

	/// <summary>Draws a blackandwhite frame from a flat, row-major array.</summary>
	public void DrawAsBlackAndWhite(int[] image) =>
		DrawAsBlackAndWhite(GetPixels<int>(image, 1));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsBlackAndWhite(ReadOnlySpan<int> image)
	{
		ValidateFrameLength(image.Length, 1);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetBlackAndWhite(image, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws a rgb frame in a [Height, Width, 3] array.</summary>
	public void DrawAsRgb(byte[,,] image) =>
		DrawAsRgb(GetPixels<byte>(image, 3));

	/// <summary>Draws a rgb frame from a flat, row-major array.</summary>
	public void DrawAsRgb(byte[] image) =>
		DrawAsRgb(GetPixels<byte>(image, 3));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsRgb(ReadOnlySpan<byte> image)
	{
		ValidateFrameLength(image.Length, 3);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetRgb(image);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws a rgba frame in a [Height, Width, 4] array.</summary>
	public void DrawAsRgba(byte[,,] image) =>
		DrawAsRgba(GetPixels<byte>(image, 4));

	/// <summary>Draws a rgba frame from a flat, row-major array.</summary>
	public void DrawAsRgba(byte[] image) =>
		DrawAsRgba(GetPixels<byte>(image, 4));

	/// <summary>Draws a frame from contiguous, row-major pixel data.</summary>
	public void DrawAsRgba(ReadOnlySpan<byte> image)
	{
		ValidateFrameLength(image.Length, 4);
		Upload(image, Stopwatch.GetTimestamp());
	}

	public void DrawAsHeatmap(float[] image) => DrawAsHeatmap(image, ColorMap);
	public void DrawAsHeatmap(float[,] image) => DrawAsHeatmap(image, ColorMap);
	public void DrawAsHeatmap(ReadOnlySpan<float> image) => DrawAsHeatmap(image, ColorMap);

	/// <summary>Draws normalized values from a flat, row-major array using a color map.</summary>
	public void DrawAsHeatmap(float[] image, ColorMap colorMap) =>
		DrawAsHeatmap(GetPixels<float>(image, 1), colorMap);

	/// <summary>Draws normalized values from a [Height, Width] array using a color map.</summary>
	public void DrawAsHeatmap(float[,] image, ColorMap colorMap) =>
		DrawAsHeatmap(GetPixels<float>(image, 1), colorMap);

	/// <summary>Draws normalized values from a contiguous, row-major span using a color map.</summary>
	public void DrawAsHeatmap(ReadOnlySpan<float> image, ColorMap colorMap)
	{
		ValidateFrameLength(image.Length, 1);
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetHeatmap(image, HeatmapPalettes.Get(colorMap), validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Draws indices from a flat, row-major array using a palette of up to 256 colors.</summary>
	public void DrawAsIndexed(byte[] image, ReadOnlySpan<Rgba32> palette) =>
		DrawAsIndexed(GetPixels<byte>(image, 1), palette);

	/// <summary>Draws indices from a [Height, Width] array using a palette of up to 256 colors.</summary>
	public void DrawAsIndexed(byte[,] image, ReadOnlySpan<Rgba32> palette) =>
		DrawAsIndexed(GetPixels<byte>(image, 1), palette);

	/// <summary>Draws indices from a contiguous, row-major span using a palette of up to 256 colors.</summary>
	public void DrawAsIndexed(ReadOnlySpan<byte> image, ReadOnlySpan<Rgba32> palette)
	{
		ValidateFrameLength(image.Length, 1);
		if (palette.IsEmpty || palette.Length > 256)
			throw new ArgumentException("The palette must contain between 1 and 256 colors.", nameof(palette));

		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetIndexed(image, palette, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	private ReadOnlySpan<T> GetPixels<T>(Array image, int channels) where T : unmanaged
	{
		EnsureReady();
		ArgumentNullException.ThrowIfNull(image);

		if (image.Rank == 1)
			return (T[])image;

		if (image.GetLength(0) != Height || image.GetLength(1) != Width ||
			(image.Rank == 3 && image.GetLength(2) != channels))
		{
			throw new ArgumentException("Image dimensions do not match the framebuffer and channel count.", nameof(image));
		}

		return ArrayPixels<T>(image);
	}

	private void ValidateFrameLength(int length, int channels)
	{
		EnsureReady();
		if (length != pixels.PixelCount * channels)
			throw new ArgumentException("Image length does not match the framebuffer and channel count.", "image");
	}

	private void Upload(ReadOnlySpan<byte> rgba, long updateStarted)
	{
		SDL_Texture* destination = spareTexture != null ? spareTexture : texture;
		fixed (byte* data = rgba)
			CheckSdl(SDL_UpdateTexture(destination, null, (nint)data, pixels.Pitch));
		CommitTexture(destination, updateStarted);
	}

	public void Dispose()
	{
		CheckThread();
		if (lockedPixels != 0)
			throw new InvalidOperationException("Unlock the framebuffer before disposing the display.");
		if (gpuWriting)
			throw new InvalidOperationException("Finish writing the CUDA framebuffer before disposing the display.");
		// Keep the window and context alive if CUDA cleanup needs to be retried.
		ReleaseCudaTextures();
		DisposeDisplay();
	}

	private void DisposeDisplay()
	{
		IsOpen = false;
		if (windowId != 0)
		{
			windows.Remove(windowId);
			windowId = 0;
		}

		DestroyWindowRenderer();
		if (surface != null)
		{
			SDL_DestroySurface(surface);
			surface = null;
		}
		if (initializedVideo)
		{
			SDL_QuitSubSystem(SDL_InitFlags.SDL_INIT_VIDEO);
			initializedVideo = false;
		}
		pixels.Dispose();
	}

	private void DestroyWindowRenderer()
	{
		if (spareTexture != null)
		{
			SDL_DestroyTexture(spareTexture);
			spareTexture = null;
		}
		if (texture != null)
		{
			SDL_DestroyTexture(texture);
			texture = null;
		}
		if (renderer != null)
		{
			SDL_DestroyRenderer(renderer);
			renderer = null;
		}
		if (window != null)
		{
			SDL_DestroyWindow(window);
			window = null;
		}
	}
}
