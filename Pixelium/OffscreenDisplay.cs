namespace Pixelium;

/// <summary>A software framebuffer that can render and capture frames without a window.</summary>
public sealed class OffscreenDisplay : Display
{
	public OffscreenDisplay(int width, int height)
		: this(new DisplayConfiguration { Width = width, Height = height })
	{
	}

	public OffscreenDisplay(DisplayConfiguration configuration) : base(configuration, offscreen: true)
	{
	}
}
