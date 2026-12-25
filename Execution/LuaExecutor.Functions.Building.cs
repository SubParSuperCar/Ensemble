using System.Globalization;
using EnsembleCoreRoot.Api.Assets;
using EnsembleRoot.GdCore.Assets;
using EnsembleRoot.GdCore.Utils;
using EnsembleRoot.Replication.Actions;
using EnsembleRoot.Scripts.Assets.Materials;
using EnsembleRoot.Scripts.Plots.Placement;
using EnsembleRoot.Sessions.Actions;
using Godot;
using Godot.Collections;
using Lua;
using Serilog;

namespace EnsembleRoot.Execution;

// Scripted building on the local plot, through the same actions (and validation) as the tools
public static partial class LuaExecutor
{
	private static ValueTask<int> add_inst(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (GetEditablePlot(nameof(add_inst)) is not var (_, handle))
			return context.ReturnNothing();

		var assetId = context.GetArgument<int>(0);

		if (GAssets.GetAsset(assetId) is null)
		{
			Log.Error("Asset with ID {AssetId} not found", assetId);
			return context.ReturnNothing();
		}

		if (!context.TryGetRotationArguments(4, out var rotation))
			return context.ReturnNothing();

		var position = new Vector3(
			context.GetArgumentOrDefault(1, 0f),
			context.GetArgumentOrDefault(2, PlotPlacement.GetRestingHeight(handle, assetId, rotation)),
			context.GetArgumentOrDefault(3, 0f));

		if (PlotPlacement.Evaluate(handle, assetId, position, rotation) is var state and not PlacementState.Valid)
		{
			Log.Error("Cannot place asset {AssetId} at {Position}: {State}", assetId, position, state);
			return context.ReturnNothing();
		}

		new AddInstancesAction([new InstanceSpec(assetId, position, rotation, new Dictionary())]).Submit();

		return context.ReturnNothing();
	}

	private static ValueTask<int> clr_insts(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (GetEditablePlot(nameof(clr_insts)) is null)
			return context.ReturnNothing();

		if (IsPlotOwner is true || GSessionManager.IsServer)
			new ClearInstancesAction().Submit();
		else
			Log.Error("Only the plot's owner or the host can clear it");

		return context.ReturnNothing();
	}

	private static ValueTask<int> dmp_assets(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var assets = GAssets.GetAll().OrderBy(static asset => asset.Id);

		Log.Information("Assets: {Count}\n{Assets}", GAssets.Count, string.Join('\n', assets));

		return context.ReturnNothing();
	}

	private static ValueTask<int> dmp_mats(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var materials = MaterialBank.All.Select(static material => string.Create(
			CultureInfo.InvariantCulture,
			$"{material.MaterialId}: {material.MaterialName} (density {material.Density} kg/m\u00b3, friction " +
			$"{material.Friction}, bounce {material.Bounce})"));

		Log.Information("Materials: {Count}\n{Materials}", MaterialBank.All.Count, string.Join('\n', materials));

		return context.ReturnNothing();
	}

	private static ValueTask<int> dmp_insts(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (FindPlot(context.GetArgumentOrNull<int>(0), nameof(dmp_insts)) is not { } plot)
			return context.ReturnNothing();

		var instances = plot.Instances.Source.All.OrderBy(static instance => instance.Id);

		Log.Information(
			"Plot {PlotId}: {Count} instance(s)\n{Instances}",
			plot.Id, plot.Instances.Count, string.Join('\n', instances));

		return context.ReturnNothing();
	}

	private static ValueTask<int> rm_insts(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (GetEditablePlot(nameof(rm_insts)) is not var (plot, _))
			return context.ReturnNothing();

		var references = new List<InstanceReference>();

		for (var i = 0; i < context.ArgumentCount; i++)
		{
			var id = context.GetArgument<int>(i);

			if (plot.Instances.GetInstance(id) is { } instance)
				references.Add(InstanceReference.From(instance));
			else
				Log.Warning("Instance with ID {InstanceId} not found", id);
		}

		foreach (var chunk in references.Chunk(RemoveInstancesAction.MaxCount))
			new RemoveInstancesAction(chunk).Submit();

		return context.ReturnNothing();
	}

	private static ValueTask<int> set_inst_prop(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		if (GetEditablePlot(nameof(set_inst_prop)) is not var (plot, _))
			return context.ReturnNothing();

		var id = context.GetArgument<int>(0);
		var key = context.GetArgument<string>(1);

		if (plot.Instances.GetInstance(id) is not { } instance)
		{
			Log.Error("Instance with ID {InstanceId} not found", id);
			return context.ReturnNothing();
		}

		if (!instance.Properties.Source.All.TryGetValue(key, out var current))
		{
			Log.Error("Instance {InstanceId} has no property {Key}", id, key);
			return context.ReturnNothing();
		}

		// Nil resets it to the asset's default
		var value = context.IsArgumentOmitted(2)
			? instance.Asset.Source.Properties[key]
			: ToCoreVariant(context.GetArgument<LuaValue>(2), current.Type);

		if (GdProperties.Check(key, value, current) is { } reason)
		{
			Log.Error("Cannot set instance {InstanceId}'s property: {Reason}", id, reason);
			return context.ReturnNothing();
		}

		var edit = new PropertyEdit(InstanceReference.From(instance), new Dictionary { [key] = value.ToGodot() });
		new SetPropertiesAction([edit]).Submit();

		return context.ReturnNothing();
	}

	// Lua numbers are doubles, so a whole number becomes an integer for an integer property
	private static CoreVariant ToCoreVariant(LuaValue value, CoreVariantType type) =>
		value.Type switch
		{
			LuaValueType.Boolean => value.Read<bool>(),
			LuaValueType.Number when type is CoreVariantType.Int64 && double.IsInteger(value.Read<double>()) =>
				(long)value.Read<double>(),
			LuaValueType.Number => value.Read<double>(),
			LuaValueType.String => value.Read<string>(),
			_ => CoreVariant.Null
		};
}
