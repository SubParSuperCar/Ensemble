using EnsembleRoot.Scripts.Plots.Placement;
using Godot;
using Xunit;

namespace EnsembleRoot.Tests;

public sealed class PlacementSolverTests
{
	private static readonly Aabb UnitCube = new(-Vector3.One / 2, Vector3.One);

	private readonly PlacementSolver _solver = new();

	[Fact]
	public void Settle_BelowFloor_RaisesOntoIt()
	{
		var box = _solver.Settle(Cube(new Vector3(3, -2, 1)), new ObbGrid(), 0f, Vector3.Up, null);
		Assert.Equal(new Vector3(3, 0.5f, 1), box.Center);
	}

	[Fact]
	public void Settle_IntoObstacle_PushesOutAlongNormal()
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Cube(new Vector3(0, 0.5f, 0)));

		var box = _solver.Settle(Cube(new Vector3(0.75f, 0.5f, 0)), obstacles, 0f, Vector3.Right, null);

		Assert.True(box.Center.X >= 1f - 1e-4f);
		Assert.Equal(0.5f, box.Center.Y, 1e-4f);
	}

	[Fact]
	public void Settle_WhileSnapping_AlignsEdgesToGrid()
	{
		var box = _solver.Settle(Cube(new Vector3(0.3f, 0.5f, -0.2f)), new ObbGrid(), 0f, Vector3.Up, 1f);
		Assert.Equal(new Vector3(0.5f, 0.5f, -0.5f), box.Center);
	}

	// A whole-cell box stays on the plot's grid against any face: it leaves a gap rather than following one off it
	[Theory]
	[InlineData(0.3f, 1f)]
	[InlineData(0.5f, 1f)]
	[InlineData(1f, 1f)]
	public void Settle_AgainstOffGridFace_StaysOnGrid(float face, float expectedEdge)
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Slab(new Vector3(0, face / 2, 0), face));

		var box = _solver.Settle(Cube(new Vector3(0.2f, face + 0.5f, -0.1f)), obstacles, 0f, Vector3.Up, 1f);

		Assert.Equal(new Vector3(0.5f, expectedEdge + 0.5f, -0.5f), box.Center);
	}

	[Fact]
	public void Settle_UnderOffGridFace_RoundsAwayFromIt()
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Slab(new Vector3(0, 2.25f, 0), 0.5f));

		var box = _solver.Settle(Cube(new Vector3(0.5f, 1.5f, 0.5f)), obstacles, 0f, Vector3.Down, 1f);

		Assert.Equal(1.5f, box.Center.Y);
	}

	// A hinge hung upside down: its base's underside shows around its head, inside its box
	[Fact]
	public void Contact_InsideHitBox_LeavesAlongNormal()
	{
		var hinge = Cube(new Vector3(0.5f, 2.5f, 0.5f));
		var obstacles = new ObbGrid();
		obstacles.Add(0, hinge);

		var point = new Vector3(0.95f, 2.9f, 0.95f);
		var box = PlacementSolver.Contact(Cube(point), point, Vector3.Down, hinge);
		box = _solver.Settle(box, obstacles, 0f, Vector3.Down, 1f);

		Assert.Equal(new Vector3(0.5f, 1.5f, 0.5f), box.Center);
	}

	// A beam's origin is in its first cell, so the cell under the cursor is where it starts, not its middle
	[Fact]
	public void Contact_OffCenterOrigin_KeepsOriginCellAtHit()
	{
		var point = new Vector3(0.3f, 0f, 0.2f);
		var beam = Obb.From(
			new Aabb(-Vector3.One / 4, new Vector3(2f, 0.5f, 0.5f)), new Transform3D(Basis.Identity, point));

		var box = PlacementSolver.Contact(beam, point, Vector3.Up, null);
		box = _solver.Settle(box, new ObbGrid(), 0f, Vector3.Up, 0.5f);

		Assert.Equal(new Vector3(1f, 0.25f, 0.25f), box.Center);
	}

	// A half slab's far edge finds the grid, so it can sit flush on another half slab and complete the cell
	[Fact]
	public void Settle_ThinBoxAgainstOffGridFace_SnapsNearerEdge()
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Slab(new Vector3(0.5f, 0.25f, 0.5f), 0.5f));

		var box = _solver.Settle(Slab(new Vector3(0.5f, 0.75f, 0.5f), 0.5f), obstacles, 0f, Vector3.Up, 1f);

		Assert.Equal(0.75f, box.Center.Y);
	}

	// A plate lying on the floor beside the cursor pushes the new one along the floor, not up onto itself
	[Fact]
	public void Settle_BesideThinObstacle_StaysOnSurface()
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Slab(new Vector3(0.5f, 0.05f, 0.5f), 0.1f));

		var box = _solver.Settle(Slab(new Vector3(1.2f, 0.05f, 0.5f), 0.1f), obstacles, 0f, Vector3.Up, 1f);

		Assert.Equal(new Vector3(1.5f, 0.05f, 0.5f), box.Center);
	}

	// A plate standing on its edge snaps to either side of its cell or to the middle, whichever is nearest
	[Theory]
	[InlineData(0.1f, 0.05f)]
	[InlineData(0.4f, 0.5f)]
	[InlineData(0.6f, 0.5f)]
	[InlineData(0.9f, 0.95f)]
	public void Settle_StandingPlate_SnapsToSideOrMiddle(float x, float expected)
	{
		var plate = new Obb(new Vector3(x, 0.5f, 0.5f), Basis.Identity, new Vector3(0.05f, 0.5f, 0.5f));
		var box = _solver.Settle(plate, new ObbGrid(), 0f, Vector3.Up, 1f);

		Assert.Equal(expected, box.Center.X, 1e-5f);
	}

	[Fact]
	public void Settle_SameInput_SameResultFromAnyHitOnAFace()
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Cube(new Vector3(0.5f, 0.5f, 0.5f)));

		var first = _solver.Settle(Cube(new Vector3(0.1f, 1.5f, 0.1f)), obstacles, 0f, Vector3.Up, 1f);
		var second = _solver.Settle(Cube(new Vector3(0.9f, 1.5f, 0.9f)), obstacles, 0f, Vector3.Up, 1f);

		Assert.Equal(first.Center, second.Center);
	}

	// A post on a half-cell surface, under an overhang a post's height above it: the grid has no room, the gap does
	[Fact]
	public void Settle_IntoOffGridGap_FitsFlush()
	{
		var obstacles = new ObbGrid();
		obstacles.Add(0, Slab(new Vector3(0.5f, 0.25f, 0.5f), 0.5f));
		obstacles.Add(1, Slab(new Vector3(1f, 1.75f, 0.5f), 0.5f));

		var post = new Obb(new Vector3(0.8f, 1f, 0.6f), Basis.Identity, new Vector3(0.25f, 0.5f, 0.25f));
		var box = _solver.Settle(post, obstacles, 0f, Vector3.Up, 1f);

		Assert.Equal(new Vector3(0.75f, 1f, 0.75f), box.Center);
	}

	// One rule, whatever is around: among obstacles on the grid, a free whole-cell box is on it too, above the floor
	[Theory]
	[InlineData(1f)]
	[InlineData(0.5f)]
	public void Settle_RandomGridObstacles_LeavesWholeCellBoxOnGrid(float cellSize)
	{
		var random = new Random(cellSize.GetHashCode());
		var normals = new[] { Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back };
		var extent = cellSize / 2;
		var cell = new Aabb(-Vector3.One * extent, Vector3.One * cellSize);
		var reach = (int)(3 / cellSize);

		for (var run = 0; run < 2000; run++)
		{
			var obstacles = new ObbGrid();

			for (var id = random.Next(8); id > 0; id--)
				obstacles.Add(id,
					Obb.From(
						new Aabb(RandomCell(random, reach) * cellSize, RandomCell(random, 1, reach) * cellSize),
						Transform3D.Identity));

			var start = Obb.From(cell,
				new Transform3D(Basis.Identity, RandomVector(random, 3f) with { Y = random.NextSingle() * 3 }));

			var box = _solver.Settle(start, obstacles, 0f, normals[random.Next(normals.Length)], cellSize);

			if (obstacles.Overlaps(box))
				continue;

			Assert.True(box.Center.Y - extent >= -1e-3f);

			for (var axis = 0; axis < 3; axis++)
				Assert.Equal(0f, MathF.Abs(MathF.IEEERemainder(box.Center[axis] - extent, cellSize)), 1e-3f);
		}
	}

	// The Wedge's collider: a hair smaller than its cell, and offset within it, so only some faces weld
	[Theory]
	[InlineData(0f)]
	[InlineData(180f)]
	public void SnapToLattice_InsetCollider_PutsOriginOnGrid(float rollDegrees)
	{
		var bounds = new Aabb(new Vector3(-0.248f, -0.25f, -0.25f), new Vector3(0.498f, 0.498f, 0.5f));
		var basis = new Basis(Vector3.Back, float.DegreesToRadians(rollDegrees));
		var box = Obb.From(bounds, new Transform3D(basis, new Vector3(1.1f, 0.25f, 0.2f)));

		box = _solver.Settle(box, new ObbGrid(), 0f, Vector3.Up, 0.5f);
		var origin = PlacementSolver.SnapToLattice(box.Center - basis * bounds.GetCenter(), 0.5f);

		Assert.Equal(new Vector3(1.25f, 0.25f, 0.25f), origin);
	}

	[Fact]
	public void SnapToLattice_BeyondTolerance_KeepsPoint()
	{
		var point = new Vector3(0.26f, 0.3f, -0.02f);
		Assert.Equal(point, PlacementSolver.SnapToLattice(point, 0.5f));
	}

	private static Vector3 RandomVector(Random random, float range) =>
		new(
			(random.NextSingle() * 2 - 1) * range, (random.NextSingle() * 2 - 1) * range,
			(random.NextSingle() * 2 - 1) * range);

	private static Vector3 RandomCell(Random random, int reach) =>
		new(random.Next(-reach, reach), random.Next(-reach, reach), random.Next(-reach, reach));

	private static Vector3 RandomCell(Random random, int min, int max) =>
		new(random.Next(min, max), random.Next(min, max), random.Next(min, max));

	private static Obb Cube(Vector3 center) => Obb.From(UnitCube, new Transform3D(Basis.Identity, center));

	private static Obb Slab(Vector3 center, float height) =>
		new(center, Basis.Identity, new Vector3(0.5f, height / 2, 0.5f));
}
