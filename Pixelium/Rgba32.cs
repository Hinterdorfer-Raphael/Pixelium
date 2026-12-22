namespace Pixelium;

/// <summary>An RGBA palette color with byte channels and straight alpha.</summary>
public readonly record struct Rgba32(byte R, byte G, byte B, byte A = byte.MaxValue);
