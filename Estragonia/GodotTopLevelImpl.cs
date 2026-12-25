using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.Raw;
using Avalonia.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Platform.Surfaces;
using Estragonia.Input;
using Godot;
using AvCompositor = Avalonia.Rendering.Composition.Compositor;
using AvKey = Avalonia.Input.Key;
using GdCursorShape = Godot.Control.CursorShape;
using GdMouseButton = Godot.MouseButton;

namespace Estragonia;

/// <summary>Implementation of Avalonia <see cref="ITopLevelImpl" /> that renders to a Godot texture.</summary>
internal sealed class GodotTopLevelImpl : ITopLevelImpl
{
	// Godot counts 32 pixels as one step of a wheel that reports them, but 4.8 dispatches every gesture twice
	private const double PanPixelsPerWheelStep = 64.0;

	private static readonly HashSet<GodotTopLevelImpl> Dragging = [];
	private static readonly GodotLauncher Launcher = new();
	private readonly IClipboard _clipboard;
	private readonly IGodotPlatformGraphics _platformGraphics;
	private readonly TouchDevice _touchDevice = new();
	private GdCursorShape _cursorShape;
	private bool _isDisposed;

	private int _lastMouseDeviceId = GodotDevices.EmulatedDeviceId;
	private (InputEventMouseMotion Event, ulong Timestamp)? _pendingDrag;
	private PixelSize _renderSize;
	private IGodotSkiaSurface? _shownSurface;

	// The surface Skia draws to, and the one Godot shows: the last that Skia drew, until the newer one is drawn
	private IGodotSkiaSurface? _surface;

	public GodotTopLevelImpl(IGodotPlatformGraphics platformGraphics, IClipboard clipboard, AvCompositor compositor)
	{
		_platformGraphics = platformGraphics;
		_clipboard = clipboard;
		Compositor = compositor;

		platformGraphics.AddRef();
	}

	public Action<GdCursorShape>? CursorChanged { get; set; }

	/// <summary>
	///     Exposes the current <see cref="IInputRoot" /> for use by <see cref="GodotWindowImpl" />.
	///     Avoids reflection into this class's private fields.
	/// </summary>
	internal IInputRoot? InputRoot { get; private set; }

	/// <summary>Gets or sets the action run when what <see cref="Draw" /> draws changes.</summary>
	public Action? DrawingChanged { get; init; }

	public double RenderScaling { get; private set; } = 1.0;

	double ITopLevelImpl.DesktopScaling => 1.0;

	IPlatformHandle? ITopLevelImpl.Handle => null;

	public AvCompositor Compositor { get; }

	public Size ClientSize { get; private set; }

	public WindowTransparencyLevel TransparencyLevel
	{
		get;
		private set
		{
			if (field.Equals(value))
				return;

			field = value;
			TransparencyLevelChanged?.Invoke(value);
		}
	} = WindowTransparencyLevel.Transparent;

	public Action<ITopLevelImpl.PaintOptions?>? Paint { get; set; }

	public Action<Size, WindowResizeReason>? Resized { get; set; }

	public Action? Closed { get; set; }

	public Action<RawInputEventArgs>? Input { get; set; }

	public Action? LostFocus { get; set; }

	public Action<double>? ScalingChanged { get; set; }

	public Action<WindowTransparencyLevel>? TransparencyLevelChanged { get; set; }

	IPlatformRenderSurface[] ITopLevelImpl.Surfaces => GetOrCreateSurfaces();

	AcrylicPlatformCompensationLevels ITopLevelImpl.AcrylicCompensationLevels => new(1.0, 1.0, 1.0);

	void ITopLevelImpl.SetInputRoot(IInputRoot inputRoot) => InputRoot = inputRoot;

	Point ITopLevelImpl.PointToClient(PixelPoint point) => point.ToPoint(RenderScaling);

	PixelPoint ITopLevelImpl.PointToScreen(Point point) => PixelPoint.FromPoint(point, RenderScaling);

	void ITopLevelImpl.SetCursor(ICursorImpl? cursor)
	{
		var cursorShape = (cursor as GodotStandardCursorImpl)?.CursorShape ?? GdCursorShape.Arrow;
		if (_cursorShape == cursorShape)
			return;

		_cursorShape = cursorShape;
		CursorChanged?.Invoke(cursorShape);
	}

	IPopupImpl? ITopLevelImpl.CreatePopup() => null;

	// Overlay windows are always composited onto the host control's texture, so the transparency level is
	// forced regardless of what Avalonia requests. This keeps PART_TransparencyFallback from showing an
	// opaque white background.
	void ITopLevelImpl.SetTransparencyLevelHint(IReadOnlyList<WindowTransparencyLevel> transparencyLevels) =>
		TransparencyLevel = WindowTransparencyLevel.Transparent;

	void ITopLevelImpl.SetFrameThemeVariant(PlatformThemeVariant? themeVariant)
	{
	}

	object? IOptionalFeatureProvider.TryGetFeature(Type featureType) =>
		featureType == typeof(IClipboard) ? _clipboard : featureType == typeof(ILauncher) ? Launcher : null;

	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		Dragging.Remove(this);

		if (_shownSurface != _surface)
			_shownSurface?.Dispose();

		_surface?.Dispose();
		_surface = _shownSurface = null;

		Closed?.Invoke();

		_platformGraphics.Release();
	}

	private IGodotSkiaSurface CreateSurface()
	{
		ObjectDisposedException.ThrowIf(_isDisposed, nameof(GodotTopLevelImpl));

		var surface = _platformGraphics.GetSharedContext().CreateSurface(_renderSize, RenderScaling);
		surface.ClearForDisplay();

		DrawingChanged?.Invoke();
		return surface;
	}

	private IGodotSkiaSurface GetOrCreateSurface() => _surface ??= CreateSurface();

	/// <summary>Gets the texture Godot shows.</summary>
	public Texture2D GetTexture() => (_shownSurface ?? GetOrCreateSurface()).GdTexture;

	/// <summary>
	///     Draws the last texture Skia drew, and the newer surface's while it waits for its first draw: that one is
	///     still clear, and Godot must draw it in the frame it clears it
	///     (see <see cref="IGodotSkiaSurface.ClearForDisplay" />).
	/// </summary>
	public void Draw(CanvasItem canvasItem)
	{
		var surface = GetOrCreateSurface();

		if (_shownSurface is not null && _shownSurface != surface)
			canvasItem.DrawTexture(_shownSurface.GdTexture, Vector2.Zero);

		canvasItem.DrawTexture(surface.GdTexture, Vector2.Zero);
	}

	private IPlatformRenderSurface[] GetOrCreateSurfaces() => [GetOrCreateSurface()];

	public void SetRenderScaling(double renderScaling) => SetRenderSize(_renderSize, renderScaling);

	public void SetRenderSize(PixelSize renderSize, double renderScaling)
	{
		var hasScalingChanged = !RenderScaling.Equals(renderScaling);
		if (_renderSize == renderSize && !hasScalingChanged)
			return;

		var oldClientSize = ClientSize;
		var unclampedClientSize = renderSize.ToSize(renderScaling);

		ClientSize = new Size(Math.Max(unclampedClientSize.Width, 0.0), Math.Max(unclampedClientSize.Height, 0.0));
		RenderScaling = renderScaling;

		if (_renderSize != renderSize)
		{
			_renderSize = renderSize;

			// The shown surface stays until the new one is drawn, and one never drawn is never shown
			if (_surface == _shownSurface)
				_surface?.IsReplaced = true;
			else
				_surface?.Dispose();

			_surface = null;

			if (_isDisposed)
				return;

			_surface = CreateSurface();
		}

		if (hasScalingChanged)
		{
			_surface?.RenderScaling = RenderScaling;
			ScalingChanged?.Invoke(RenderScaling);
		}

		if (oldClientSize != ClientSize)
			Resized?.Invoke(
				ClientSize,
				hasScalingChanged ? WindowResizeReason.DpiChange : WindowResizeReason.Unspecified
			);
	}

	/// <summary>Shows the newest surface once Skia has drawn to it, in place of the one it replaces.</summary>
	public void UpdateShownSurface()
	{
		if (_surface is not { DrawCount: > 0 } || _surface == _shownSurface)
			return;

		_shownSurface?.Dispose();
		_shownSurface = _surface;
		DrawingChanged?.Invoke();
	}

	public bool OnMouseMotion(InputEventMouseMotion inputEvent, ulong timestamp)
	{
		_lastMouseDeviceId = inputEvent.Device;

		// A drag measures each move from where layout last put what it drags, so moves between layouts would each add
		// the distance already applied, and it would outrun the pointer. Only the latest counts, at the next process.
		if (inputEvent.ButtonMask is 0)
			return SendMouseMotion(inputEvent, timestamp);

		_pendingDrag = (inputEvent, timestamp);
		Dragging.Add(this);
		return true;
	}

	/// <summary>Sends every top level's latest drag move, ahead of the layout it's waiting for.</summary>
	public static void FlushPendingDrags()
	{
		foreach (var impl in Dragging)
			impl.FlushPendingDrag();

		Dragging.Clear();
	}

	private void FlushPendingDrag()
	{
		if (_pendingDrag is not var (inputEvent, timestamp))
			return;

		_pendingDrag = null;
		SendMouseMotion(inputEvent, timestamp);
	}

	private bool SendMouseMotion(InputEventMouseMotion inputEvent, ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawPointerEventArgs(
			GodotDevices.GetMouse(inputEvent.Device),
			timestamp,
			InputRoot,
			RawPointerEventType.Move,
			CreateRawPointerPoint(inputEvent.Position, inputEvent.Pressure, inputEvent.Tilt),
			inputEvent.GetRawInputModifiers()
		);

		input(args);

		return args.Handled;
	}

	public bool OnMouseButton(InputEventMouseButton inputEvent, ulong timestamp)
	{
		FlushPendingDrag();

		_lastMouseDeviceId = inputEvent.Device;

		if (InputRoot is null || Input is not { } input)
			return false;

		var args = (inputEvent.ButtonIndex, inputEvent.Pressed) switch
		{
			(GdMouseButton.Left, true) => CreateButtonArgs(RawPointerEventType.LeftButtonDown),
			(GdMouseButton.Left, false) => CreateButtonArgs(RawPointerEventType.LeftButtonUp),
			(GdMouseButton.Right, true) => CreateButtonArgs(RawPointerEventType.RightButtonDown),
			(GdMouseButton.Right, false) => CreateButtonArgs(RawPointerEventType.RightButtonUp),
			(GdMouseButton.Middle, true) => CreateButtonArgs(RawPointerEventType.MiddleButtonDown),
			(GdMouseButton.Middle, false) => CreateButtonArgs(RawPointerEventType.MiddleButtonUp),
			(GdMouseButton.Xbutton1, true) => CreateButtonArgs(RawPointerEventType.XButton1Down),
			(GdMouseButton.Xbutton1, false) => CreateButtonArgs(RawPointerEventType.XButton1Up),
			(GdMouseButton.Xbutton2, true) => CreateButtonArgs(RawPointerEventType.XButton2Down),
			(GdMouseButton.Xbutton2, false) => CreateButtonArgs(RawPointerEventType.XButton2Up),
			// Godot sends each wheel step as a press and a release
			(GdMouseButton.WheelUp, true) => CreateWheelArgs(new Vector(0.0, inputEvent.Factor)),
			(GdMouseButton.WheelDown, true) => CreateWheelArgs(new Vector(0.0, -inputEvent.Factor)),
			(GdMouseButton.WheelLeft, true) => CreateWheelArgs(new Vector(inputEvent.Factor, 0.0)),
			(GdMouseButton.WheelRight, true) => CreateWheelArgs(new Vector(-inputEvent.Factor, 0.0)),
			_ => null
		};

		if (args is null)
			return false;

		input(args);

		return args.Handled;

		RawPointerEventArgs CreateButtonArgs(RawPointerEventType type)
		{
			return new RawPointerEventArgs(
				GodotDevices.GetMouse(inputEvent.Device),
				timestamp,
				InputRoot,
				type,
				inputEvent.Position.ToAvaloniaPoint() / RenderScaling,
				inputEvent.GetRawInputModifiers()
			);
		}

		RawMouseWheelEventArgs CreateWheelArgs(Vector delta)
		{
			return new RawMouseWheelEventArgs(
				GodotDevices.GetMouse(inputEvent.Device),
				timestamp,
				InputRoot,
				inputEvent.Position.ToAvaloniaPoint() / RenderScaling,
				delta,
				inputEvent.GetRawInputModifiers()
			);
		}
	}

	/// <summary>Scrolls by a trackpad's pan, which macOS and Wayland send instead of wheel steps.</summary>
	public bool OnPanGesture(InputEventPanGesture inputEvent, ulong timestamp)
	{
		FlushPendingDrag();

		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawMouseWheelEventArgs(
			GodotDevices.GetMouse(inputEvent.Device),
			timestamp,
			InputRoot,
			inputEvent.Position.ToAvaloniaPoint() / RenderScaling,
			new Vector(-inputEvent.Delta.X, -inputEvent.Delta.Y) / PanPixelsPerWheelStep,
			inputEvent.GetRawInputModifiers()
		);

		input(args);

		return args.Handled;
	}

	public bool OnScreenTouch(InputEventScreenTouch inputEvent, ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawTouchEventArgs(
			_touchDevice,
			timestamp,
			InputRoot,
			inputEvent.Pressed ? RawPointerEventType.TouchBegin : RawPointerEventType.TouchEnd,
			inputEvent.Position.ToAvaloniaPoint() / RenderScaling,
			InputModifiersProvider.GetRawInputModifiers(),
			inputEvent.Index
		);

		input(args);

		return args.Handled;
	}

	public bool OnScreenDrag(InputEventScreenDrag inputEvent, ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawTouchEventArgs(
			_touchDevice,
			timestamp,
			InputRoot,
			RawPointerEventType.TouchUpdate,
			CreateRawPointerPoint(inputEvent.Position, inputEvent.Pressure, inputEvent.Tilt),
			inputEvent.GetRawInputModifiers(),
			inputEvent.Index
		);

		input(args);

		return args.Handled;
	}

	private RawPointerPoint CreateRawPointerPoint(Vector2 position, float pressure, Vector2 tilt) =>
		new()
		{
			Position = position.ToAvaloniaPoint() / RenderScaling,
			Twist = 0.0f,
			Pressure = pressure,
			XTilt = tilt.X * 90.0f,
			YTilt = tilt.Y * 90.0f
		};

	public bool OnKey(InputEventKey inputEvent, ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var keyCode = inputEvent.Keycode;
		var pressed = inputEvent.Pressed;
		var key = keyCode.ToAvaloniaKey();

		if (key != AvKey.None)
		{
			var args = new RawKeyEventArgs(
				GodotDevices.Keyboard,
				timestamp,
				InputRoot,
				pressed ? RawKeyEventType.KeyDown : RawKeyEventType.KeyUp,
				key,
				inputEvent.GetRawInputModifiers(),
				inputEvent.PhysicalKeycode.ToAvaloniaPhysicalKey(),
				GetKeySymbol(inputEvent)
			);

			input(args);

			if (args.Handled)
				return true;
		}

		// ReSharper disable once InvertIf -- the guard form would bury the text input handling in a nested block
		if (
			pressed && OS.IsKeycodeUnicode((long)keyCode) && inputEvent.Unicode is >= 0x20 and not 0x7F &&
			Rune.IsValid((int)inputEvent.Unicode)
		)
		{
			var text = char.ConvertFromUtf32((int)inputEvent.Unicode);
			var args = new RawTextInputEventArgs(GodotDevices.Keyboard, timestamp, InputRoot, text);

			input(args);

			if (args.Handled)
				return true;
		}

		return false;
	}

	/// <summary>
	///     Computes Avalonia's <see cref="KeyEventArgs.KeySymbol" /> from Godot's shift/layout-aware
	///     <see cref="InputEventKey.Unicode" />, instead of the always-unshifted <see cref="InputEventKey.KeyLabel" />.
	///     Some controls (e.g. terminal emulators, WebView) treat KeySymbol as authoritative printable text on KeyDown
	///     and mark the event handled, so getting this wrong here means those controls never see a TextInput event
	///     with the correctly-cased character - only the unshifted, always-uppercase key label.
	/// </summary>
	private static string? GetKeySymbol(InputEventKey inputEvent)
	{
		var codepoint = (int)inputEvent.Unicode;
		return codepoint switch
		{
			// Match Avalonia's own KeySymbolHelper.IsAllowedAsciiKeySymbol: most control characters
			// (other than a handful of whitespace/editing ones) and DEL aren't valid key symbols.
			0 or < 0x20 and not ('\b' or '\t' or '\r' or 0x1B) or 0x7F => null,
			_ when !Rune.IsValid(codepoint) => null,
			_ => char.ConvertFromUtf32(codepoint)
		};
	}

	public bool OnJoypadButton(InputEventJoypadButton inputEvent, ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawJoypadButtonEventArgs(
			GodotDevices.GetJoypad(inputEvent.Device),
			timestamp,
			InputRoot,
			inputEvent.IsPressed() ? RawJoypadButtonEventType.ButtonDown : RawJoypadButtonEventType.ButtonUp,
			inputEvent.ButtonIndex
		);

		input(args);

		return args.Handled;
	}

	public bool OnJoypadMotion(InputEventJoypadMotion inputEvent, ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawJoypadAxisEventArgs(
			GodotDevices.GetJoypad(inputEvent.Device),
			timestamp,
			InputRoot,
			inputEvent.Axis,
			inputEvent.AxisValue
		);

		input(args);

		return args.Handled;
	}

	public void OnLostFocus() => LostFocus?.Invoke();

	// ReSharper disable once UnusedMethodReturnValue.Global
	public bool OnMouseExited(ulong timestamp)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var args = new RawPointerEventArgs(
			GodotDevices.GetMouse(_lastMouseDeviceId),
			timestamp,
			InputRoot,
			RawPointerEventType.LeaveWindow,
			new Point(-1, -1),
			InputModifiersProvider.GetRawInputModifiers()
		);

		input(args);

		return args.Handled;
	}

	/// <summary>
	///     Handles files dropped from the OS onto the Godot window by synthesizing a
	///     DragEnter -> DragOver -> Drop sequence carrying the real file data.
	/// </summary>
	public bool OnFilesDropped(string[] files, Vector2 position)
	{
		if (InputRoot is null || Input is not { } input)
			return false;

		var point = position.ToAvaloniaPoint() / RenderScaling;
		var modifiers = InputModifiersProvider.GetRawInputModifiers();
		var device = AvaloniaLocator.Current.GetRequiredService<IDragDropDevice>();

		// Build the IDataTransfer from the dropped file paths, checking that each one exists on the
		// filesystem first so that invalid or potentially malicious paths are never processed
		var dataTransfer = new DataTransfer();
		foreach (var filePath in files)
		{
			if (string.IsNullOrWhiteSpace(filePath))
				continue;

			// Only accept absolute paths from OS drag-drop
			if (!Path.IsPathRooted(filePath))
				continue;

			try
			{
				IStorageItem? storageItem = Directory.Exists(filePath)
					? new BclStorageFolder(new DirectoryInfo(filePath))
					: File.Exists(filePath)
						? new BclStorageFile(new FileInfo(filePath))
						: null;

				// Skip paths that no longer exist
				if (storageItem is not null)
					dataTransfer.Add(DataTransferItem.CreateFile(storageItem));
			}
			catch (ArgumentException)
			{
				// Skip paths with invalid characters
			}
			catch (SecurityException)
			{
				// Skip paths that can't be accessed
			}
			catch (NotSupportedException)
			{
				// Skip paths in an unsupported format
			}
		}

		if (dataTransfer.Items.Count == 0)
			return false;

		// Synthesize the DragEnter -> DragOver -> Drop sequence
		input(CreateDragEvent(RawDragEventType.DragEnter));
		input(CreateDragEvent(RawDragEventType.DragOver));

		var dropArgs = CreateDragEvent(RawDragEventType.Drop);
		input(dropArgs);

		return dropArgs.Handled;

		RawDragEvent CreateDragEvent(RawDragEventType type)
		{
			return new RawDragEvent(
				device,
				type,
				InputRoot,
				point,
				dataTransfer,
				DragDropEffects.Copy | DragDropEffects.Link,
				modifiers
			);
		}
	}
}
