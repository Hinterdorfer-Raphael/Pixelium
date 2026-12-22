namespace Pixelium;

/// <summary>Selects a color map for normalized heatmap values.</summary>
public enum ColorMap
{
	/// <summary>The Turbo color map, using Google's polynomial approximation.</summary>
	Turbo,
	/// <summary>Viridis colors interpolated from evenly spaced samples.</summary>
	Viridis
}
