using System.Globalization;
using EnsembleRoot.GdCore.Plots;
using EnsembleRoot.Scripts.Creations;
using EnsembleRoot.Scripts.Plots.Outlines;
using Godot;
using Serilog;

// ReSharper disable MemberCanBePrivate.Global

namespace EnsembleRoot.Scripts.Plots;

[GlobalClass]
public partial class PlotManager : Node
{
	// The Godot dictionary is for GDScript; C# uses this one, which doesn't marshal
	private readonly Dictionary<int, PlotHandle> _handlesById = [];

	public Godot.Collections.Dictionary<int, PlotHandle> Handles { get; } = [];

	[Export(PropertyHint.Range, "-1,0,1,or_greater,hide_slider")]
	public int DefaultMaxOccupantCount { get; set; }

	[Export(PropertyHint.Range, "-1,0,1,or_greater,hide_slider")]
	public int DefaultMaxTotalInstanceCount { get; set; }

	public PlotHandle? LocalHandle => LocalPlot is { } local ? GetHandleOrNull(local.Id) : null;

	public override void _EnterTree()
	{
		GPlotManager = this;

		// A locked registry outlived an earlier world, so its plots are adopted rather than added
		var isLocked = GPlots.IsLocked;

		if (isLocked)
			Log.Warning("{Class} is locked; adopting its plots", nameof(GPlots));

		foreach (var handle in GetChildren().OfType<PlotHandle>())
		{
			Handles.Add(handle.Id, handle);
			_handlesById.Add(handle.Id, handle);

			if (!isLocked)
				GPlots.Add(
					handle.Id,
					handle.MaxOccupantCount is Default ? DefaultMaxOccupantCount : handle.MaxOccupantCount,
					handle.MaxTotalInstanceCount is Default
						? DefaultMaxTotalInstanceCount
						: handle.MaxTotalInstanceCount);
			else if (GPlots.GetPlot(handle.Id) is null)
				Log.Warning("Plot with ID {PlotId} is missing from the locked {Class}", handle.Id, nameof(GPlots));
		}

		GPlots.Lock();
	}

	public override void _Ready()
	{
		UpdateOutlines();
		PlotOutlines.Changed += UpdateOutlines;

		UpdateGrids();
		PlotGrids.Changed += UpdateGrids;

		LocalPlotChanged += OnLocalPlotChanged;
		GSessionManager.SessionStopping += OnSessionStopping;
	}

	public override void _ExitTree()
	{
		PlotOutlines.Changed -= UpdateOutlines;
		PlotGrids.Changed -= UpdateGrids;
		LocalPlotChanged -= OnLocalPlotChanged;
		GSessionManager.SessionStopping -= OnSessionStopping;

		if (ReferenceEquals(GPlotManager, this))
			GPlotManager = null!;
	}

	public override void _PhysicsProcess(double delta)
	{
		UpdateArbitration(delta);
		UpdateRelayBudgets(delta);
	}

	public PlotHandle? GetHandleOrNull(int plotId) => _handlesById.GetValueOrDefault(plotId);

	public PlotHandle GetHandle(int plotId) =>
		GetHandleOrNull(plotId) ?? throw new KeyNotFoundException(
			string.Create(CultureInfo.InvariantCulture, $"Handle with plot ID {plotId} not found."));

	internal void WakeAssembliesNear(Aabb bounds, LiveCreation except)
	{
		foreach (var handle in _handlesById.Values)
			if (handle.Creation is { } creation && creation != except)
				creation.WakeAssemblies(bounds);
	}

	// However the session ends, so a lost host or a quit doesn't take the build with it
	private static void OnSessionStopping()
	{
		if (LocalPlot is { } plot)
			CreationSaves.Autosave(plot);
	}

	private void OnLocalPlotChanged(GdPlot? _)
	{
		UpdateOutlines();
		UpdateGrids();
	}

	private void UpdateOutlines()
	{
		foreach (var (id, handle) in _handlesById)
			handle.SetOutline(PlotOutlines.GetColor(id), PlotOutlines.IsHovered(id));
	}

	private void UpdateGrids()
	{
		foreach (var (id, handle) in _handlesById)
			handle.SetFineGridSpacing(id == LocalPlot?.Id ? PlotGrids.FineSpacing : null);
	}
}
