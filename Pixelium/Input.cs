namespace Pixelium;

/// <summary>Physical key identifiers using SDL scancode values.</summary>
public enum Key
{
	Unknown = 0,
	A = 4, B, C, D, E, F, G, H, I, J, K, L, M, N, O, P, Q, R, S, T, U, V, W, X, Y, Z,
	D1 = 30, D2, D3, D4, D5, D6, D7, D8, D9, D0,
	Enter = 40, Escape, Backspace, Tab, Space,
	F1 = 58, F2, F3, F4, F5, F6, F7, F8, F9, F10, F11, F12,
	Right = 79, Left, Down, Up,
	LeftControl = 224, LeftShift, LeftAlt, LeftGui, RightControl, RightShift, RightAlt, RightGui
}

public enum MouseButton : byte
{
	None,
	Left,
	Middle,
	Right,
	X1,
	X2
}

public readonly record struct MouseInput(float X, float Y, MouseButton Button = MouseButton.None);
public readonly record struct ScrollInput(float X, float Y, float DeltaX, float DeltaY);
public readonly record struct WindowSize(int Width, int Height);
