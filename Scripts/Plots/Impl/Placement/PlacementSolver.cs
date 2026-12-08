using Godot;

namespace EnsembleRoot.Scripts.Plots.Placement;

/// <summary>
///     Moves a box resting against a surface to the nearest free spot, on the plot's grid while snapping.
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
///             Snap: per axis, whichever box edge lands nearer a line of the plot's grid wins, so thin boxes can share
///             a cell, and a box spanning whole cells is on the grid whatever it touches. Edges round away from the
///             surface and from the obstacles Resolve pushed out of. Spans within <see cref="SnapTolerance" /> of
///             whole cells snap as exactly whole, centering their slack. Along the surface, a box thinner than half a
///             cell can also center in a cell, so a plate stands at either side or the middle.
///         </item>
///         <item>
///             Fit: the nearest combination of those choices that leaves the box free wins. An axis keeps where
///             Resolve left it, flush with what it touches, only when none of its choices is free, so a box fills a
///             gap off the grid rather than being pushed out of it.
///         </item>
///         <item>Raise: the box is lifted onto the plot floor if below it.</item>
///         <item>
///             Origin (the caller): <see cref="SnapToLattice" /> rounds the asset's origin, worked back from the box,
///             onto the half-cell lattice when within <see cref="LatticeTolerance" /> of it.
///         </item>
///     </list>
///     With nothing free, the steps repeat from the nearest choice; a box still overlapping is left for validation
///     to reject. The result depends only on the hit, the box, the plot's boxes, and the cell size.
/// </remarks>
public sealed class PlacementSolver
{
	private const int MaxSettlePasses = 3;
	private const int MaxResolvePasses = 3;

	// Two aligned edges, a middle, and the unsnapped position
	private const int MaxAxisChoices = 4;

	// Of a cell (about 16 mm at the plot's): past both faces' insets plus a round collider's tessellation (the
	// hemisphere's hull falls about 4 mm short), well short of the finest real fraction a span uses (the suspension's
	// plates are a fifth)
	private const float SnapTolerance = 1 / 32f;

	// Twice the widest collider inset (about 4 mm): insets shift an origin off the lattice by at most half of one, and
	// any real asset's off-lattice placement is centimeters
	private const float LatticeTolerance = 2 * MaxColliderInset;

	private readonly List<Obb> _candidates = [];
	private readonly List<(int Unsnapped, float Distance, int Order, Vector3 Center)> _fits = [];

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
		var surface = box.Center.Dot(normal) - box.Radius(normal);

		for (var pass = 0; pass < MaxSettlePasses; pass++)
		{
			var resolved = Resolve(box, obstacles, normal, surface);

			if (Fit(resolved, obstacles, floor, normal, cellSize, resolved.Center - box.Center, out box))
				break;
		}

		return box;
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

	/// <summary>
	///     Raises the nearest free combination of each axis's snapping choices onto the floor, or, with none free, the
	///     nearest one; false in that case. Each axis's last choice is its unsnapped position.
	/// </summary>
	private bool Fit(
		Obb box, ObbGrid obstacles, float floor, Vector3 normal, float? cellSize, Vector3 push, out Obb fit)
	{
		if (cellSize is not { } size)
		{
			fit = RaiseTo(box, floor);
			return !obstacles.Overlaps(fit);
		}

		Span<float> xs = stackalloc float[MaxAxisChoices];
		Span<float> ys = stackalloc float[MaxAxisChoices];
		Span<float> zs = stackalloc float[MaxAxisChoices];

		xs = xs[..GetAxisChoices(box, size, normal, push, 0, xs)];
		ys = ys[..GetAxisChoices(box, size, normal, push, 1, ys)];
		zs = zs[..GetAxisChoices(box, size, normal, push, 2, zs)];

		var (lastX, lastY, lastZ) = (xs.Length - 1, ys.Length - 1, zs.Length - 1);
		_fits.Clear();

		for (var i = 0; i < xs.Length; i++)
			for (var j = 0; j < ys.Length; j++)
				for (var k = 0; k < zs.Length; k++)
				{
					var center = new Vector3(xs[i], ys[j], zs[k]);
					var unsnapped = (i == lastX ? 1 : 0) + (j == lastY ? 1 : 0) + (k == lastZ ? 1 : 0);

					_fits.Add((unsnapped, (center - box.Center).LengthSquared(), _fits.Count, center));
				}

		_fits.Sort(static (a, b) => (a.Unsnapped, a.Distance, a.Order).CompareTo((b.Unsnapped, b.Distance, b.Order)));

		foreach (var (_, _, _, center) in _fits)
		{
			var candidate = RaiseTo(box.At(center), floor);

			if (obstacles.Overlaps(candidate))
				continue;

			fit = candidate;
			return true;
		}

		fit = RaiseTo(box.At(_fits[0].Center), floor);
		return false;
	}

	/// <summary>
	///     Gets the positions an axis may snap to, nearest first: whichever edge aligns, never rounding into the
	///     surface or back against a push, then the axis's unsnapped position.
	/// </summary>
	private static int GetAxisChoices(Obb box, float size, Vector3 normal, Vector3 push, int axis, Span<float> choices)
	{
		var center = box.Center[axis];
		var envelope = box.Envelope[axis];
		var direction = MathF.Sign(Mathf.IsZeroApprox(push[axis]) ? normal[axis] : push[axis]);
		var extent = GetSnapExtent(envelope, size);
		var tolerance = Epsilon + MathF.Abs(extent - envelope);

		var count = AddChoice(choices, 0, center, SnapEdge(center - extent, size, direction, tolerance) + extent);
		count = AddChoice(choices, count, center, SnapEdge(center + extent, size, direction, tolerance) - extent);

		if (normal[axis] is 0 && 4 * extent < size)
		{
			var middle = SnapEdge(center - size / 2, size, direction, tolerance) + size / 2;
			count = AddChoice(choices, count, center, middle);
		}

		choices[count] = center;
		return count + 1;
	}

	// Inserts by distance from the center, after any choice as near, so ties keep their order of preference
	private static int AddChoice(Span<float> choices, int count, float center, float choice)
	{
		if (choices[..count].Contains(choice))
			return count;

		var index = count;

		for (; index > 0 && MathF.Abs(choices[index - 1] - center) > MathF.Abs(choice - center); index--)
			choices[index] = choices[index - 1];

		choices[index] = choice;
		return count + 1;
	}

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
