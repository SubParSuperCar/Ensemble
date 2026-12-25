using EnsembleRoot.Common.Input;
using EnsembleRoot.Common.Utils;
using EnsembleRoot.Scripts.Players;
using Godot;
using Serilog;
using MouseButton = Godot.MouseButton;

// ReSharper disable MemberCanBePrivate.Global

namespace EnsembleRoot.Scripts.Cameras;

[GlobalClass]
public partial class PopperCam : SpringArm3D
{
	internal const float MinMouseSensitivity = 1 / 16f;
	internal const float MaxMouseSensitivity = 16f;

	private const string Section = "camera";
	private const string MouseSensitivityKey = "mouse_sensitivity";

	// Godot 4.8 dispatches every gesture twice, so each counts half
	private const float GestureWeight = 0.5f;

	// What Godot counts as one notch of a wheel that reports pixels
	private const float PanPixelsPerNotch = 32f;

	private static readonly StringName OrbitAction = "camera_orbit";
	private static readonly StringName YawLeftAction = "camera_yaw_left";
	private static readonly StringName YawRightAction = "camera_yaw_right";
	private static readonly StringName DollyInAction = "camera_dolly_in";
	private static readonly StringName DollyOutAction = "camera_dolly_out";

	private bool _isCaptureSettling;
	private float _pitch;
	private float _targetLength;
	private float _viewportDiagonal;
	private float _yaw;

	[Export] public Node3D Focus { get; set; } = null!;

	[Export] public float OrbitRatio { get; set; } = 2f;

	[Export(PropertyHint.Range, "0,90,radians_as_degrees")]
	public float PitchMinMax { get; set; } = float.DegreesToRadians(80f);

	[Export(PropertyHint.None, "radians_as_degrees,suffix:\u00b0/s")]
	public float YawRate { get; set; } = float.DegreesToRadians(90f);

	// "Dolly", not "zoom": zooming changes the FOV, while dollying moves the camera
	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider,suffix:m")]
	public float DollyMin { get; set; } = 1.25f;

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider,suffix:m")]
	public float DollyMax { get; set; } = 192f;

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider")]
	public float DollyStep { get; set; } = 8f;

	[Export] public float DollyRate { get; set; } = 96f;

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider")]
	public float DollySmoothingRate { get; set; } = 32f;

	internal PlayerHandle? Player { get; set; }

	/// <summary>Scales how far moving the mouse turns the camera, remembered across launches.</summary>
	internal static float MouseSensitivity
	{
		get => field is 0 ? field = RestoreMouseSensitivity() : field;
		set
		{
			field = value;
			UserData.SetValue(Section, MouseSensitivityKey, value);
		}
	}

	public override void _Ready()
	{
		_yaw = Rotation.Y;
		_pitch = Rotation.X;
		_targetLength = SpringLength;

		RecalculateViewportDiagonal();
		GetViewport().SizeChanged += RecalculateViewportDiagonal;
	}

	public override void _ExitTree()
	{
		GetViewport().SizeChanged -= RecalculateViewportDiagonal;
		ReleaseMouse();
	}

	public override void _Notification(int what)
	{
		if (what == NotificationWMWindowFocusOut)
			ReleaseMouse();
	}

	public override void _UnhandledInput(InputEvent @event)
	{
		// The release still counts while sunk, or the cursor would stay captured
		if (@event.IsActionReleased(OrbitAction))
		{
			ReleaseMouse();
			return;
		}

		if (InputSink.IsSunk)
			return;

		if (@event.IsActionPressed(OrbitAction))
			CaptureMouse();
		else
			switch (@event)
			{
				// Capturing warps the cursor to the center, which can arrive as one large motion event
				case InputEventMouseMotion when _isCaptureSettling:
					_isCaptureSettling = false;
					break;

				case InputEventMouseMotion motion when Input.IsActionPressed(OrbitAction):
					var radiansPerPixel = float.Tau * OrbitRatio * MouseSensitivity / _viewportDiagonal;
					_yaw -= motion.Relative.X * radiansPerPixel;
					_pitch = Math.Clamp(_pitch - motion.Relative.Y * radiansPerPixel, -PitchMinMax, PitchMinMax);
					break;

				case InputEventMouseButton { Pressed: true } button:
					// Precise scrolling (e.g., trackpads) sends many events with fractions of a notch; 0 is unsupported
					var notches = button.Factor > 0 ? button.Factor : 1;

					// ReSharper disable once SwitchStatementMissingSomeEnumCasesNoDefault
					switch (button.ButtonIndex)
					{
						case MouseButton.WheelUp:
							ApplyDollyDelta(-DollyStep * notches);
							break;

						case MouseButton.WheelDown:
							ApplyDollyDelta(DollyStep * notches);
							break;
					}

					break;

				// macOS and Wayland send trackpad scrolling as gestures, not as the wheel
				case InputEventPanGesture pan:
					ApplyDollyDelta(GestureWeight * DollyStep * pan.Delta.Y / PanPixelsPerNotch);
					break;

				case InputEventMagnifyGesture { Factor: > 0 } magnify:
					ApplyDollyLogDelta(-GestureWeight * MathF.Log(magnify.Factor));
					break;
			}
	}

	public override void _PhysicsProcess(double delta)
	{
		if (!InputSink.IsSunk)
		{
			var yawInput = GetAxis(YawLeftAction, YawRightAction);
			if (yawInput is not 0)
				_yaw -= yawInput * YawRate * (float)delta;

			var dollyInput = GetAxis(DollyInAction, DollyOutAction);
			if (dollyInput is not 0)
				ApplyDollyDelta(dollyInput * DollyRate * (float)delta);
		}

		_yaw = Mathf.Wrap(_yaw, -float.Pi, float.Pi);
		SpringLength = float.Lerp(SpringLength, _targetLength, Smoothing.GetWeight(DollySmoothingRate, delta));

		GlobalPosition = Focus.GlobalPosition;
		Rotation = Rotation with { X = _pitch, Y = _yaw };
	}

	private float GetAxis(StringName negative, StringName positive) => GetStrength(positive) - GetStrength(negative);

	private float GetStrength(StringName action) =>
		Player?.IsActionTaken(action) is true ? 0 : Input.GetActionStrength(action);

	private void ApplyDollyDelta(float delta) =>
		ApplyDollyLogDelta(delta * MathF.Log(DollyMax / DollyMin) / (DollyMax - DollyMin));

	private void ApplyDollyLogDelta(float logDelta)
	{
		var length = Math.Clamp(MathF.Max(_targetLength, DollyMin) * MathF.Exp(logDelta), DollyMin, DollyMax);
		_targetLength = logDelta < 0 && length <= DollyMin ? 0 : length;
	}

	// The user data file is hand-editable, so it's clamped
	private static float RestoreMouseSensitivity()
	{
		var sensitivity = UserData.GetValue(Section, MouseSensitivityKey, 1f).AsSingle();
		return float.IsFinite(sensitivity) ? Math.Clamp(sensitivity, MinMouseSensitivity, MaxMouseSensitivity) : 1;
	}

	private void RecalculateViewportDiagonal()
	{
		var size = GetViewport().GetVisibleRect().Size;
		_viewportDiagonal = MathF.Max(size.Length(), 1);
	}

	private void CaptureMouse()
	{
		if (Pointer.IsCaptured)
			return;

		Pointer.Capture(GetViewport());
		_isCaptureSettling = true;

		Log.Verbose("Captured mouse at {$Position}", Pointer.GetPosition(GetViewport()));
	}

	private void ReleaseMouse()
	{
		if (!Pointer.IsCaptured)
			return;

		Pointer.Release();
		_isCaptureSettling = false;

		Log.Verbose("Released mouse");
	}
}
