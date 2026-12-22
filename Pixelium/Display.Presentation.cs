using System.Diagnostics;
using SDL;
using static SDL.SDL3;

namespace Pixelium;

public unsafe partial class Display
{
	private RenderTrigger renderTrigger;
	private readonly long frameInterval;
	private long lastPresent;
	private long framesPresented;
	private long frameUpdateTicks;
	private bool dirty;
	private int batchDepth;
	private int nextBatch;
	private nint lockedPixels;
	private SDL_Texture* lockedTexture;
	private int lockedPitch;
	private long lockVersion;
	private long lockStarted;
	private bool gpuWriting;

	public PresentationStatistics Statistics { get; private set; }

	/// <summary>Timing breakdown for the last successful present.</summary>
	public FrameTimings LastFrameTimings { get; private set; }

	/// <summary>Groups updates until the scope ends when configured for batched presentation.</summary>
	public Batch BeginBatch()
	{
		EnsureReady();
		int parent = batchDepth;
		batchDepth = checked(++nextBatch);
		return new Batch(this, batchDepth, parent);
	}

	public ref struct Batch
	{
		private readonly Display display;
		private readonly int id;
		private readonly int parent;

		internal Batch(Display display, int id, int parent) =>
			(this.display, this.id, this.parent) = (display, id, parent);

		public void Dispose() => display?.EndBatch(id, parent);
	}

	private void EndBatch(int id, int parent)
	{
		CheckThread();
		if (texture == null || batchDepth < id)
			return;
		if (batchDepth != id)
			throw new InvalidOperationException("Dispose nested batches in reverse order.");

		batchDepth = parent;
		if (renderTrigger == RenderTrigger.Batched && parent == 0 && lockedPixels == 0)
			PresentIfDue();
	}

	public FramebufferLock LockFramebuffer()
	{
		EnsureReady();
		SDL_Texture* destination = spareTexture != null ? spareTexture : texture;
		nint memory;
		int pitch;
		long updateStarted = Stopwatch.GetTimestamp();
		CheckSdl(SDL_LockTexture(destination, null, &memory, &pitch));
		lockStarted = updateStarted;
		lockedTexture = destination;
		lockedPixels = memory;
		lockedPitch = pitch;
		return new FramebufferLock(this, ++lockVersion, pitch);
	}

	public readonly ref struct FramebufferLock
	{
		private readonly Display display;
		private readonly long version;
		public int Pitch { get; }
		public int Width => display.Width;
		public int Height => display.Height;
		public Span<byte> Pixels => display.GetLockedPixels(version);

		internal FramebufferLock(Display display, long version, int pitch)
		{
			this.display = display;
			this.version = version;
			Pitch = pitch;
		}

		public Span<byte> GetRow(int row)
		{
			ArgumentOutOfRangeException.ThrowIfNegative(row);
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, Height);
			return Pixels.Slice(row * Pitch, Width * 4);
		}

		public void Dispose() => display?.UnlockFramebuffer(version);
	}

	private Span<byte> GetLockedPixels(long version)
	{
		CheckThread();
		if (lockedPixels == 0 || version != lockVersion)
			throw new ObjectDisposedException(nameof(FramebufferLock));
		return new Span<byte>((void*)lockedPixels, checked((Height - 1) * lockedPitch + Width * 4));
	}

	private void UnlockFramebuffer(long version)
	{
		CheckThread();
		if (lockedPixels == 0 || version != lockVersion)
			return;

		var destination = lockedTexture;
		SDL_UnlockTexture(destination);
		lockedPixels = 0;
		lockedTexture = null;
		CommitTexture(destination, lockStarted);
	}

	/// <summary>Updates a rectangle from tightly packed RGBA rows.</summary>
	public void DrawRegion(int x, int y, int width, int height, ReadOnlySpan<byte> rgba)
	{
		EnsureReady();
		if (x < 0 || y < 0 || width <= 0 || height <= 0 || width > Width - x || height > Height - y)
			throw new ArgumentOutOfRangeException(nameof(width), "The region must fit inside the framebuffer.");

		int pitch = width * 4;
		if (rgba.Length != pitch * height)
			throw new ArgumentException("Supply exactly four bytes per region pixel.", nameof(rgba));

		SDL_Rect region = new() { x = x, y = y, w = width, h = height };
		long updateStarted = Stopwatch.GetTimestamp();
		fixed (byte* data = rgba)
			CheckSdl(SDL_UpdateTexture(texture, &region, (nint)data, pitch));
		FrameUpdated(updateStarted);
	}

	private void CommitTexture(SDL_Texture* destination, long updateStarted)
	{
		if (destination != texture)
		{
			spareTexture = texture;
			texture = destination;
		}
		FrameUpdated(updateStarted);
	}

	private void FrameUpdated(long updateStarted)
	{
		frameUpdateTicks += Stopwatch.GetTimestamp() - updateStarted;
		dirty = true;
		if (renderTrigger == RenderTrigger.OnUpdate ||
			(renderTrigger == RenderTrigger.Batched && batchDepth == 0))
			PresentIfDue();
	}

	private void PresentIfDue()
	{
		if (dirty && lockedPixels == 0 && !gpuWriting &&
			(lastPresent == 0 || Stopwatch.GetTimestamp() - lastPresent >= frameInterval))
			Present();
	}

	public void Present()
	{
		EnsureReady();
		long presentStarted = Stopwatch.GetTimestamp();
		RenderFrame();
		SDL_Surface* capture = recordingDirectory != null ? CaptureFrame() : null;
		try
		{
			CheckSdl(SDL_RenderPresent(renderer));
			long now = Stopwatch.GetTimestamp();
			long intervalTicks = lastPresent == 0 ? 0 : now - lastPresent;
			double fps = intervalTicks == 0 ? 0 : (double)Stopwatch.Frequency / intervalTicks;
			Statistics = new PresentationStatistics(++framesPresented, fps);
			LastFrameTimings = new FrameTimings(
				Stopwatch.GetElapsedTime(0, intervalTicks),
				Stopwatch.GetElapsedTime(0, frameUpdateTicks),
				Stopwatch.GetElapsedTime(presentStarted, now));
			frameUpdateTicks = 0;
			lastPresent = now;
			dirty = false;

			if (capture != null)
				SaveRecordingFrame(capture);
		}
		finally
		{
			if (capture != null)
				SDL_DestroySurface(capture);
		}
	}

	private void RenderFrame()
	{
		CheckSdl(SDL_SetRenderDrawColor(renderer, 0, 0, 0, 255));
		CheckSdl(SDL_RenderClear(renderer));
		CheckSdl(SDL_RenderTexture(renderer, texture, null, null));
	}

	private void CheckThread()
	{
		if (Environment.CurrentManagedThreadId != ownerThread)
			throw new InvalidOperationException("Operate on the display from the thread that created it.");
	}

	private void EnsureReady()
	{
		CheckThread();
		ObjectDisposedException.ThrowIf(texture == null, this);
		if (lockedPixels != 0 || gpuWriting)
			throw new InvalidOperationException("Finish writing the framebuffer before using the display.");
	}

	private static void CheckSdl(bool succeeded)
	{
		if (!succeeded)
			throw new InvalidOperationException(SDL_GetError());
	}
}
