using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Pixelium.Rendering;

namespace Pixelium;

public unsafe partial class Display
{
	/// <summary>Draws a flat or rectangular array using its runtime element type and the selected format.</summary>
	public void Draw(Array image, PixelArrayFormat format = PixelArrayFormat.Auto)
	{
		EnsureReady();
		ArgumentNullException.ThrowIfNull(image);

		Type? elementType = image.GetType().GetElementType();
		if (format == PixelArrayFormat.Auto)
		{
			format = elementType == typeof(Rgba32) ? PixelArrayFormat.Rgba
				: elementType == typeof(uint) ? PixelArrayFormat.PackedRgb
				: InferArrayFormat(image);
		}

		int channels = format switch
		{
			PixelArrayFormat.Rgb or PixelArrayFormat.Bgr => 3,
			PixelArrayFormat.Rgba when elementType == typeof(Rgba32) => 1,
			PixelArrayFormat.Rgba or PixelArrayFormat.Bgra => 4,
			PixelArrayFormat.Grayscale or PixelArrayFormat.Heatmap or
				PixelArrayFormat.PackedRgb or PixelArrayFormat.PackedBgr => 1,
			_ => throw new ArgumentOutOfRangeException(nameof(format))
		};
		ValidateArrayShape(image, channels);

		if (elementType == typeof(byte))
			DrawByteArray(ArrayPixels<byte>(image), format, channels);
		else if (elementType == typeof(int))
			DrawIntArray(ArrayPixels<int>(image), format, channels);
		else if (elementType == typeof(float))
			DrawFloatArray(ArrayPixels<float>(image), format, channels);
		else if (elementType == typeof(uint) && IsPacked(format))
			DrawPacked(ArrayPixels<uint>(image), format);
		else if (elementType == typeof(Rgba32) && format == PixelArrayFormat.Rgba)
			DrawAsRgba(MemoryMarshal.AsBytes(ArrayPixels<Rgba32>(image)));
		else
			throw UnsupportedArray();
	}

	/// <summary>Draws an array with explicit dimensions. They must match the display.</summary>
	public void Draw(Array image, int width, int height, PixelArrayFormat format = PixelArrayFormat.Auto)
	{
		EnsureReady();
		if (width != Width || height != Height)
			throw new ArgumentException("Image dimensions must match the framebuffer.");

		Draw(image, format);
	}

	/// <summary>Fills the framebuffer with one straight-alpha color.</summary>
	public void Draw(Rgba32 color)
	{
		EnsureReady();
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.Fill(color);
		Upload(pixels.Rgba, updateStarted);
	}

	/// <summary>Fills the framebuffer with one 24-bit RGB or BGR value.</summary>
	public void Draw(uint color, PixelArrayFormat format = PixelArrayFormat.PackedRgb)
	{
		EnsureReady();
		if (!IsPacked(format))
			throw new ArgumentOutOfRangeException(nameof(format));

		Draw(PixelBuffer.UnpackColor(color, format == PixelArrayFormat.PackedBgr, validateInput));
	}

	private PixelArrayFormat InferArrayFormat(Array image)
	{
		if (image.Rank == 1)
		{
			if (image.Length == pixels.PixelCount * 3)
				return PixelArrayFormat.Rgb;
			if (image.Length == pixels.PixelCount * 4)
				return PixelArrayFormat.Rgba;
		}

		return image.Rank == 3 ? image.GetLength(2) switch
		{
			3 => PixelArrayFormat.Rgb,
			4 => PixelArrayFormat.Rgba,
			_ => PixelArrayFormat.Grayscale
		} : PixelArrayFormat.Grayscale;
	}

	private void ValidateArrayShape(Array image, int channels)
	{
		bool shapeMatches = image.Rank switch
		{
			1 => true,
			2 => channels == 1 && image.GetLength(0) == Height && image.GetLength(1) == Width,
			3 => image.GetLength(0) == Height && image.GetLength(1) == Width &&
				image.GetLength(2) == channels,
			_ => false
		};
		if (!shapeMatches || image.Length != pixels.PixelCount * channels)
			throw new ArgumentException("Image dimensions do not match the framebuffer and channel count.", nameof(image));
	}

	private static ReadOnlySpan<T> ArrayPixels<T>(Array image) where T : unmanaged =>
		MemoryMarshal.CreateReadOnlySpan(
			ref Unsafe.As<byte, T>(ref MemoryMarshal.GetArrayDataReference(image)), image.Length);

	private void DrawByteArray(ReadOnlySpan<byte> image, PixelArrayFormat format, int channels)
	{
		switch (format)
		{
			case PixelArrayFormat.Grayscale:
				DrawAsGrayscale(image);
				break;
			case PixelArrayFormat.Heatmap:
				DrawAsIndexed(image, HeatmapPalettes.Get(ColorMap));
				break;
			case PixelArrayFormat.Rgb:
				DrawAsRgb(image);
				break;
			case PixelArrayFormat.Rgba:
				DrawAsRgba(image);
				break;
			default:
				DrawColorChannels(image, format, channels);
				break;
		}
	}

	private void DrawIntArray(ReadOnlySpan<int> image, PixelArrayFormat format, int channels)
	{
		switch (format)
		{
			case PixelArrayFormat.Grayscale:
				DrawAsGrayscale(image);
				break;
			case PixelArrayFormat.Heatmap:
				long updateStarted = Stopwatch.GetTimestamp();
				pixels.SetHeatmap(image, HeatmapPalettes.Get(ColorMap), validateInput);
				Upload(pixels.Rgba, updateStarted);
				break;
			case PixelArrayFormat.PackedRgb:
			case PixelArrayFormat.PackedBgr:
				DrawPacked(MemoryMarshal.Cast<int, uint>(image), format);
				break;
			default:
				DrawColorChannels(image, format, channels);
				break;
		}
	}

	private void DrawFloatArray(ReadOnlySpan<float> image, PixelArrayFormat format, int channels)
	{
		switch (format)
		{
			case PixelArrayFormat.Grayscale:
				DrawAsGrayscale(image);
				break;
			case PixelArrayFormat.Heatmap:
				DrawAsHeatmap(image);
				break;
			default:
				DrawColorChannels(image, format, channels);
				break;
		}
	}

	private void DrawColorChannels<T>(ReadOnlySpan<T> image, PixelArrayFormat format, int channels)
		where T : unmanaged, INumberBase<T>
	{
		if (channels == 1)
			throw UnsupportedArray();

		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetColorChannels(image, channels, format is PixelArrayFormat.Bgr or PixelArrayFormat.Bgra, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	private void DrawPacked(ReadOnlySpan<uint> image, PixelArrayFormat format)
	{
		long updateStarted = Stopwatch.GetTimestamp();
		pixels.SetPacked(image, format == PixelArrayFormat.PackedBgr, validateInput);
		Upload(pixels.Rgba, updateStarted);
	}

	private static bool IsPacked(PixelArrayFormat format) =>
		format is PixelArrayFormat.PackedRgb or PixelArrayFormat.PackedBgr;

	private static ArgumentException UnsupportedArray() =>
		new("The array element type is unsupported for the selected pixel format.", "image");
}
