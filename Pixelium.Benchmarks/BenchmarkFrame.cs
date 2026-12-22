using Pixelium;
using SDL;
using static SDL.SDL3;

internal sealed class BenchmarkFrame
{
	private byte[]? rgba;
	private float[]? normalized;

	internal byte[] Gray { get; }
	internal float[] Normalized => normalized ??= Array.ConvertAll(Gray, gray => gray / 255f);
	internal byte[] Rgba => rgba ??= CreateRgba();

	internal BenchmarkFrame(int width, int height)
	{
		Gray = new byte[width * height];
		new Random(42).NextBytes(Gray);
	}

	private byte[] CreateRgba()
	{
		var output = new byte[Gray.Length * 4];
		for (int i = 0; i < Gray.Length; i++)
		{
			byte gray = Gray[i];
			output[i * 4] = output[i * 4 + 1] = output[i * 4 + 2] = gray;
			output[i * 4 + 3] = 255;
		}
		return output;
	}

	internal static unsafe void Validate(Display display, byte[] expected)
	{
		string directory = Directory.CreateTempSubdirectory("pixelium-benchmark-").FullName;
		try
		{
			string path = Path.Combine(directory, "frame.png");
			display.SaveScreenshot(path);
			SDL_Surface* surface = SDL_LoadPNG(path);
			RawSdlDisplay.Check(surface != null);
			try
			{
				Validate(surface, expected, display.Width, display.Height);
			}
			finally
			{
				SDL_DestroySurface(surface);
			}
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	internal static unsafe void Validate(SDL_Surface* actual, byte[] expected, int width, int height)
	{
		if (actual->w != width || actual->h != height)
			throw new InvalidOperationException($"Expected a {width}×{height} frame but captured {actual->w}×{actual->h}.");

		SDL_Surface* rgba = SDL_ConvertSurface(actual, RawSdlDisplay.RgbaFormat);
		RawSdlDisplay.Check(rgba != null);
		try
		{
			int pitch = width * 4;
			for (int y = 0; y < height; y++)
			{
				var row = new ReadOnlySpan<byte>((byte*)rgba->pixels + y * rgba->pitch, pitch);
				var reference = expected.AsSpan(y * pitch, pitch);
				for (int i = 0; i < pitch; i += 4)
				{
					// SDL backends can differ in the alpha channel they report for the backbuffer.
					if (!row.Slice(i, 3).SequenceEqual(reference.Slice(i, 3)))
						throw new InvalidOperationException($"Incorrect RGB output at ({i / 4}, {y}).");
				}
			}
		}
		finally
		{
			SDL_DestroySurface(rgba);
		}
	}
}
