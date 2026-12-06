using SDL;
using static SDL.SDL3;

namespace Pixelium;

public unsafe partial class Display
{
	private string? recordingDirectory;
	private long recordingFrame;

	/// <summary>Saves the current composited frame as PNG or BMP at the renderer output size.</summary>
	public void SaveScreenshot(string path)
	{
		EnsureReady();
		ArgumentException.ThrowIfNullOrEmpty(path);
		string extension = Path.GetExtension(path);
		bool png = extension.Equals(".png", StringComparison.OrdinalIgnoreCase);
		if (!png && !extension.Equals(".bmp", StringComparison.OrdinalIgnoreCase))
			throw new ArgumentException("Choose a .png or .bmp file.", nameof(path));

		RenderFrame();
		SDL_Surface* capture = CaptureFrame();
		try
		{
			SaveSurface(capture, path, png);
		}
		finally
		{
			SDL_DestroySurface(capture);
		}
	}

	/// <summary>Records presented frames as numbered PNG files in a new or empty directory.</summary>
	public void StartRecording(string directory)
	{
		EnsureReady();
		ArgumentException.ThrowIfNullOrEmpty(directory);
		if (recordingDirectory != null)
			throw new InvalidOperationException("A recording is already active.");

		string path = Path.GetFullPath(directory);
		Directory.CreateDirectory(path);
		if (Directory.EnumerateFileSystemEntries(path).Any())
			throw new ArgumentException("Choose an empty directory for recording.", nameof(directory));

		recordingFrame = 0;
		recordingDirectory = path;
	}

	public void StopRecording()
	{
		EnsureReady();
		recordingDirectory = null;
	}

	private void SaveRecordingFrame(SDL_Surface* capture)
	{
		string path = Path.Combine(recordingDirectory!, FormattableString.Invariant($"frame-{recordingFrame:D8}.png"));
		SaveSurface(capture, path, png: true);
		recordingFrame++;
	}

	private SDL_Surface* CaptureFrame()
	{
		SDL_Surface* capture = SDL_RenderReadPixels(renderer, null);
		if (capture == null)
			throw new InvalidOperationException(SDL_GetError());
		return capture;
	}

	private static void SaveSurface(SDL_Surface* surface, string path, bool png) =>
		CheckSdl(png ? SDL_SavePNG(surface, path) : SDL_SaveBMP(surface, path));
}
