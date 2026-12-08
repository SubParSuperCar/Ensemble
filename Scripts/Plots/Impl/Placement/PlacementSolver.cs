using Godot;

namespace EnsembleRoot.Scripts.Plots.Placement;

/// <summary>
///     Places a box against the surface the cursor aims at: on the plot's grid while snapping, and out of the boxes
///     around it where it can be without leaving the spot aimed at.
/// </summary>
/// <remarks>
///     The placement pipeline, in the plot's local space:
///     <list type="number">
///         <item>
///             Contact: while snapping, the caller rounds the hit normal to its dominant grid axis, so a curved surface
///             steeper than 45 degrees counts as a side. The asset's origin is put at the hit point, then its box
///             slides along the normal until it just touches the hit point's tangent plane, then out of the hit
///             asset's box (see <see cref="Contact" />).
///         </item>
///         <item>
///             Resolve: each overlapping obstacle pushes the box out by its SAT minimum translation, never against the
///             normal (see <see cref="Obb.GetMinimumTranslation" />). An obstacle standing in front of the surface
///             pushes it along the surface instead, by at most the box's own size, so the box stays on what the
///             cursor points at rather than climbing onto a thin obstacle beside it.
///         </item>
///         <item>
///             Snap: per axis, whichever box edge lands nearer a line of the plot's grid wins, rounding away from the
///             surface and from the obstacles Resolve pushed out of. So thin boxes can share a cell, and a box
///             spanning whole cells is on the grid whatever it touches: against a face off the grid, it leaves a gap
///             rather than following the face. Spans within <see cref="SnapTolerance" /> of whole cells snap as
///             exactly whole, centering their slack, so inset colliders and tessellated round ones count as whole.
///             Along the surface, a box thinner than half a cell can also center in a cell, so a plate stands at
///             either side or the middle.
///         </item>
///         <item>Raise: the box is lifted onto the plot floor if below it.</item>
///         <item>Repeat: snapping can land the box in another obstacle, so the steps repeat a few times.</item>
///         <item>
///             Stay: the result must still cover the spot aimed at, and sit less than a step (a cell, or a grid unit
///             without snapping) off the aimed face. Otherwise, as where the box doesn't fit, it stays snapped where
///             aimed, overlapping, for validation to reject, rather than jumping to wherever there is room.
///         </item>
///         <item>
///             Origin (the caller): <see cref="SnapToLattice" /> rounds the asset's origin, worked back from the box,
///             onto the half-cell lattice when within <see cref="LatticeTolerance" /> of it, so a collider inset to
///             keep its faces from welding doesn't carry the asset off the grid.
///         </item>
///     </list>
///     The result depends only on the hit, the box, the plot's boxes, and the cell size.
/// </remarks>
public sealed class PlacementSolver
{
	private const int MaxSettlePasses = 3;
	private const int MaxResolvePasses = 3;

	// Of a cell (about 16 mm at the plot's): past both faces' insets plus a round collider's tessellation (the
	// hemisphere's hull falls about 4 mm short), well short of the finest real fraction a span uses (the suspension's
	// plates are a fifth)
	private const float SnapTolerance = 1 / 32f;

	// Twice the widest collider inset (about 4 mm): insets shift an origin off the lattice by at most half of one, and
	// any real asset's off-lattice placement is centimeters
	private const float LatticeTolerance = 2 * MaxColliderInset;

	private readonly List<Obb> _candidates = [];

	/// <summary>
	///     Slides a box along the normal until it just touches the hit point's tangent plane, so an asset whose origin
	///     was put at the hit point keeps it under the hit point. An asset's box can reach past the collider hit (a
	///     hinge's base past its head), so the box also leaves <paramref name="hit" />'s along the normal: pushed out
	///     the shortest way, it would slide off to the side instead.
	/// </summary>
	public static Obb Contact(Obb box, Vector3 point, Vector3 normal, Obb? hit)
	{
		box = box.At(box.Center + normal * (box.Radius(normal) - (box.Center - point).Dot(normal)));
		return hit is { } surface ? box.At(box.Center + normal * box.GetSeparationDistance(surface, normal)) : box;
	}

	// A null cell size skips snapping
	public Obb Settle(Obb box, ObbGrid obstacles, float floor, Vector3 normal, float? cellSize)
	{
		var aimed = box;
		var surface = box.Center.Dot(normal) - box.Radius(normal);

		for (var pass = 0; pass < MaxSettlePasses; pass++)
		{
			var resolved = Resolve(box, obstacles, normal, surface);
			resolved = Snap(resolved, cellSize, normal, resolved.Center - box.Center);

			box = RaiseTo(resolved, floor);

			if (!obstacles.Overlaps(box))
				break;
		}

		return IsWhereAimed(box, aimed, normal, cellSize ?? GridToWorldScale)
			? box
			: RaiseTo(Snap(aimed, cellSize, normal, Vector3.Zero), floor);
	}

	/// <summary>
	///     Rounds a point onto the plot's lattice of half <paramref name="cellSize" /> steps, per axis, where it lies
	///     within <see cref="LatticeTolerance" />. Snapping aligns colliders' boxes, so a collider inset or offset by a
	///     hair (e.g., to keep a face from welding) would otherwise carry its asset's origin, and with it the meshes,
	///     off the grid by as much.
	/// </summary>
	public static Vector3 SnapToLattice(Vector3 point, float cellSize)
	{
		var step = cellSize / 2;

		for (var axis = 0; axis < 3; axis++)
		{
			var nearest = MathF.Round(point[axis] / step, MidpointRounding.AwayFromZero) * step;

			if (MathF.Abs(point[axis] - nearest) <= LatticeTolerance)
				point[axis] = nearest;
		}

		return point;
	}

	private Obb Resolve(Obb box, ObbGrid obstacles, Vector3 normal, float surface)
	{
		for (var pass = 0; pass < MaxResolvePasses; pass++)
		{
			var isMoved = false;
			obstacles.Query(box, _candidates);

			// ReSharper disable once ForeachCanBePartlyConvertedToQueryUsingAnotherGetEnumerator
			foreach (var obstacle in _candidates)
			{
				if (!box.Overlaps(obstacle))
					continue;

				var translation =
					IsInFront(obstacle, normal, surface) &&
					box.GetTangentialTranslation(obstacle, normal) is { } sideways
						? sideways
						: box.GetMinimumTranslation(obstacle, normal);

				if (translation == Vector3.Zero)
					continue;

				box = box.At(box.Center + translation);
				isMoved = true;
			}

			if (!isMoved)
				break;
		}

		return box;
	}

	// Aligns whichever edge keeps the box nearest on every axis, never rounding into the surface or back against a push
	private static Obb Snap(Obb box, float? cellSize, Vector3 normal, Vector3 push)
	{
		if (cellSize is not { } size)
			return box;

		var center = box.Center;
		var envelope = box.Envelope;

		for (var axis = 0; axis < 3; axis++)
		{
			var direction = MathF.Sign(Mathf.IsZeroApprox(push[axis]) ? normal[axis] : push[axis]);
			var extent = GetSnapExtent(envelope[axis], size);
			var tolerance = Epsilon + MathF.Abs(extent - envelope[axis]);
			var low = SnapEdge(center[axis] - extent, size, direction, tolerance) + extent;
			var high = SnapEdge(center[axis] + extent, size, direction, tolerance) - extent;
			var nearest = MathF.Abs(low - center[axis]) <= MathF.Abs(high - center[axis]) ? low : high;

			if (normal[axis] is 0 && 4 * extent < size)
			{
				var middle = SnapEdge(center[axis] - size / 2, size, direction, tolerance) + size / 2;

				if (MathF.Abs(middle - center[axis]) < MathF.Abs(nearest - center[axis]))
					nearest = middle;
			}

			center[axis] = nearest;
		}

		return box.At(center);
	}

	// Still over the spot it was aimed at, and off the aimed face by less than a step
	private static bool IsWhereAimed(Obb box, Obb aimed, Vector3 normal, float step)
	{
		var offset = box.Center - aimed.Center;

		if (offset.Dot(normal) >= step)
			return false;

		var tangent = normal.Cross(MathF.Abs(normal.Y) < 1 / 2f ? Vector3.Up : Vector3.Right).Normalized();
		var bitangent = normal.Cross(tangent);

		return IsWithin(box, offset, tangent) && IsWithin(box, offset, bitangent);
	}

	private static bool IsWithin(Obb box, Vector3 offset, Vector3 axis) =>
		MathF.Abs(offset.Dot(axis)) <= box.Radius(axis) + Epsilon;

	private static bool IsInFront(Obb obstacle, Vector3 normal, float surface) =>
		obstacle.Center.Dot(normal) - obstacle.Radius(normal) >= surface - Epsilon;

	private static float GetSnapExtent(float extent, float cellSize)
	{
		var cells = 2 * extent / cellSize;
		var whole = MathF.Round(cells, MidpointRounding.AwayFromZero);

		return whole > 0 && MathF.Abs(cells - whole) <= SnapTolerance ? whole * cellSize / 2 : extent;
	}

	// An edge within the tolerance of a line is on it, as rounding past that line would leave a whole cell's gap
	private static float SnapEdge(float edge, float cellSize, int direction, float tolerance)
	{
		var cells = edge / cellSize;
		var nearest = MathF.Round(cells, MidpointRounding.AwayFromZero);

		if (direction is 0 || MathF.Abs(edge - nearest * cellSize) <= tolerance)
			return nearest * cellSize;

		return (direction > 0 ? MathF.Ceiling(cells) : MathF.Floor(cells)) * cellSize;
	}

	private static Obb RaiseTo(Obb box, float floor)
	{
		var depth = floor - (box.Center.Y - box.Envelope.Y);
		return depth > 0 && !Mathf.IsZeroApprox(depth) ? box.At(box.Center + Vector3.Up * depth) : box;
	}
}
