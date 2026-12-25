using EnsembleRoot.Autoloading;
using EnsembleRoot.GdCore.Assets;
using Godot;
using Serilog;

namespace EnsembleRoot.Scripts.Assets.Materials;

/// <summary>
///     The game's asset materials, by their IDs, which the material ID property names; None (-1) means none.
/// </summary>
[GlobalClass]
[Autoload(Order = AutoloadOrder.Standard + 5, FailurePolicy = AutoloadFailurePolicy.LogAndContinue)]
public partial class MaterialBank : Node, IAutoload
{
	public const string PropertyKey = "_materialId";

	private readonly Dictionary<int, AssetMaterial> _materialsById = [];

	// ReSharper disable once MemberCanBePrivate.Global
	public static MaterialBank? Instance { get; private set; }

	/// <summary>The materials in ID order.</summary>
	public static IReadOnlyList<AssetMaterial> All { get; private set; } = [];

	public void Initialize()
	{
		// Each by itself, as a scene that lists them loses the whole list when one of them fails to load
		foreach (var file in ResourceLoader.ListDirectory(MaterialsDir))
			Register(MaterialsDir + file);

		All = [.. _materialsById.Values.OrderBy(static material => material.MaterialId)];
		Instance = this;

		Log.Debug("Registered {Count} material(s)", All.Count);
	}

	public override void _ExitTree()
	{
		if (!ReferenceEquals(Instance, this))
			return;

		All = [];
		Instance = null;
	}

	public static AssetMaterial? Get(int materialId) => Instance?._materialsById.GetValueOrDefault(materialId);

	public static AssetMaterial? Get(GdProperties properties) =>
		properties.GetValue(PropertyKey) is { VariantType: Variant.Type.Int } materialId
			? Get(materialId.AsInt32())
			: null;

	private void Register(string path)
	{
		if (GD.Load(path) is not AssetMaterial material)
			Log.Error("Failed to load material at {Path}", path);
		else if (material.MaterialId < 0 || !_materialsById.TryAdd(material.MaterialId, material))
			Log.Warning(
				"Skipped material {MaterialName} with invalid or duplicate ID {MaterialId}",
				material.MaterialName, material.MaterialId);
	}
}
