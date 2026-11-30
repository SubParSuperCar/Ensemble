using System.Runtime.CompilerServices;
using EnsembleRoot.Sessions.Actions;
using Godot;
using Godot.Collections;
using static EnsembleRoot.Sessions.Actions.ActionValidation;

namespace EnsembleRoot.Replication.Actions;

/// <param name="KeepsCreation">Whether a plot the player leaves last keeps its instances, or is cleared.</param>
public readonly record struct SetPlotAction(int? PlotId, bool KeepsCreation = false) : INetworkAction<SetPlotAction>
{
	public static int TokenCost { get; } = 20;

	public static SetPlotAction FromPayload(Array<Variant> payload) =>
		new(payload[0].AsInt32() is var plotId and not None ? plotId : null, payload[1].AsBool());

	public Array<Variant> ToPayload() => [PlotId ?? None, KeepsCreation];

	public ActionValidation Validate(ActionSource source)
	{
		if (source.Occupant is not { } occupant)
			return Reject("Player not an occupant.");

		if (PlotId is not { } plotId || occupant.Plot?.Id == plotId)
			return Accept;

		if (GPlots.GetPlot(plotId)?.Occupants is not { } occupants)
			return Reject("Plot not found.");

		return IsLimitReached(occupants.Count, occupants.MaxCount) ? Reject("Plot full.") : Accept;
	}

	public void Apply(ActionSource source) => GPlots.SetPlot(source.PlayerId, PlotId ?? None, true, !KeepsCreation);

	[ModuleInitializer]
	internal static void Register() => NetworkActionRegistry.Register<SetPlotAction>();
}
