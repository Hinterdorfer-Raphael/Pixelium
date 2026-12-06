namespace Pixelium.Rendering;

internal static class HeatmapPalettes
{
	private static readonly Rgba32[] turbo = CreateTurbo();
	private static readonly Rgba32[] viridis = CreateViridis();

	internal static ReadOnlySpan<Rgba32> Get(ColorMap colorMap) => colorMap switch
	{
		ColorMap.Turbo => turbo,
		ColorMap.Viridis => viridis,
		_ => throw new ArgumentOutOfRangeException(nameof(colorMap))
	};

	// Turbo polynomial approximation, Copyright 2019 Google LLC, Apache-2.0.
	// Colormap design by Anton Mikhailov. GLSL approximation by Ruofei Du.
	// Adapted to C# and sampled into an RGBA8 lookup table. See THIRD-PARTY-NOTICES.md.
	private static Rgba32[] CreateTurbo()
	{
		var palette = new Rgba32[256];
		for (int i = 0; i < palette.Length; i++)
		{
			float x = i / 255f;
			float red = 0.13572138f + x * (4.61539260f + x * (-42.66032258f + x * (132.13108234f + x * (-152.94239396f + x * 59.28637943f))));
			float green = 0.09140261f + x * (2.19418839f + x * (4.84296658f + x * (-14.18503333f + x * (4.27729857f + x * 2.82956604f))));
			float blue = 0.10667330f + x * (12.64194608f + x * (-60.58204836f + x * (110.36276771f + x * (-89.90310912f + x * 27.34824973f))));
			palette[i] = new Rgba32(ToByte(red), ToByte(green), ToByte(blue));
		}

		return palette;
	}

	private static Rgba32[] CreateViridis()
	{
		ReadOnlySpan<Rgba32> samples =
		[
			new(68, 1, 84), new(71, 44, 122), new(59, 82, 139), new(44, 113, 142),
			new(33, 145, 140), new(40, 174, 128), new(94, 201, 98), new(173, 220, 48),
			new(253, 231, 37)
		];

		var palette = new Rgba32[256];
		for (int i = 0; i < palette.Length; i++)
		{
			float position = i * (samples.Length - 1) / 255f;
			int left = Math.Min((int)position, samples.Length - 2);
			float amount = position - left;
			Rgba32 a = samples[left];
			Rgba32 b = samples[left + 1];
			palette[i] = new Rgba32(Lerp(a.R, b.R, amount), Lerp(a.G, b.G, amount), Lerp(a.B, b.B, amount));
		}

		return palette;
	}

	private static byte Lerp(byte a, byte b, float amount) => (byte)(a + (b - a) * amount + 0.5f);

	private static byte ToByte(float value) => (byte)(Math.Clamp(value, 0f, 1f) * 255f + 0.5f);
}
