using SDL;
using static SDL.SDL3;

namespace Pixelium;

public unsafe partial class Display
{
	private static readonly Dictionary<SDL_WindowID, Display> windows = new();
	private SDL_WindowID windowId;

	public event Action<Key>? OnKeyDown;
	public event Action<Key>? OnKeyUp;
	public event Action<MouseInput>? OnMouseDown;
	public event Action<MouseInput>? OnMouseUp;
	public event Action<MouseInput>? OnMouseMove;
	public event Action<ScrollInput>? OnScroll;
	public event Action<WindowSize>? OnResize;

	public bool Fullscreen
	{
		get
		{
			EnsureWindow();
			return (SDL_GetWindowFlags(window) & SDL_WindowFlags.SDL_WINDOW_FULLSCREEN) != 0;
		}
		set
		{
			EnsureWindow();
			CheckSdl(SDL_SetWindowFullscreen(window, value));
		}
	}

	public WindowSize WindowSize
	{
		get
		{
			EnsureWindow();
			int width, height;
			CheckSdl(SDL_GetWindowSize(window, &width, &height));
			return new WindowSize(width, height);
		}
	}

	/// <summary>Maps a window-relative position into framebuffer pixel coordinates.</summary>
	public (float X, float Y) MapWindowToFramebuffer(float x, float y)
	{
		WindowSize size = WindowSize;
		return (x * Width / Math.Max(1, size.Width), y * Height / Math.Max(1, size.Height));
	}

	/// <summary>Pumps window events and presents pending frames when due, on the display thread.</summary>
	public void PollEvents()
	{
		CheckThread();
		if (!IsOpen)
			return;

		if (!offscreen)
		{
			SDL_Event e;
			while (windows.Count != 0 && SDL_PollEvent(&e))
			{
				if (e.Type == SDL_EventType.SDL_EVENT_QUIT)
				{
					foreach (Display display in windows.Values)
						display.IsOpen = false;
					break;
				}

				SDL_Window* eventWindow = SDL_GetWindowFromEvent(&e);
				SDL_WindowID id = eventWindow != null ? SDL_GetWindowID(eventWindow) : 0;
				if (windows.TryGetValue(id, out Display? target) && target.IsOpen)
					target.DispatchEvent(e);
			}
		}

		if (IsOpen && (renderTrigger == RenderTrigger.OnUpdate || renderTrigger == RenderTrigger.Periodic ||
			(renderTrigger == RenderTrigger.Batched && batchDepth == 0)))
			PresentIfDue();
	}

	private void DispatchEvent(SDL_Event e)
	{
		switch (e.Type)
		{
			case SDL_EventType.SDL_EVENT_WINDOW_CLOSE_REQUESTED:
				IsOpen = false;
				break;
			case SDL_EventType.SDL_EVENT_WINDOW_RESIZED:
				dirty = true;
				OnResize?.Invoke(new WindowSize(e.window.data1, e.window.data2));
				break;
			case SDL_EventType.SDL_EVENT_WINDOW_EXPOSED:
			case SDL_EventType.SDL_EVENT_WINDOW_PIXEL_SIZE_CHANGED:
				dirty = true;
				break;
			case SDL_EventType.SDL_EVENT_KEY_DOWN:
				OnKeyDown?.Invoke((Key)e.key.scancode);
				break;
			case SDL_EventType.SDL_EVENT_KEY_UP:
				OnKeyUp?.Invoke((Key)e.key.scancode);
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_MOTION:
				if (OnMouseMove is { } move)
					move(MapMouse(e.motion.x, e.motion.y));
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_DOWN:
				if (OnMouseDown is { } down)
					down(MapMouse(e.button.x, e.button.y, (MouseButton)e.button.button));
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_BUTTON_UP:
				if (OnMouseUp is { } up)
					up(MapMouse(e.button.x, e.button.y, (MouseButton)e.button.button));
				break;
			case SDL_EventType.SDL_EVENT_MOUSE_WHEEL:
				if (OnScroll is { } scroll)
				{
					MouseInput position = MapMouse(e.wheel.mouse_x, e.wheel.mouse_y);
					int direction = e.wheel.direction == SDL_MouseWheelDirection.SDL_MOUSEWHEEL_FLIPPED ? -1 : 1;
					scroll(new ScrollInput(position.X, position.Y, e.wheel.x * direction, e.wheel.y * direction));
				}
				break;
		}
	}

	private MouseInput MapMouse(float x, float y, MouseButton button = MouseButton.None)
	{
		var position = MapWindowToFramebuffer(x, y);
		return new MouseInput(position.X, position.Y, button);
	}

	private void EnsureWindow()
	{
		CheckThread();
		ObjectDisposedException.ThrowIf(texture == null, this);
		if (window == null)
			throw new InvalidOperationException("This display has no window.");
	}
}
