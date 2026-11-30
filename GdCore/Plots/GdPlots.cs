using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using EnsembleCoreRoot.Api.Plots;
using Godot;
using Godot.Collections;
using Serilog;

namespace EnsembleRoot.GdCore.Plots;

/// <inheritdoc cref="IPlots" />
public partial class GdPlots : RefCounted
{
	[Signal]
	public delegate void AddedEventHandler(GdPlot plot);

	[Signal]
	public delegate void RemovedEventHandler(GdPlot plot);

	private static readonly ConditionalWeakTable<IPlots, GdPlots> Wrappers = [];

	/// <inheritdoc cref="IPlots" />
	public IPlots Source { get; private init; } = null!;

	public int Count => Source.All.Count;
	public bool IsLocked => Source.IsLocked;

	public static GdPlots From(IPlots plots) =>
		Wrappers.GetValue(plots,
			static source =>
			{
				var wrapper = new GdPlots { Source = source };

				source.Added += plot => wrapper.EmitSignal(SignalName.Added, GdPlot.From(plot));
				source.Removed += plot => wrapper.EmitSignal(SignalName.Removed, GdPlot.From(plot));

				return wrapper;
			});

	public GdPlot? GetPlot(int id) => Source.All.TryGetValue(id, out var plot) ? GdPlot.From(plot) : null;
	public Array<GdPlot> GetAll() => [.. Source.All.Values.Select(GdPlot.From)];

	public GdPlot Add(int id) => Add(id, Default);
	public GdPlot Add(int id, int maxOccupantCount) => Add(id, maxOccupantCount, Default);

	public GdPlot Add(int id, int maxOccupantCount, int maxInstanceCount) =>
		GdPlot.From(Source.Add(
			id,
			maxOccupantCount is Default ? null : maxOccupantCount,
			maxInstanceCount is Default ? null : maxInstanceCount));

	public void SetPlot(string playerId) => SetPlot(playerId, None);
	public void SetPlot(string playerId, int plotId) => SetPlot(playerId, plotId, true);

	public void SetPlot(string playerId, int plotId, bool shouldResolveOwnerIfNullOrRelinquishing) =>
		SetPlot(playerId, plotId, shouldResolveOwnerIfNullOrRelinquishing, true);

	public void SetPlot(
		string playerId,
		int plotId,
		bool shouldResolveOwnerIfNullOrRelinquishing,
		bool shouldClearInstancesIfLastToLeave)
	{
		if (
			!Guid.TryParse(playerId, out var guid) ||
			(plotId is not None && !Source.All.ContainsKey(plotId)) ||
			!TryGetOccupant(guid, out var occupant))
			return;

		// An empty plot despawns, as no one is left to simulate it
		if (occupant.Plot is { Occupants.Count: < 2 } current)
		{
			if (current.Id == plotId)
				return;

			if (shouldClearInstancesIfLastToLeave)
			{
				Log.Debug(
					"Clearing plot {PlotId}, as its last occupant leaves (InstanceCount={InstanceCount})",
					current.Id, current.Instances.Count);

				current.Instances.Clear();
			}

			current.Despawn();
		}

		var previousPlotId = occupant.Plot?.Id;
		Source.SetPlot(guid, plotId is None ? null : plotId, shouldResolveOwnerIfNullOrRelinquishing);

		if (occupant.Plot?.Id != previousPlotId)
			Log.Debug(
				"{Player} moved from plot {PreviousPlotId} to plot {PlotId}",
				occupant.Player.Name, previousPlotId, occupant.Plot?.Id);
	}

	public GdOccupant? GetOccupant(string playerId) =>
		Guid.TryParse(playerId, out var guid) && TryGetOccupant(guid, out var occupant) ? occupant : null;

	public void Lock() => Source.Lock();

	public Array<Dictionary> GetAllDicts() => [.. Source.All.Values.Select(static plot => GdPlot.From(plot).ToDict())];

	private bool TryGetOccupant(Guid guid, [NotNullWhen(true)] out GdOccupant? occupant)
	{
		occupant = Source.TryGetOccupant(guid, out var found) ? GdOccupant.From(found) : null;
		return occupant is not null;
	}
}
