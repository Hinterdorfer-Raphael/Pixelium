using System.Numerics;
using System.Runtime.InteropServices;

namespace Pixelium.Rendering;

internal sealed class PixelBuffer : IDisposable
{
	private readonly byte[] rgba;
	private readonly GrayscaleConverter grayscale;

	internal int PixelCount { get; }
	internal int Pitch { get; }
	internal ReadOnlySpan<byte> Rgba => rgba;

	internal PixelBuffer(int width, int height, int conversionThreads)
	{
		Pitch = checked(width * 4);
		rgba = new byte[checked(Pitch * height)];
		PixelCount = rgba.Length / 4;
		grayscale = new GrayscaleConverter(Math.Min(conversionThreads, Math.Max(1, PixelCount / 65536)));
	}

	internal void SetGrayscale(ReadOnlySpan<float> image, bool validate)
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
		{
			float intensity = image[pixel];
			if (validate && !(intensity >= 0f && intensity <= 1f))
				throw new ArgumentException("Grayscale values must be between 0.0 and 1.0.", nameof(image));

			WriteGray(pixel, (byte)(intensity * 255f));
		}
	}

	internal void SetGrayscale(ReadOnlySpan<byte> image, bool validate) =>
		grayscale.Convert(image, rgba);

	internal void SetGrayscale(ReadOnlySpan<int> image, bool validate)
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
		{
			int intensity = image[pixel];
			if (validate && (uint)intensity > byte.MaxValue)
				throw new ArgumentException("Grayscale values must be between 0 and 255.", nameof(image));

			WriteGray(pixel, (byte)intensity);
		}
	}

	internal void SetBlackAndWhite<T>(ReadOnlySpan<T> image, bool validate) where T : IBinaryInteger<T>
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
		{
			T intensity = image[pixel];
			if (validate && intensity != T.Zero && intensity != T.One)
				throw new ArgumentException("Black and white values must be 0 or 1.", nameof(image));

			WriteGray(pixel, intensity == T.Zero ? (byte)0 : byte.MaxValue);
		}
	}

	internal void SetRgb(ReadOnlySpan<byte> image)
	{
		for (int pixel = 0; pixel < PixelCount; pixel++)
		{
			int source = pixel * 3;
			int destination = pixel * 4;
			rgba[destination] = image[source];
			rgba[destination + 1] = image[source + 1];
			rgba[destination + 2] = image[source + 2];
			rgba[destination + 3] = byte.MaxValue;
		}
	}

	internal void SetColorChannels<T>(ReadOnlySpan<T> image, int channels, bool blueFirst, bool validate)
		where T : unmanaged, INumberBase<T>
	{
		int red = blueFirst ? 2 : 0;
		int blue = 2 - red;
		for (int pixel = 0, source = 0; pixel < PixelCount; pixel++, source += channels)
		{
			WriteColor(pixel, new Rgba32(
				ToChannel(image[source + red], validate),
				ToChannel(image[source + 1], validate),
				ToChannel(image[source + blue], validate),
				channels == 4 ? ToChannel(image[source + 3], validate) : byte.MaxValue));
		}
	}

	internal void SetPacked(ReadOnlySpan<uint> image, bool blueFirst, bool validate)
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
			WriteColor(pixel, UnpackColor(image[pixel], blueFirst, validate));
	}

	internal static Rgba32 UnpackColor(uint value, bool blueFirst, bool validate)
	{
		if (validate && value > 0x00FFFFFFu)
			throw new ArgumentException("Packed colors must fit in 24 bits.", nameof(value));

		byte first = (byte)(value >> 16);
		byte green = (byte)(value >> 8);
		byte last = (byte)value;
		return blueFirst ? new Rgba32(last, green, first) : new Rgba32(first, green, last);
	}

	internal void Fill(Rgba32 color) => MemoryMarshal.Cast<byte, Rgba32>(rgba.AsSpan()).Fill(color);

	internal void SetHeatmap(ReadOnlySpan<int> image, ReadOnlySpan<Rgba32> palette, bool validate)
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
			WriteColor(pixel, palette[ToChannel(image[pixel], validate)]);
	}

	private static byte ToChannel<T>(T value, bool validate) where T : unmanaged, INumberBase<T>
	{
		if (typeof(T) == typeof(float))
		{
			float normalized = float.CreateTruncating(value);
			if (validate && !(normalized >= 0f && normalized <= 1f))
				throw new ArgumentException("Float channels must be between 0.0 and 1.0.", "image");

			return (byte)(normalized * 255f);
		}

		int channel = int.CreateTruncating(value);
		if (validate && (uint)channel > byte.MaxValue)
			throw new ArgumentException("Integer channels must be between 0 and 255.", "image");

		return (byte)channel;
	}

	internal void SetHeatmap(ReadOnlySpan<float> image, ReadOnlySpan<Rgba32> palette, bool validate)
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
		{
			float value = image[pixel];
			if (validate && !(value >= 0f && value <= 1f))
				throw new ArgumentException("Heatmap values must be between 0.0 and 1.0.", nameof(image));

			int index = Math.Clamp((int)(value * 255f + 0.5f), 0, 255);
			WriteColor(pixel, palette[index]);
		}
	}

	internal void SetIndexed(ReadOnlySpan<byte> image, ReadOnlySpan<Rgba32> palette, bool validate)
	{
		for (int pixel = 0; pixel < image.Length; pixel++)
		{
			byte index = image[pixel];
			if (validate && index >= palette.Length)
				throw new ArgumentException("A pixel index exceeds the palette bounds.", nameof(image));

			WriteColor(pixel, index < palette.Length ? palette[index] : default);
		}
	}

	public void Dispose() => grayscale.Dispose();

	private void WriteColor(int pixel, Rgba32 color)
	{
		int destination = pixel * 4;
		rgba[destination] = color.R;
		rgba[destination + 1] = color.G;
		rgba[destination + 2] = color.B;
		rgba[destination + 3] = color.A;
	}

	private void WriteGray(int pixel, byte intensity)
	{
		int destination = pixel * 4;
		rgba[destination] = intensity;
		rgba[destination + 1] = intensity;
		rgba[destination + 2] = intensity;
		rgba[destination + 3] = byte.MaxValue;
	}
}
