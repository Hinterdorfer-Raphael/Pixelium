namespace Pixelium;

public sealed class DisplayConfiguration
{
	public int Width { get; init; } = 800;
	public int Height { get; init; } = 600;
	public string Title { get; init; } = "Pixelium";
	public bool Resizable { get; init; } = true;
	public bool VSync { get; init; }
	public int TargetFps { get; init; }
	public RenderTrigger RenderTrigger { get; init; } = RenderTrigger.OnUpdate;
	public ScaleMode ScaleMode { get; init; } = ScaleMode.Nearest;
	public bool ValidateInput { get; init; } = true;
	public bool DoubleBuffered { get; init; }
	public int ConversionThreads { get; init; } = 1;
	/// <summary>Automatically select CUDA interop when null, force OpenGL when true, or use SDL's normal renderer selection when false.</summary>
	public bool? UseCudaInterop { get; init; }
}

public enum RenderTrigger
{
	OnUpdate,
	Manual,
	Periodic,
	Batched
}

public enum ScaleMode
{
	Nearest,
	Linear
}

public readonly record struct PresentationStatistics(long FramesPresented, double Fps);


/// <summary>Wall-clock timings for the most recent successful presentation.</summary>
/// <param name="FrameInterval">Time between successful presents. Zero for the first present.</param>
/// <param name="FrameUpdateTime">Total time spent on committed framebuffer updates since the previous present.</param>
/// <param name="PresentationTime">Time spent rendering, reading back a recording frame, and presenting through SDL.</param>
public readonly record struct FrameTimings(TimeSpan FrameInterval, TimeSpan FrameUpdateTime, TimeSpan PresentationTime);
