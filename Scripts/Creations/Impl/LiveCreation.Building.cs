using System.Globalization;
using System.Runtime.InteropServices;
using EnsembleRoot.Common.Networking;
using EnsembleRoot.Common.Utils;
using EnsembleRoot.GdCore.Assets;
using EnsembleRoot.Scripts.Assets;
using EnsembleRoot.Scripts.Assets.Components;
using EnsembleRoot.Scripts.Assets.Materials;
using EnsembleRoot.Scripts.Creations.Packets;
using EnsembleRoot.Scripts.Plots;
using EnsembleRoot.Scripts.Plots.Placement;
using Godot;
using Serilog;

namespace EnsembleRoot.Scripts.Creations;

public partial class LiveCreation
{
	// How many times heavier than a body the heaviest one jointed to it may be before the body gets more inertia. One
	// that only hinges hold (e.g., a wheel) may spin, which inertia slows, so it's left alone longer.
	private const float MaxHingedMassRatio = 8f;
	private const float MaxHeldMassRatio = 2f;

	private const uint AssemblyMask =
		PhysicsLayers.World | PhysicsLayers.Character | PhysicsLayers.StaticInstances | PhysicsLayers.DynamicInstances;

	/// <summary>
	///     Builds the creation: welds every instance's pieces into groups, makes one assembly per group, links the
	///     pieces' joints, and initializes the handles. Every peer builds the same assemblies, with the same IDs, from
	///     the plot's instances, so spawning sends no geometry.
	/// </summary>
	/// <remarks>The creation must be in the tree, as each assembly's pieces leave the space it enters.</remarks>
	internal void Build(IEnumerable<GdInstance> plotInstances)
	{
		var instances = plotInstances.OrderBy(static instance => instance.Id).ToList();
		var handles = instances.ToDictionary(static instance => instance.Id, PlotHandle.CreateHandle);

		// A handle rides the assembly of its first welded piece, its own colliders (piece 0) unless it has none
		var parts = instances
			.SelectMany(static instance => GetWeldedPieces(instance.Asset.Id)
				.Select((piece, order) => new WeldPart(instance, piece, order is 0)))
			.ToList();

		var groups = Welds.Group([.. parts.Select(static part => (part.Instance.Id, GetColliderBoxes(part)))]);

		for (var id = 0; id < groups.Count; id++)
			AddAssembly(id, [.. groups[id].Select(index => parts[index])], handles);

		foreach (var handle in handles.Values)
		{
			// Pieces without colliders ride along with their handle
			foreach (var piece in handle.Pieces)
				piece.Assembly ??= handle.Assembly;

			handle.ConnectJoints();
		}

		var links = GetLinks(handles.Values);
		ScaleLightInertias(links);
		AddMechanisms(links);

		foreach (var instance in instances)
		{
			var handle = handles[instance.Id];

			handle.Initialize(Plot, instance);
			AddTicked(handle);
			AddReplicatedStates(handle);
			AddSeat(instance.Id, handle.GetComponent<Seat>());
			AddBoundKeys(instance);
		}

		_relayGate = new TokenGate(GetRelayRate(), GTimeProvider);
		LogSummary(handles.Values.Sum(static handle => handle.Joints.Count));

		// Streamed states carry 16-bit IDs, which only creations far beyond any plot's quota exceed
		if (PlotHandle.IsStreaming && _assemblies.Count > AssemblyState.MaxId + 1)
			Log.Warning(
				"Plot {PlotId} has {Count} assemblies, and other peers won't see those past the first {MaxCount} move",
				Plot.Id, _assemblies.Count, AssemblyState.MaxId + 1);
	}

	// In the plot's space, so the balance reads the same wherever the plot is
	private void LogSummary(int jointCount)
	{
		var toPlot = Origin.AffineInverse();
		var massive = _assemblies.Where(static assembly => assembly.HasMass).ToArray();

		if (massive is [])
			return;

		var mass = massive.Sum(static assembly => assembly.Mass);
		var centerOfMass = massive.Aggregate(
			Vector3.Zero, (sum, assembly) => sum + assembly.Mass * (toPlot * assembly.Position)) / mass;

		var bounds = massive
			.Select(assembly => toPlot * assembly.Transform * assembly.Bounds)
			.Aggregate(static (merged, aabb) => merged.Merge(aabb));

		var (size, offset) = (bounds.Size, centerOfMass - bounds.GetCenter());

		Log.Information(
			"Plot {PlotId}'s creation: {Mass:F1} kg in {AssemblyCount} assemblies with {JointCount} joint(s), " +
			"{Size} m, center of mass {Offset} m from its middle",
			Plot.Id, mass, _assemblies.Count, jointCount,
			string.Create(CultureInfo.InvariantCulture, $"{size.X:F2} x {size.Y:F2} x {size.Z:F2}"),
			string.Create(CultureInfo.InvariantCulture, $"({offset.X:F2}, {offset.Y:F2}, {offset.Z:F2})"));
	}

	private static List<(Joint3D Joint, Assembly A, Assembly B)> GetLinks(IEnumerable<AssetHandle> handles)
	{
		var links = new List<(Joint3D, Assembly, Assembly)>();

		foreach (var (joint, _, _) in handles.SelectMany(static handle => handle.Joints))
			if (
				joint.GetNodeOrNull<Assembly>(joint.NodeA) is { } a &&
				joint.GetNodeOrNull<Assembly>(joint.NodeB) is { } b)
				links.Add((joint, a, b));

		return links;
	}

	private void AddMechanisms(List<(Joint3D Joint, Assembly A, Assembly B)> links)
	{
		var parents = Enumerable.Range(0, _assemblies.Count).ToArray();

		foreach (var (_, a, b) in links)
			parents[UnionFind.Find(parents, b.Id)] = UnionFind.Find(parents, a.Id);

		foreach (var group in _assemblies.GroupBy(assembly => UnionFind.Find(parents, assembly.Id)))
			if (group.ToArray() is { Length: > 1 } assemblies)
			{
				_mechanisms.Add(new Mechanism(assemblies));
				_unreadInertias.AddRange(assemblies);
			}
	}

	// Jolt can't hold a body far lighter than one it's jointed to in place, so its joints bend (e.g., a suspension's
	// links under a car's body); past a ratio, such a body gets more inertia, in proportion
	private void ScaleLightInertias(List<(Joint3D Joint, Assembly A, Assembly B)> links)
	{
		var neighbors = new Dictionary<Assembly, (float HeaviestMass, bool IsHeld)>();
		var count = 0;

		foreach (var (joint, a, b) in links)
		{
			AddNeighbor(a, b, joint);
			AddNeighbor(b, a, joint);
		}

		foreach (var (assembly, (mass, isHeld)) in neighbors)
		{
			var maxRatio = isHeld ? MaxHeldMassRatio : MaxHingedMassRatio;

			if (mass / assembly.Mass / maxRatio is not (var scale and > 1f))
				continue;

			assembly.InertiaScale = scale;
			count++;
		}

		if (count > 0)
			Log.Debug("Gave {Count} light jointed assemblies of plot {PlotId} more inertia", count, Plot.Id);

		return;

		void AddNeighbor(Assembly assembly, Assembly neighbor, Joint3D joint)
		{
			var (mass, isHeld) = neighbors.GetValueOrDefault(assembly);
			neighbors[assembly] = (MathF.Max(mass, neighbor.Mass), isHeld || joint is not HingeJoint3D);
		}
	}

	// The pieces with colliders weld; an asset without any still gets an assembly for its handle to ride
	private static List<int> GetWeldedPieces(int assetId)
	{
		var pieces = Enumerable.Range(0, GAssetManager.GetPieceCount(assetId))
			.Where(piece => GAssetManager.GetColliders(assetId, piece).Count is not 0)
			.ToList();

		return pieces is [] ? [0] : pieces;
	}

	private static Obb[] GetColliderBoxes(WeldPart part)
	{
		var transform = PlotHandle.GetInstanceTransform(part.Instance);
		var bounds = GAssetManager.GetColliderBounds(part.Instance.Asset.Id, part.Piece);

		return [.. bounds.Select(aabb => Obb.From(aabb, transform))];
	}

	private void AddTicked(AssetHandle handle)
	{
		if (handle is ISimulationTicked ticked)
			_ticked.Add((handle, ticked));

		foreach (var component in handle.Components.OfType<ISimulationTicked>())
			_ticked.Add((handle, component));
	}

	private void AddAssembly(int id, WeldPart[] parts, Dictionary<int, AssetHandle> handles)
	{
		var assembly = new Assembly
		{
			Name = id.ToString(CultureInfo.InvariantCulture),
			Id = id,
			Creation = this,
			Transform = Origin,
			Freeze = true,
			CollisionLayer = PhysicsLayers.DynamicInstances,
			CollisionMask = AssemblyMask
		};

		foreach (var (instance, piece, isRidden) in parts)
		{
			var handle = handles[instance.Id];
			var transform = PlotHandle.GetInstanceTransform(instance);
			var material = MaterialBank.Get(instance.Properties);

			if (isRidden)
			{
				assembly.AddPiece(handle, transform, instance.Asset.Id, 0, material);
				handle.Assembly = assembly;
			}

			if (piece is 0)
				continue;

			assembly.AddPiece(handle.Pieces[piece - 1], transform, instance.Asset.Id, piece, material);
			handle.Pieces[piece - 1].Assembly = assembly;
		}

		assembly.Build();
		AddChild(assembly);
		assembly.Assemble();
		assembly.IsSimulated = Plot.IsSimulatedLocally;
		assembly.ResetPhysicsInterpolation();

		_assemblies.Add(assembly);
	}

	[StructLayout(LayoutKind.Auto)]
	private readonly record struct WeldPart(GdInstance Instance, int Piece, bool IsRidden);
}
