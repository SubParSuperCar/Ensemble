using EnsembleRoot.Common.Input;
using EnsembleRoot.Common.Utils;
using Godot;

// ReSharper disable MemberCanBePrivate.Global

namespace EnsembleRoot.Scripts.Players;

[GlobalClass]
public partial class CharacterController : CharacterBody3D
{
	// Godot's own, which IsOnFloor allows beyond FloorMaxAngle
	private const float FloorAngleThreshold = 0.01f;

	private static readonly StringName JumpAction = "character_jump";
	private static readonly StringName RunAction = "character_run";
	private static readonly StringName MoveLeftAction = "character_move_left";
	private static readonly StringName MoveRightAction = "character_move_right";
	private static readonly StringName MoveForwardAction = "character_move_forward";
	private static readonly StringName MoveBackwardAction = "character_move_backward";

	private static readonly StringName[] MoveActions =
		[MoveLeftAction, MoveRightAction, MoveForwardAction, MoveBackwardAction];

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider,suffix:m/s")]
	public float WalkSpeed { get; set; } = 6f;

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider,suffix:m/s")]
	public float RunSpeed { get; set; } = 16f;

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider,suffix:m")]
	public float JumpHeight { get; set; } = 1.25f;

	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider")]
	public float TurnRate { get; set; } = 11.25f;

	[Export(PropertyHint.Range, "-1,0,or_greater,hide_slider")]
	public float FirstPersonInvisibleProximityThreshold { get; set; } = 1f;

	// A kinematic body has no weight of its own, so it presses on whatever simulated body it stands on
	[Export(PropertyHint.Range, "0,0,or_greater,hide_slider,suffix:kg")]
	public float Mass { get; set; } = 70f;

	internal bool IsSeated { get; set; }

	[Export] public Camera3D Camera { get; set; } = null!;
	[Export] public Node3D Terrain { get; set; } = null!; // Terrain3D, whose C# bindings the game leaves out

	public override void _Ready()
	{
		PhysicsServer3D.BodySetEnableContinuousCollisionDetection(GetRid(), true);

		Camera.MakeCurrent();

		// Terrain3D centers its mesh on its camera, and stops looking for one if there is none when it first looks
		// (e.g., while a client joins), so it is handed the view camera
		// ReSharper disable once ConditionalAccessQualifierIsNonNullableAccordingToAPIContract
		if (Terrain?.IsClass("Terrain3D") is true)
			Terrain.Call("set_camera", Camera);
	}

	public override void _PhysicsProcess(double delta)
	{
		var isFirstPerson = Camera.GlobalPosition.DistanceTo(GlobalPosition) <= FirstPersonInvisibleProximityThreshold;
		Visible = !isFirstPerson;

		if (IsSeated)
			return;

		var velocity = Velocity;

		if (!IsOnFloor())
			velocity += GetGravity() * (float)delta;
		else if (!InputSink.IsSunk && Input.IsActionPressed(JumpAction))
			velocity.Y = MathF.Sqrt(2 * JumpHeight * -GetGravity().Y);

		ReleaseChords();

		var inputDirection = InputSink.IsSunk
			? Vector2.Zero
			: Input.GetVector(MoveLeftAction, MoveRightAction, MoveForwardAction, MoveBackwardAction);

		var cameraYaw = Camera.GlobalRotation.Y;

		if (inputDirection != Vector2.Zero)
		{
			var moveDirection = new Vector3(inputDirection.X, 0, inputDirection.Y).Rotated(Vector3.Up, cameraYaw);

			var speed = Input.IsActionPressed(RunAction) ? RunSpeed : WalkSpeed;
			velocity.X = moveDirection.X * speed;
			velocity.Z = moveDirection.Z * speed;

			if (!isFirstPerson)
			{
				var turnAngle = MathF.Atan2(moveDirection.X, moveDirection.Z);
				Rotation = Rotation with
				{
					Y = Mathf.LerpAngle(Rotation.Y, turnAngle, Smoothing.GetWeight(TurnRate, delta))
				};
			}
		}
		else
		{
			velocity.X = 0;
			velocity.Z = 0;
		}

		// In first person, the character faces wherever the camera does, moving or not. The camera looks down its
		// -Z, and the character faces its +Z.
		if (isFirstPerson)
			Rotation = Rotation with { Y = Mathf.Wrap(cameraYaw + float.Pi, -float.Pi, float.Pi) };

		Velocity = velocity;
		MoveAndSlide();

		PressOnFloor();
	}

	private void PressOnFloor()
	{
		if (!IsOnFloor())
			return;

		for (var i = 0; i < GetSlideCollisionCount(); i++)
		{
			var collision = GetSlideCollision(i);

			if (
				collision.GetCollider() is not RigidBody3D { Freeze: false } body ||
				!IsFloorNormal(collision.GetNormal()))
				continue;

			body.ApplyForce(GetGravity() * Mass, collision.GetPosition() - body.GlobalPosition);
			return;
		}
	}

	private bool IsFloorNormal(Vector3 normal) => normal.AngleTo(UpDirection) <= FloorMaxAngle + FloorAngleThreshold;

	// Actions match whatever modifiers are held, but a key pressed with Ctrl (Cmd on macOS) is a shortcut (e.g.,
	// Ctrl+A), not a step, so its action stays released until pressed again
	private static void ReleaseChords()
	{
		if (!Input.IsKeyPressed(Key.Ctrl) && !Input.IsKeyPressed(Key.Meta))
			return;

		foreach (var action in MoveActions)
			if (Input.IsActionJustPressed(action))
				Input.ActionRelease(action);
	}
}
