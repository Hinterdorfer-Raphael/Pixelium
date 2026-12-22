using System.Reflection;
using SDL;
using static SDL.SDL3;

namespace Pixelium.Test;

[TestFixture]
[NonParallelizable]
internal sealed unsafe class DisplayTests
{
	private Display display = null!;

	[OneTimeSetUp]
	public void InitializeSdl()
	{
		AssertSdl(SDL_SetHintWithPriority("SDL_VIDEO_DRIVER"u8, "dummy"u8, SDL_HintPriority.SDL_HINT_OVERRIDE));
		AssertSdl(SDL_SetHintWithPriority("SDL_RENDER_DRIVER"u8, "software"u8, SDL_HintPriority.SDL_HINT_OVERRIDE));
	}

	[OneTimeTearDown]
	public void ShutdownSdl()
	{
		SDL_Quit();
		SDL_ResetHint("SDL_VIDEO_DRIVER"u8);
		SDL_ResetHint("SDL_RENDER_DRIVER"u8);
	}

	[SetUp]
	public void CreateDisplay()
	{
		display = new Display(2, 2) { AutoPresent = false };
	}

	[TearDown]
	public void CloseDisplay()
	{
		display?.Dispose();
	}

	[Test]
	public void DrawsNormalizedGrayscaleFromBothLayouts()
	{
		display.DrawAsGrayscale(new float[] { 0, 0.5f, 1, 0.25f });
		AssertFrame((0, 0, 0), (127, 127, 127), (255, 255, 255), (63, 63, 63));

		display.DrawAsGrayscale(new float[,] { { 1, 0 }, { 0.25f, 0.5f } });
		AssertFrame((255, 255, 255), (0, 0, 0), (63, 63, 63), (127, 127, 127));
	}

	[Test]
	public void DrawsIntegerGrayscaleFromBothLayouts()
	{
		display.DrawAsGrayscale(new byte[] { 0, 10, 128, 255 });
		AssertFrame((0, 0, 0), (10, 10, 10), (128, 128, 128), (255, 255, 255));

		display.DrawAsGrayscale(new byte[,] { { 255, 128 }, { 10, 0 } });
		AssertFrame((255, 255, 255), (128, 128, 128), (10, 10, 10), (0, 0, 0));

		display.DrawAsGrayscale(new int[] { 255, 14, 131, 0 });
		AssertFrame((255, 255, 255), (14, 14, 14), (131, 131, 131), (0, 0, 0));

		display.DrawAsGrayscale(new int[,] { { 0, 131 }, { 14, 255 } });
		AssertFrame((0, 0, 0), (131, 131, 131), (14, 14, 14), (255, 255, 255));
	}

	[Test]
	public void DrawsBinaryPixelsFromBothLayouts()
	{
		var black = (0, 0, 0);
		var white = (255, 255, 255);

		display.DrawAsBlackAndWhite(new byte[] { 0, 1, 1, 0 });
		AssertFrame(black, white, white, black);

		display.DrawAsBlackAndWhite(new byte[,] { { 1, 0 }, { 0, 1 } });
		AssertFrame(white, black, black, white);

		display.DrawAsBlackAndWhite(new int[] { 1, 0, 1, 0 });
		AssertFrame(white, black, white, black);

		display.DrawAsBlackAndWhite(new int[,] { { 0, 1 }, { 0, 1 } });
		AssertFrame(black, white, black, white);
	}

	[Test]
	public void DrawsRgbFromBothLayoutsInChannelOrder()
	{
		display.DrawAsRgb(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 1, 2, 3 });
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (1, 2, 3));

		display.DrawAsRgb(new byte[,,] { { { 1, 2, 3 }, { 0, 0, 255 } }, { { 0, 255, 0 }, { 255, 0, 0 } } });
		AssertFrame((1, 2, 3), (0, 0, 255), (0, 255, 0), (255, 0, 0));
	}

	[Test]
	public void BlendsRgbaFromBothLayoutsOverBlack()
	{
		display.DrawAsRgba(new byte[] { 255, 0, 0, 0, 0, 255, 0, 128, 0, 0, 255, 255, 1, 2, 3, 255 });
		AssertFrame((0, 0, 0), (0, 128, 0), (0, 0, 255), (1, 2, 3));

		display.DrawAsRgba(new byte[,,] { { { 1, 2, 3, 255 }, { 0, 0, 255, 255 } }, { { 0, 255, 0, 128 }, { 255, 0, 0, 0 } } });
		AssertFrame((1, 2, 3), (0, 0, 255), (0, 128, 0), (0, 0, 0));

		display.DrawAsRgb(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 1, 2, 3 });
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (1, 2, 3));
	}

	[Test]
	public void DrawsFramebufferSpansAndValidatesTheirLengths()
	{
		ReadOnlySpan<float> gray = stackalloc float[] { 0, 0.5f, 1, 0 };
		display.DrawAsGrayscale(gray);
		AssertFrame((0, 0, 0), (127, 127, 127), (255, 255, 255), (0, 0, 0));

		ReadOnlySpan<byte> binary = stackalloc byte[] { 1, 0, 0, 1 };
		display.DrawAsBlackAndWhite(binary);
		AssertFrame((255, 255, 255), (0, 0, 0), (0, 0, 0), (255, 255, 255));

		ReadOnlySpan<byte> rgb = stackalloc byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 1, 2, 3 };
		display.DrawAsRgb(rgb);
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (1, 2, 3));

		ReadOnlySpan<byte> rgba = stackalloc byte[] { 255, 0, 0, 255, 0, 255, 0, 0, 0, 0, 255, 255, 1, 2, 3, 255 };
		display.DrawAsRgba(rgba);
		AssertFrame((255, 0, 0), (0, 0, 0), (0, 0, 255), (1, 2, 3));

		Assert.Throws<ArgumentException>(() => display.DrawAsRgba(new byte[15].AsSpan()));
	}

	[Test]
	public void DrawsTurboHeatmapFromArraysAndSpans()
	{
		var low = (35, 23, 27);
		var quarter = (38, 189, 224);
		var middle = (152, 250, 79);
		var high = (144, 13, 0);

		display.DrawAsHeatmap(new float[] { 0, 0.25f, 0.5f, 1 }, ColorMap.Turbo);
		AssertFrame(low, quarter, middle, high);

		display.DrawAsHeatmap(new float[,] { { 1, 0.5f }, { 0.25f, 0 } }, ColorMap.Turbo);
		AssertFrame(high, middle, quarter, low);

		ReadOnlySpan<float> values = stackalloc float[] { 0.5f, 1, 0, 0.25f };
		display.DrawAsHeatmap(values, ColorMap.Turbo);
		AssertFrame(middle, high, low, quarter);

		Assert.Throws<ArgumentException>(() => display.DrawAsHeatmap(new float[] { 0, 0, 0, float.NaN }, ColorMap.Turbo));
		Assert.Throws<ArgumentOutOfRangeException>(() => display.DrawAsHeatmap(new float[4], (ColorMap)99));
		AssertFrame(middle, high, low, quarter);
	}

	[Test]
	public void MapsIndicesToPaletteColorsAndBlendsAlpha()
	{
		Rgba32[] palette = [new(255, 0, 0), new(0, 255, 0, 128), new(0, 0, 255)];
		var red = (255, 0, 0);
		var green = (0, 128, 0);
		var blue = (0, 0, 255);

		display.DrawAsIndexed(new byte[] { 0, 1, 2, 0 }, palette);
		AssertFrame(red, green, blue, red);

		display.DrawAsIndexed(new byte[,] { { 2, 1 }, { 0, 2 } }, palette);
		AssertFrame(blue, green, red, blue);

		ReadOnlySpan<byte> indices = stackalloc byte[] { 1, 2, 0, 1 };
		display.DrawAsIndexed(indices, palette);
		AssertFrame(green, blue, red, green);

		Assert.Throws<ArgumentException>(() => display.DrawAsIndexed(new byte[] { 0, 1, 2, 3 }, palette));
		Assert.Throws<ArgumentException>(() => display.DrawAsIndexed(new byte[4], []));
		Assert.Throws<ArgumentException>(() => display.DrawAsIndexed(new byte[4], new Rgba32[257]));
		AssertFrame(green, blue, red, green);
	}

	[Test]
	public void InfersGrayscaleAndRgbFromRuntimeArrayShapes()
	{
		Array grayscale = new float[,] { { 0, 0.5f }, { 1, 0.25f } };
		display.Draw(grayscale);
		AssertFrame((0, 0, 0), (127, 127, 127), (255, 255, 255), (63, 63, 63));

		Array rgb = new byte[,,]
		{
			{ { 255, 0, 0 }, { 0, 255, 0 } },
			{ { 0, 0, 255 }, { 255, 255, 255 } }
		};
		display.Draw(rgb);
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255));

		Array flat = new byte[] { 255, 0, 0, 128, 0, 255, 0, 255, 0, 0, 255, 255, 255, 255, 255, 0 };
		display.Draw(flat, width: 2, height: 2);
		AssertFrame((128, 0, 0), (0, 255, 0), (0, 0, 255), (0, 0, 0));
	}

	[Test]
	public void DrawsHeatmapsFromAllSupportedChannelTypes()
	{
		Array[] inputs =
		[
			new float[,] { { 0, 64f / 255 }, { 128f / 255, 1 } },
			new byte[,] { { 0, 64 }, { 128, 255 } },
			new int[] { 0, 64, 128, 255 }
		];
		foreach (Array input in inputs)
		{
			display.Draw(input, PixelArrayFormat.Heatmap);
			AssertFrame((35, 23, 27), (38, 189, 224), (152, 250, 79), (144, 13, 0));
		}
	}

	[Test]
	public void ConvertsFloatBgrAndIntegerBgraChannels()
	{
		float[] bgr = [0, 0, 1, 0, 1, 0, 1, 0, 0, 0.5f, 0, 1];
		display.Draw(bgr, PixelArrayFormat.Bgr);
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 0, 127));

		Array bgra = new int[,,]
		{
			{ { 0, 0, 255, 128 }, { 0, 255, 0, 255 } },
			{ { 255, 0, 0, 255 }, { 255, 255, 255, 0 } }
		};
		display.Draw(bgra, PixelArrayFormat.Bgra);
		AssertFrame((128, 0, 0), (0, 255, 0), (0, 0, 255), (0, 0, 0));
	}

	[Test]
	public void DrawsPackedAndStructColorsAndFillsWithOneColor()
	{
		display.Draw(new uint[,] { { 0xFF0000, 0x00FF00 }, { 0x0000FF, 0xFFFFFF } });
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255));

		display.Draw(new[] { 0x0000FF, 0x00FF00, 0xFF0000, 0xFFFFFF }, PixelArrayFormat.PackedBgr);
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255));

		display.Draw(new Rgba32[,] { { new(255, 0, 0, 128), new(0, 255, 0) }, { new(0, 0, 255), default } });
		AssertFrame((128, 0, 0), (0, 255, 0), (0, 0, 255), (0, 0, 0));

		display.Draw(0x0000FFu, PixelArrayFormat.PackedBgr);
		AssertFrame((255, 0, 0), (255, 0, 0), (255, 0, 0), (255, 0, 0));

		display.Draw(new Rgba32(0, 255, 0, 128));
		AssertFrame((0, 128, 0), (0, 128, 0), (0, 128, 0), (0, 128, 0));
	}

	[Test]
	public void RejectsInvalidDynamicArraysWithoutReplacingTheFrame()
	{
		display.Draw(new Rgba32(10, 20, 30));

		Assert.Throws<ArgumentException>(() => display.Draw(new byte[4], width: 4, height: 1));
		Assert.Throws<ArgumentException>(() => display.Draw(new byte[1, 4]));
		Assert.Throws<ArgumentException>(() => display.Draw(new byte[2, 2, 2, 2]));
		Assert.Throws<ArgumentException>(() => display.Draw(new byte[2, 2, 4], PixelArrayFormat.Bgr));
		Assert.Throws<ArgumentException>(() => display.Draw(new byte[][] { [0, 0], [0, 0] }));
		Assert.Throws<ArgumentException>(() => display.Draw(new double[4]));
		Assert.Throws<ArgumentException>(() => display.Draw(new float[4], PixelArrayFormat.PackedRgb));
		Assert.Throws<ArgumentException>(() => display.Draw(new int[,] { { 0, 1 }, { 2, 256 } }, PixelArrayFormat.Heatmap));
		Assert.Throws<ArgumentException>(() => display.Draw(new float[,,]
		{
			{ { 0, 0, 0 }, { 0, 0, 0 } }, { { 0, 0, 0 }, { 0, float.NaN, 0 } }
		}));
		Assert.Throws<ArgumentException>(() => display.Draw(new uint[] { 0, 0, 0, 0x1000000 }));
		Assert.Throws<ArgumentOutOfRangeException>(() => display.Draw(new byte[4], (PixelArrayFormat)99));

		AssertFrame((10, 20, 30), (10, 20, 30), (10, 20, 30), (10, 20, 30));
	}

	[Test]
	public void RejectsWrongLengthsDimensionsAndChannelCounts()
	{
		Assert.Throws<ArgumentException>(() => display.DrawAsGrayscale(new float[3]));
		Assert.Throws<ArgumentException>(() => display.DrawAsGrayscale(new byte[1, 4]));
		Assert.Throws<ArgumentException>(() => display.DrawAsBlackAndWhite(new int[2, 1]));
		Assert.Throws<ArgumentException>(() => display.DrawAsRgb(new byte[2, 2, 4]));
		Assert.Throws<ArgumentException>(() => display.DrawAsRgba(new byte[2, 2, 3]));
		Assert.Throws<ArgumentException>(() => display.DrawAsRgba(new byte[17]));
		Assert.Throws<ArgumentNullException>(() => display.DrawAsRgb((byte[])null!));
		Assert.Throws<ArgumentNullException>(() => display.DrawAsRgba((byte[,,])null!));
	}

	[TestCase(float.NaN)]
	[TestCase(float.PositiveInfinity)]
	[TestCase(-0.1f)]
	[TestCase(1.1f)]
	public void RejectsInvalidNormalizedValuesWithoutReplacingFrame(float invalid)
	{
		display.DrawAsGrayscale(new byte[] { 1, 2, 3, 4 });
		Assert.Throws<ArgumentException>(() => display.DrawAsGrayscale(new float[] { 1, 1, 1, invalid }));
		AssertFrame((1, 1, 1), (2, 2, 2), (3, 3, 3), (4, 4, 4));
	}

	[Test]
	public void RejectsOutOfRangeIntegerValues()
	{
		Assert.Throws<ArgumentException>(() => display.DrawAsGrayscale(new int[] { 0, 255, 0, 256 }));
		Assert.Throws<ArgumentException>(() => display.DrawAsGrayscale(new int[,] { { 0, 255 }, { 0, -1 } }));
		Assert.Throws<ArgumentException>(() => display.DrawAsBlackAndWhite(new byte[] { 0, 1, 0, 255 }));
		Assert.Throws<ArgumentException>(() => display.DrawAsBlackAndWhite(new int[,] { { 0, 1 }, { 0, -1 } }));
	}

	[Test]
	public void SupportsManualAndAutomaticPresentation()
	{
		display.DrawAsGrayscale(new byte[4]);
		Assert.DoesNotThrow(display.Present);

		display.AutoPresent = true;
		Assert.DoesNotThrow(() => display.DrawAsRgba(new byte[16]));
	}

	[Test]
	public void AutomaticCudaSelectionHonorsTheSoftwareRendererHint()
	{
		Assert.That(display.IsCudaInteropEnabled, Is.False);
		display.Draw(new Rgba32(12, 24, 48));
		AssertFrame((12, 24, 48), (12, 24, 48), (12, 24, 48), (12, 24, 48));
	}

	[Test]
	public void OffscreenDisplayAllowsAutomaticSelectionAndRejectsForcedCuda()
	{
		using var offscreen = new OffscreenDisplay(2, 2);
		Assert.That(offscreen.IsCudaInteropEnabled, Is.False);
		Assert.Throws<ArgumentException>(() => new OffscreenDisplay(new() { UseCudaInterop = true }));
	}

	[Test]
	public void RequiresCudaInteropDisplayForCudaDrawing()
	{
		Assert.Throws<InvalidOperationException>(() => display.DrawCudaRgba(default));
		Assert.Throws<InvalidOperationException>(() => display.DrawCudaRgba(null!, 1, 8));
		Assert.Throws<InvalidOperationException>(() => display.WriteCudaFramebuffer(null!, _ => { }));

		display.Dispose();

		Assert.Throws<ObjectDisposedException>(() => display.DrawCudaRgba(default));
		Assert.Throws<ObjectDisposedException>(() => display.DrawCudaRgba(null!, 1, 8));
		Assert.Throws<ObjectDisposedException>(() => display.WriteCudaFramebuffer(null!, _ => { }));
	}

	[Test]
	public void RejectsDrawingAndPresentingAfterDisposal()
	{
		display.Dispose();
		Assert.Throws<ObjectDisposedException>(() => display.DrawAsGrayscale(new float[4]));
		Assert.Throws<ObjectDisposedException>(() => display.DrawAsBlackAndWhite(new int[2, 2]));
		Assert.Throws<ObjectDisposedException>(() => display.DrawAsRgb(new byte[12]));
		Assert.Throws<ObjectDisposedException>(() => display.DrawAsRgba(new byte[2, 2, 4]));
		Assert.Throws<ObjectDisposedException>(display.Present);
	}

	[Test]
	public void ReportsFrameTimingsAndClearsUpdateTimeAfterPresenting()
	{
		Assert.That(display.LastFrameTimings, Is.EqualTo(default(FrameTimings)));

		using (var frame = display.LockFramebuffer())
		{
			frame.Pixels.Clear();
			Thread.Sleep(10);
		}
		Assert.That(display.LastFrameTimings, Is.EqualTo(default(FrameTimings)));

		display.Present();

		var first = display.LastFrameTimings;
		Assert.That(first.FrameInterval, Is.EqualTo(TimeSpan.Zero));
		Assert.That(first.FrameUpdateTime, Is.GreaterThanOrEqualTo(TimeSpan.FromMilliseconds(1)));
		Assert.That(first.PresentationTime, Is.GreaterThanOrEqualTo(TimeSpan.Zero));

		display.Present();

		var second = display.LastFrameTimings;
		Assert.That(second.FrameUpdateTime, Is.EqualTo(TimeSpan.Zero));
		Assert.That(second.FrameInterval, Is.GreaterThan(TimeSpan.Zero));
		Assert.That(second.FrameInterval.TotalSeconds,
			Is.EqualTo(1 / display.Statistics.Fps).Within(TimeSpan.FromTicks(1).TotalSeconds));
	}

	[Test]
	public void ConfiguresManualAndPeriodicPresentation()
	{
		using var manual = new Display(new()
		{
			Width = 2,
			Height = 2,
			Title = "Manual",
			RenderTrigger = RenderTrigger.Manual,
			ScaleMode = ScaleMode.Linear,
			ValidateInput = false
		});
		manual.DrawAsGrayscale(new int[] { 0, 1, 2, 256 });
		manual.PollEvents();
		Assert.That(manual.Statistics.FramesPresented, Is.Zero);
		manual.Present();
		Assert.That(manual.Statistics.FramesPresented, Is.EqualTo(1));

		using var periodic = new OffscreenDisplay(new()
		{
			Width = 2,
			Height = 2,
			RenderTrigger = RenderTrigger.Periodic,
			TargetFps = 10
		});
		periodic.DrawAsRgba(new byte[16]);
		Assert.That(periodic.Statistics.FramesPresented, Is.Zero);
		periodic.PollEvents();
		Assert.That(periodic.Statistics.FramesPresented, Is.EqualTo(1));
		periodic.DrawAsRgba(new byte[16]);
		Assert.That(SpinWait.SpinUntil(() =>
		{
			periodic.PollEvents();
			return periodic.Statistics.FramesPresented == 2;
		}, TimeSpan.FromSeconds(2)), Is.True);
		Assert.That(periodic.Statistics.Fps, Is.InRange(0.01, 10.1));
	}

	[Test]
	public void PresentsNestedBatchesOnceAndSupportsDoubleBufferedRegionUpdates()
	{
		display.Dispose();
		display = new Display(new()
		{
			Width = 2,
			Height = 2,
			RenderTrigger = RenderTrigger.Batched,
			DoubleBuffered = true
		});

		using (display.BeginBatch())
		{
			display.DrawAsGrayscale(new byte[] { 10, 20, 30, 40 });
			using (display.BeginBatch())
				display.DrawRegion(1, 0, 1, 1, new byte[] { 255, 0, 0, 255 });

			Assert.That(display.Statistics.FramesPresented, Is.Zero);
		}
		Assert.That(display.Statistics.FramesPresented, Is.EqualTo(1));
		AssertFrame((10, 10, 10), (255, 0, 0), (30, 30, 30), (40, 40, 40));
	}

	[Test]
	public void RejectsDisposalUntilFramebufferIsUnlocked()
	{
		using (var frame = display.LockFramebuffer())
		{
			Assert.Throws<InvalidOperationException>(display.Dispose);
			frame.Pixels.Clear();
		}

		display.Present();
		display.Dispose();
		Assert.Throws<ObjectDisposedException>(display.Present);
	}

	[Test]
	public void UnlocksFramebufferAndPresentsOnce()
	{
		display.AutoPresent = true;
		using (var frame = display.LockFramebuffer())
		{
			byte[] row = [255, 0, 0, 255, 0, 255, 0, 255];
			row.CopyTo(frame.GetRow(0));
			frame.GetRow(1).Clear();
			Assert.Throws<InvalidOperationException>(display.Present);
			Assert.That(display.Statistics.FramesPresented, Is.Zero);
		}

		Assert.That(display.Statistics.FramesPresented, Is.EqualTo(1));
		AssertFrame((255, 0, 0), (0, 255, 0), (0, 0, 0), (0, 0, 0));
	}

	[Test]
	public void RoutesEventsToTheOwningWindowAndMapsMouseCoordinates()
	{
		using var other = new Display(4, 4);
		var otherWindow = (SDL_Window*)GetNativePointer(other, "window");
		var id = SDL_GetWindowID(otherWindow);
		AssertSdl(SDL_SetWindowSize(otherWindow, 8, 8));

		Key receivedKey = Key.Unknown;
		MouseInput receivedClick = default;
		WindowSize receivedResize = default;
		other.OnKeyDown += key => receivedKey = key;
		other.OnMouseDown += mouse => receivedClick = mouse;
		other.OnResize += size => receivedResize = size;
		display.OnKeyDown += _ => Assert.Fail("Keyboard event routed to the wrong display.");

		SDL_Event key = default;
		key.type = (uint)SDL_EventType.SDL_EVENT_KEY_DOWN;
		key.key.windowID = id;
		key.key.scancode = SDL_Scancode.SDL_SCANCODE_SPACE;
		AssertSdl(SDL_PushEvent(&key));

		SDL_Event mouse = default;
		mouse.type = (uint)SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN;
		mouse.button.windowID = id;
		mouse.button.button = (byte)MouseButton.Left;
		mouse.button.x = 2;
		mouse.button.y = 6;
		AssertSdl(SDL_PushEvent(&mouse));

		SDL_Event resize = default;
		resize.type = (uint)SDL_EventType.SDL_EVENT_WINDOW_RESIZED;
		resize.window.windowID = id;
		resize.window.data1 = 8;
		resize.window.data2 = 8;
		AssertSdl(SDL_PushEvent(&resize));

		display.PollEvents();
		Assert.That(receivedKey, Is.EqualTo(Key.Space));
		Assert.That(receivedClick, Is.EqualTo(new MouseInput(1, 3, MouseButton.Left)));
		Assert.That(receivedResize, Is.EqualTo(new WindowSize(8, 8)));

		SDL_Event close = default;
		close.type = (uint)SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED;
		close.window.windowID = id;
		AssertSdl(SDL_PushEvent(&close));
		display.PollEvents();
		Assert.That(other.IsOpen, Is.False);
		Assert.That(display.IsOpen, Is.True);
	}

	[Test]
	public void CapturesAnOffscreenScreenshotAndRecordsPresentedFrames()
	{
		using var offscreen = new OffscreenDisplay(new()
		{
			Width = 2, Height = 1, RenderTrigger = RenderTrigger.Manual
		});
		string directory = Directory.CreateTempSubdirectory("pixelium-").FullName;
		try
		{
			offscreen.DrawAsRgba(new byte[] { 255, 0, 0, 255, 0, 255, 0, 255 });
			string screenshot = Path.Combine(directory, "frame.png");
			offscreen.SaveScreenshot(screenshot);
			SDL_Surface* captured = SDL_LoadPNG(screenshot);
			AssertSdl(captured != null);
			try
			{
				byte red, green, blue, alpha;
				AssertSdl(SDL_ReadSurfacePixel(captured, 1, 0, &red, &green, &blue, &alpha));
				Assert.That((red, green, blue), Is.EqualTo(((byte)0, (byte)255, (byte)0)));
			}
			finally
			{
				SDL_DestroySurface(captured);
			}

			string recording = Path.Combine(directory, "recording");
			offscreen.StartRecording(recording);
			offscreen.Present();
			offscreen.Present();
			offscreen.StopRecording();
			offscreen.Present();
			Assert.That(Directory.GetFiles(recording).Select(Path.GetFileName),
				Is.EquivalentTo(new[] { "frame-00000000.png", "frame-00000001.png" }));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[Test]
	public void ConvertsGrayscaleWithSimdWorkersAndScalarTail()
	{
		const int width = 513;
		const int height = 257;
		using var offscreen = new OffscreenDisplay(new()
		{
			Width = width, Height = height, ConversionThreads = 2, RenderTrigger = RenderTrigger.Manual
		});
		byte[] values = new byte[width * height];
		new Random(42).NextBytes(values);
		offscreen.DrawAsGrayscale(values);

		var renderer = (SDL_Renderer*)GetNativePointer(offscreen, "renderer");
		var texture = (SDL_Texture*)GetNativePointer(offscreen, "texture");
		AssertSdl(SDL_RenderTexture(renderer, texture, null, null));
		SDL_Surface* capture = SDL_RenderReadPixels(renderer, null);
		AssertSdl(capture != null);
		try
		{
			foreach (int i in new[] { 0, 15, 16, values.Length / 2 - 1, values.Length / 2, values.Length - 1 })
			{
				byte red, green, blue, alpha;
				AssertSdl(SDL_ReadSurfacePixel(capture, i % width, i / width, &red, &green, &blue, &alpha));
				Assert.That((red, green, blue, alpha), Is.EqualTo((values[i], values[i], values[i], (byte)255)), $"Pixel {i}");
			}
		}
		finally
		{
			SDL_DestroySurface(capture);
		}
	}

	private void AssertFrame(params (int Red, int Green, int Blue)[] expected)
	{
		// Read SDL's backbuffer before presenting, while its contents are defined.
		var renderer = (SDL_Renderer*)GetNativePointer("renderer");
		var texture = (SDL_Texture*)GetNativePointer("texture");
		AssertSdl(SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255));
		AssertSdl(SDL_RenderClear(renderer));
		AssertSdl(SDL_RenderTexture(renderer, texture, null, null));

		SDL_Surface* surface = SDL_RenderReadPixels(renderer, null);
		AssertSdl(surface != null);
		try
		{
			for (int pixel = 0; pixel < expected.Length; pixel++)
			{
				int x = pixel % display.Width;
				int y = pixel / display.Width;
				byte red, green, blue, alpha;
				AssertSdl(SDL_ReadSurfacePixel(surface, x, y, &red, &green, &blue, &alpha));
				Assert.That(((int)red, (int)green, (int)blue), Is.EqualTo(expected[pixel]), $"Pixel ({x}, {y})");
			}
		}
		finally
		{
			SDL_DestroySurface(surface);
		}
	}

	private static void AssertSdl(bool succeeded)
	{
		if (!succeeded)
			Assert.Fail((string?)SDL_GetError() ?? "SDL call failed.");
	}

	private void* GetNativePointer(string fieldName) => GetNativePointer(display, fieldName);

	private static void* GetNativePointer(Display display, string fieldName)
	{
		var field = typeof(Display).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		return Pointer.Unbox(field!.GetValue(display)!);
	}
}
