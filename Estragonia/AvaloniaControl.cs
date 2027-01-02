using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform;
using Estragonia.Input;
using Godot;
using Godot.NativeInterop;
using AvControl = Avalonia.Controls.Control;
using AvDispatcher = Avalonia.Threading.Dispatcher;
using GdControl = Godot.Control;
using GdInput = Godot.Input;
using GdKey = Godot.Key;
using GdWindow = Godot.Window;

// ReSharper disable MemberCanBeProtected.Global
// ReSharper disable MemberCanBePrivate.Global

namespace Estragonia;

/// <summary>Renders an Avalonia control and forwards input to it.</summary>
public class AvaloniaControl : GdControl
{
	private GdWindow? _connectedWindow;
	private bool _isResizePending;
	private GodotTopLevel? _topLevel;

	/// <summary>Gets or sets the underlying Avalonia control that will be rendered.</summary>
	public AvControl? Control
	{
		get;
		set
		{
			if (ReferenceEquals(field, value))
				return;

			field = value;
			_topLevel?.Content = field;
		}
	}

	/// <summary>Gets or sets the render scaling for the Avalonia control. Defaults to 1.0.</summary>
	public double RenderScaling
	{
		get;
		set
		{
			if (field.Equals(value))
				return;

			field = value;

			// A new scale keeps the surface, so unlike a resize it applies at once, and this frame lays out at it
			_topLevel?.Impl.SetRenderScaling(value);
			QueueRedraw();
		}
	} = 1.0;

	/// <summary>
	///     Gets or sets whether some Godot UI actions will be automatically mapped to an
	///     <see cref="InputElement.KeyDownEvent" /> event.
	///     The mapped actions are ui_left, ui_right, ui_up, ui_down, ui_accept and ui_cancel.
	///     Defaults to true.
	/// </summary>
	// ReSharper disable once AutoPropertyCanBeMadeGetOnly.Global
	public bool AutoConvertUiActionToKeyDown { get; set; } = true;

	/// <summary>
	///     Occurs before Avalonia processes, at most once per <see cref="GodotPlatformOptions.ProcessInterval" />,
	///     with the time since the last process tick, in seconds.
	/// </summary>
	public event Action<double>? Processing;

	/// <summary>Occurs after Avalonia processes, with the time since the last process tick, in seconds.</summary>
	public event Action<double>? Processed;

	/// <summary>Gets the underlying Avalonia top-level element.</summary>
	/// <returns>The Avalonia top-level element.</returns>
	/// <exception cref="InvalidOperationException">Thrown if the control isn't ready or has been disposed.</exception>
	public GodotTopLevel GetTopLevel() =>
		_topLevel ?? throw new InvalidOperationException($"The {nameof(AvaloniaControl)} isn't initialized");

	/// <summary>Gets the underlying Godot texture where <see cref="Control" /> is rendered.</summary>
	/// <returns>A texture.</returns>
	/// <exception cref="InvalidOperationException">Thrown if the control isn't ready or has been disposed.</exception>
	// ReSharper disable once UnusedMember.Global
	public Texture2D GetTexture() => GetTopLevel().Impl.GetTexture();

	protected override bool InvokeGodotClassMethod(
		in godot_string_name method,
		NativeVariantPtrArgs args,
		out godot_variant ret
	)
	{
		if (method == Node.MethodName._Ready && args.Count == 0)
		{
			_Ready();
			ret = default;
			return true;
		}

		if (method == Node.MethodName._Process && args.Count == 1)
		{
			_Process(VariantUtils.ConvertTo<double>(args[0]));
			ret = default;
			return true;
		}

		if (method == CanvasItem.MethodName._Draw && args.Count == 0)
		{
			_Draw();
			ret = default;
			return true;
		}

		if (method == MethodName._GuiInput && args.Count == 1)
		{
			_GuiInput(VariantUtils.ConvertTo<InputEvent>(args[0]));
			ret = default;
			return true;
		}

		// ReSharper disable once InvertIf -- keeps this branch symmetric with the ones above
		if (method == MethodName._HasPoint && args.Count == 1)
		{
			ret = VariantUtils.CreateFrom(_HasPoint(VariantUtils.ConvertTo<Vector2>(args[0])));
			return true;
		}

		return base.InvokeGodotClassMethod(method, args, out ret);
	}

	protected override bool HasGodotClassMethod(in godot_string_name method) =>
		method == Node.MethodName._Ready
		|| method == Node.MethodName._Process
		|| method == CanvasItem.MethodName._Draw
		|| method == MethodName._GuiInput
		|| method == MethodName._HasPoint
		|| base.HasGodotClassMethod(method);

	public override void _Ready()
	{
		if (Engine.IsEditorHint())
			return;

		// Skia outputs a premultiplied alpha image, so ensure the blend mode is correct
		// when the user didn't specify one
		Material ??= new CanvasItemMaterial
		{
			BlendMode = CanvasItemMaterial.BlendModeEnum.PremultAlpha,
			LightMode = CanvasItemMaterial.LightModeEnum.Unshaded
		};

		var locator = AvaloniaLocator.Current;

		if (locator.GetService<IPlatformGraphics>() is not IGodotPlatformGraphics graphics)
		{
			GD.PrintErr(
				"No Godot platform graphics found, did you forget to register your Avalonia app with UseGodot()?"
			);
			return;
		}

		var topLevelImpl = new GodotTopLevelImpl(
			graphics,
			locator.GetRequiredService<IClipboard>(),
			GodotPlatform.Compositor
		)
		{
			CursorChanged = OnAvaloniaCursorChanged,
			DrawingChanged = QueueRedraw
		};

		topLevelImpl.SetRenderSize(GetFrameSize(), RenderScaling);

		_topLevel = new GodotTopLevel(topLevelImpl)
		{
			Background = null,
			Content = Control,
			TransparencyLevelHint = [WindowTransparencyLevel.Transparent, WindowTransparencyLevel.None]
		};

		_topLevel.Prepare();
		_topLevel.StartRendering();

		Resized += OnResized;
		FocusEntered += OnFocusEntered;
		FocusExited += OnFocusExited;
		MouseExited += OnMouseExited;

		// Connect to the root window's FilesDropped signal for OS file drag-and-drop
		var rootWindow = GetTree().Root;
		rootWindow.FilesDropped += OnFilesDropped;
		_connectedWindow = rootWindow;

		if (HasFocus())
			OnFocusEntered();
	}

	// A hidden control's UI waits until it's shown, as nothing would show its work; native windows tick the shared
	// clock and dispatcher themselves
	public override void _Process(double delta)
	{
		if (!IsVisibleInTree() || !GodotPlatform.TryBeginProcess(delta, out var processDelta))
			return;

		GodotTopLevelImpl.FlushPendingDrags();

		Processing?.Invoke(processDelta);

		// The queued work (animations, layout, and the composition commit) runs first, so the tick renders this
		// frame's changes. Only what changed is redrawn; a forced render (Paint) would redraw everything.
		AvDispatcher.UIThread.RunJobs();
		GodotPlatform.TriggerRenderTick();
		_topLevel?.Impl.UpdateShownSurface();

		// After rendering, as a new surface takes Skia's drawing from the next frame on
		ApplyPendingResize();

		Processed?.Invoke(processDelta);
	}

	private PixelSize GetFrameSize() => PixelSize.FromSize(Size.ToAvaloniaSize(), 1.0);

	private void OnAvaloniaCursorChanged(CursorShape cursor) => MouseDefaultCursorShape = cursor;

	// A window drag resizes many times a frame, and each new size rebuilds the shared surface and lays the UI out, so
	// sizes apply once a frame, right before it renders
	private void OnResized() => _isResizePending = true;

	private void ApplyPendingResize()
	{
		if (!_isResizePending || _topLevel is null)
			return;

		_isResizePending = false;
		_topLevel.Impl.SetRenderSize(GetFrameSize(), RenderScaling);
	}

	private void OnFocusEntered()
	{
		if (_topLevel is null)
			return;

		_topLevel.Focus();

		if (_topLevel.FocusManager.FindFirstFocusableElement() is not { } inputElement)
			return;

		NavigationMethod navigationMethod;

		if (GdInput.IsActionPressed(GodotBuiltInActions.UiFocusNext)
			|| GdInput.IsActionPressed(GodotBuiltInActions.UiFocusPrev))
			navigationMethod = NavigationMethod.Tab;
		else if (GdInput.GetMouseButtonMask() != 0)
			navigationMethod = NavigationMethod.Pointer;
		else
			navigationMethod = NavigationMethod.Unspecified;

		inputElement.Focus(navigationMethod);
	}

	private void OnFocusExited() => _topLevel?.Impl.OnLostFocus();

	public override void _Draw() => _topLevel?.Impl.Draw(this);

	public override void _GuiInput(InputEvent @event)
	{
		if (_topLevel is null)
			return;

		if (TryHandleInput(_topLevel.Impl, @event) || TryHandleAction(@event) || IsStoppedGesture(@event))
			AcceptEvent();
	}

	// Godot's mouse filter stops the wheel here, even unhandled, but lets trackpad gestures on to the game
	private bool IsStoppedGesture(InputEvent inputEvent) =>
		inputEvent is InputEventGesture && MouseFilter is MouseFilterEnum.Stop && !MouseForcePassScrollEvents;

	private bool TryHandleAction(InputEvent inputEvent)
	{
		if (!inputEvent.IsActionType())
			return false;

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiFocusNext, true, true))
			return TryMoveFocus(NavigationDirection.Next, inputEvent);

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiFocusPrev, true, true))
			return TryMoveFocus(NavigationDirection.Previous, inputEvent);

		if (!AutoConvertUiActionToKeyDown)
			return false;

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiLeft, true, true))
			return SimulateKeyDownFromAction(inputEvent, GdKey.Left);

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiRight, true, true))
			return SimulateKeyDownFromAction(inputEvent, GdKey.Right);

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiUp, true, true))
			return SimulateKeyDownFromAction(inputEvent, GdKey.Up);

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiDown, true, true))
			return SimulateKeyDownFromAction(inputEvent, GdKey.Down);

		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiAccept, true, true))
			return SimulateKeyDownFromAction(inputEvent, GdKey.Enter);

		// ReSharper disable once ConvertIfStatementToReturnStatement -- keeps the action list uniform
		if (inputEvent.IsActionPressed(GodotBuiltInActions.UiCancel, true, true))
			return SimulateKeyDownFromAction(inputEvent, GdKey.Escape);

		return false;
	}

	private bool SimulateKeyDownFromAction(InputEvent inputEvent, GdKey key)
	{
		// If the action's key already maps to the key about to be simulated (e.g., KpEnter to Enter), abort: it
		// already went through TryHandleInput and wasn't handled
		if (inputEvent is InputEventKey inputEventKey && inputEventKey.Keycode.ToAvaloniaKey() == key.ToAvaloniaKey())
			return false;

		if (_topLevel?.FocusManager.GetFocusedElement() is not { } currentElement)
			return false;

		var args = new KeyEventArgs
		{
			RoutedEvent = InputElement.KeyDownEvent,
			Key = key.ToAvaloniaKey(),
			KeyModifiers = inputEvent.GetKeyModifiers()
		};
		currentElement.RaiseEvent(args);
		return args.Handled;
	}

	private static bool TryHandleInput(GodotTopLevelImpl impl, InputEvent inputEvent) =>
		inputEvent switch
		{
			InputEventMouseMotion mouseMotion => impl.OnMouseMotion(mouseMotion, Time.GetTicksMsec()),
			InputEventMouseButton mouseButton => impl.OnMouseButton(mouseButton, Time.GetTicksMsec()),
			InputEventPanGesture panGesture => impl.OnPanGesture(panGesture, Time.GetTicksMsec()),
			InputEventScreenTouch screenTouch => impl.OnScreenTouch(screenTouch, Time.GetTicksMsec()),
			InputEventScreenDrag screenDrag => impl.OnScreenDrag(screenDrag, Time.GetTicksMsec()),
			InputEventKey key => impl.OnKey(key, Time.GetTicksMsec()),
			InputEventJoypadButton joypadButton => impl.OnJoypadButton(joypadButton, Time.GetTicksMsec()),
			InputEventJoypadMotion joypadMotion => impl.OnJoypadMotion(joypadMotion, Time.GetTicksMsec()),
			_ => false
		};

	private bool TryMoveFocus(NavigationDirection direction, InputEvent inputEvent)
	{
		if (_topLevel?.FocusManager is not { } focusManager)
			return false;

		var currentElement = focusManager.GetFocusedElement() ?? _topLevel;

		// GodotTopLevel uses Continue tab navigation so that the Godot controls can be focused once the
		// Avalonia ones are done. If there's no Godot control, however, it should behave as Cycle.
		var nextElement = GetNextTabElement(focusManager, currentElement, direction);

		if (nextElement is null)
		{
			var nextGdControl = direction switch
			{
				NavigationDirection.Next => FindNextValidFocus(),
				NavigationDirection.Previous => FindPrevValidFocus(),
				_ => null
			};

			if ((nextGdControl is null || nextGdControl == this) && (object)currentElement != _topLevel)
				nextElement = GetNextTabElement(focusManager, _topLevel, direction);
		}

		if (nextElement is null)
			return false;

		nextElement.Focus(NavigationMethod.Tab, inputEvent.GetKeyModifiers());
		return true;
	}

	private static IInputElement? GetNextTabElement(
		IFocusManager focusManager,
		IInputElement element,
		NavigationDirection direction
	)
	{
		var previous = element;

		while (true)
		{
			// FindNextElement doesn't take IsEffectivelyEnabled into account, so check it manually
			var options = new FindNextElementOptions { FocusedElement = previous };
			var next = focusManager.FindNextElement(direction, options);

			if (next is null || next.IsEffectivelyEnabled)
				return next;

			// Handle a potential all-disabled cycle
			if (next == element)
				return null;

			previous = next;
		}
	}

	private void OnMouseExited() => _topLevel?.Impl.OnMouseExited(Time.GetTicksMsec());

	private void OnFilesDropped(string[] files)
	{
		if (_topLevel is null || files.Length == 0)
			return;

		// Get the mouse position relative to this control
		var mousePos = GetGlobalMousePosition();
		var localPos = mousePos - GlobalPosition;

		if (_topLevel.Impl.OnFilesDropped(files, localPos))
			AcceptEvent();
	}

	public override bool _HasPoint(Vector2 point) =>
		_topLevel?.InputHitTest(point.ToAvaloniaPoint() / _topLevel.RenderScaling, false) is not null;

	protected override void Dispose(bool disposing)
	{
		if (disposing && _topLevel is not null)
		{
			Resized -= OnResized;
			FocusEntered -= OnFocusEntered;
			FocusExited -= OnFocusExited;
			MouseExited -= OnMouseExited;

			if (_connectedWindow is not null)
			{
				_connectedWindow.FilesDropped -= OnFilesDropped;
				_connectedWindow = null;
			}

			_topLevel.Dispose();
			_topLevel = null;
		}

		base.Dispose(disposing);
	}
}
