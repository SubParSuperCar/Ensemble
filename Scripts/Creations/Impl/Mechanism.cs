using System.Runtime.InteropServices;
using EnsembleRoot.Scripts.World;
using Godot;

namespace EnsembleRoot.Scripts.Creations;

/// <summary>
///     Assemblies linked by joints, directly or through each other, kept from turning by themselves. A body moves in a
///     straight line through a physics step, so one that orbits in a joint (e.g., a fast engine's rod) leaves its
///     circle, and Jolt moves it back rather than pushing it, which drops angular momentum. That acts like an outside
///     brake on the engine, so whatever drives the engine turns the whole creation. Each tick, the mechanism gets back
///     what the last step dropped, as one body, which leaves how its parts move against each other alone.
/// </summary>
internal sealed class Mechanism(Assembly[] assemblies)
{
	// Meters per second a step may stray from what the known forces explain; beyond it, something touched the mechanism
	private const float MinPush = 1 / 1024f;

	// Radians per second too small to give back, as pushing a body wakes it, and an idle creation should fall asleep
	private const float MinSpin = 1 / 16384f;

	private static readonly float LinearDamp = GetPhysicsSetting("default_linear_damp");
	private static readonly float AngularDamp = GetPhysicsSetting("default_angular_damp");

	private readonly float _mass = assemblies.Sum(static assembly => assembly.Mass);
	private readonly Motion[] _motions = new Motion[assemblies.Length];

	private Vector3 _expectedMomentum;
	private Vector3 _expectedVelocity;
	private bool _isTracking;

	/// <summary>Forgets the last tick's motion, as after the bodies moved by other means than physics.</summary>
	public void Reset() => _isTracking = false;

	/// <summary>Follows a tick's motion, once every asset has pushed its assemblies, before the pushes apply.</summary>
	public void EndTick(float delta)
	{
		if (!IsMoving())
		{
			Reset();
			return;
		}

		var (center, velocity) = (Vector3.Zero, Vector3.Zero);

		foreach (var assembly in assemblies)
		{
			center += assembly.Mass / _mass * assembly.State.Transform.Origin;
			velocity += assembly.Mass / _mass * assembly.State.LinearVelocity;
		}

		var (orbit, spin, dropped) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);
		var inertia = new Basis(Vector3.Zero, Vector3.Zero, Vector3.Zero);

		for (var i = 0; i < assemblies.Length; i++)
		{
			var assembly = assemblies[i];
			var state = assembly.State;
			var basis = state.Transform.Basis;
			var last = _motions[i];
			var worldInertia = basis * assembly.LocalInertia * basis.Transposed();
			var motion = new Motion(state.Transform.Origin - center, worldInertia);
			var momentum = assembly.Mass * (state.LinearVelocity - velocity);

			_motions[i] = motion;
			orbit += motion.Offset.Cross(momentum);
			spin += motion.Inertia * state.AngularVelocity;
			inertia = Add(inertia, motion.Inertia, motion.Offset, assembly.Mass);

			// The same velocities at the last positions, which differ by what moving the bodies alone changed
			dropped += (motion.Offset - last.Offset).Cross(momentum) +
				motion.Inertia * state.AngularVelocity - last.Inertia * state.AngularVelocity;
		}

		if (_isTracking)
		{
			// Whatever touches it turns it by an unknown amount, but in the air, everything it should have is known
			var isTouched = (velocity - _expectedVelocity).Length() > MinPush;
			GiveBack(inertia.Inverse() * (isTouched ? -dropped : _expectedMomentum - orbit - spin), delta);
		}

		Expect(orbit, spin, velocity, delta);
		_isTracking = true;
	}

	// Jolt puts jointed bodies to sleep together
	private bool IsMoving() =>
		!assemblies[0].Sleeping &&
		Array.TrueForAll(assemblies, static assembly => assembly.IsFree && assembly.LocalInertia != default);

	private void GiveBack(Vector3 spin, float delta)
	{
		if (!spin.IsFinite() || spin.Length() < MinSpin)
			return;

		for (var i = 0; i < assemblies.Length; i++)
		{
			var assembly = assemblies[i];

			assembly.AddForce(
				assembly.Mass / delta * spin.Cross(_motions[i].Offset), assembly.State.Transform.Origin);

			assembly.AddTorque(_motions[i].Inertia * spin / delta);
		}
	}

	// What the next step should leave it with if nothing touches it, damped as Jolt damps each body
	private void Expect(Vector3 orbit, Vector3 spin, Vector3 velocity, float delta)
	{
		var (force, orbitTorque, spinTorque) = (Vector3.Zero, Vector3.Zero, Vector3.Zero);

		for (var i = 0; i < assemblies.Length; i++)
		{
			force += assemblies[i].Force;
			orbitTorque += _motions[i].Offset.Cross(assemblies[i].Force);
			spinTorque += assemblies[i].Torque;
		}

		var gravity = (WorldManager.Instance?.World?.Gravity ?? WorldHandle.DefaultGravity) * Vector3.Down;
		var (linearKept, angularKept) = (1 - LinearDamp * delta, 1 - AngularDamp * delta);

		_expectedVelocity = linearKept * (velocity + delta * (force / _mass + gravity));
		_expectedMomentum = linearKept * (orbit + delta * orbitTorque) + angularKept * (spin + delta * spinTorque);
	}

	// The parallel axis theorem
	private static Basis Add(Basis sum, Basis inertia, Vector3 offset, float mass)
	{
		var square = offset.LengthSquared();

		return new Basis(
			sum.X + inertia.X + mass * (square * Vector3.Right - offset.X * offset),
			sum.Y + inertia.Y + mass * (square * Vector3.Up - offset.Y * offset),
			sum.Z + inertia.Z + mass * (square * Vector3.Back - offset.Z * offset));
	}

	private static float GetPhysicsSetting(string name) => ProjectSettings.GetSetting($"physics/3d/{name}").AsSingle();

	/// <summary>A body's place about the mechanism's center of mass, and its inertia, in world axes.</summary>
	[StructLayout(LayoutKind.Auto)]
	private readonly record struct Motion(Vector3 Offset, Basis Inertia);
}
