using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EnsembleRoot.Common.Interop;
using EnsembleRoot.GdCore.Plots;
using EnsembleRoot.Replication.Actions;
using EnsembleRoot.Scripts.Plots.Outlines;
using EnsembleRoot.Sessions.Actions;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.ViewModels.Utils;
using Serilog;
using TinyDialogsNet;

namespace EnsembleRoot.Ui.ViewModels;

public sealed partial class PlotSelectorViewModel : ViewModelBase, IWidget
{
	private readonly Dictionary<int, (PlotItem Item, Action Unsubscribe)> _plotsById = [];

	public PlotSelectorViewModel()
	{
		foreach (var plot in GPlots.GetAll())
			OnPlotAdded(plot);

		GPlots.Added += OnPlotAdded;
		GPlots.Removed += OnPlotRemoved;

		OnLocalPlotChanged(LocalPlot);
		LocalPlotChanged += OnLocalPlotChanged;

		GSessionManager.ActionRejected += OnActionRejected;
	}

	public ObservableCollection<PlotItem> Plots { get; } = [];

	[ObservableProperty]
	[NotifyCanExecuteChangedFor(nameof(LeaveCommand))]
	public partial PlotItem? SelectedPlot { get; set; }

	public static WidgetDescriptor Descriptor { get; } = new(WidgetDescriptor.Cells(4, 10, 5, 8))
	{
		Description = "Lets you select which plot you'd like to occupy, if any.",
		MinSize = new Size(256, 192)
	};

	internal static void SetHoveredPlot(PlotItem? plot) => PlotOutlines.HoveredPlotId = plot?.Id;

	protected override void OnDispose()
	{
		GPlots.Added -= OnPlotAdded;
		GPlots.Removed -= OnPlotRemoved;

		LocalPlotChanged -= OnLocalPlotChanged;
		GSessionManager.ActionRejected -= OnActionRejected;

		foreach (var (_, unsubscribe) in _plotsById.Values)
			unsubscribe();

		SetHoveredPlot(null);
	}

	partial void OnSelectedPlotChanged(PlotItem? value)
	{
		if (value?.Id != LocalPlot?.Id)
			_ = SetPlotAsync(value?.Id);
	}

	private static async Task SetPlotAsync(int? plotId)
	{
		var keepsCreation =
			LocalPlot is { Occupants.Count: 1, Instances.Count: > 0 } plot &&
			await ShouldKeepCreationAsync(plot).ConfigureAwait(true);

		new SetPlotAction(plotId, keepsCreation).Submit();
	}

	// The last one off a plot would clear it, so they're asked; a box that can't open keeps it, as nothing is lost
	private static async Task<bool> ShouldKeepCreationAsync(GdPlot plot)
	{
		var message = string.Create(
			CultureInfo.InvariantCulture,
			$"You're the last one on plot {plot.Id}, with {plot.Instances.Count} asset(s).\n\n" +
			$"Keep them? No clears it.");

		try
		{
			if (await Task.Run(static () => YesNoDialog.IsAvailable).ConfigureAwait(true))
				return await YesNoDialog.AskAsync("Keep Your Creation?", message, MessageBoxIconType.Question, true)
					.ConfigureAwait(true);

			Log.Warning("Keeping the creation without asking, as no dialog can open here");
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Failed to show dialog; keeping the creation");
		}

		return true;
	}

	[RelayCommand(CanExecute = nameof(CanLeave))]
	private void Leave() => SelectedPlot = null;

	private bool CanLeave() => SelectedPlot is not null;

	private void OnPlotAdded(GdPlot gdPlot)
	{
		var occupants = gdPlot.Occupants;
		var plot = new PlotItem { Id = gdPlot.Id };

		UpdateOccupancy();
		occupants.Added += OnOccupantChanged;
		occupants.Removed += OnOccupantChanged;

		OnOwnerChanged(occupants.Owner);
		occupants.OwnerChanged += OnOwnerChanged;

		Plots.Insert(Plots.TakeWhile(other => other.Id < plot.Id).Count(), plot);
		_plotsById.Add(gdPlot.Id, (plot, Unsubscribe));

		return;

		void UpdateOccupancy()
		{
			plot.Occupancy = QuotaFormat.Fraction(occupants.Count, occupants.MaxCount);
		}

		void OnOccupantChanged(GdOccupant _)
		{
			UpdateOccupancy();
		}

		void OnOwnerChanged(GdOccupant? owner)
		{
			plot.OwnerName = owner?.Player.Name ?? "<None>";
		}

		void Unsubscribe()
		{
			occupants.Added -= OnOccupantChanged;
			occupants.Removed -= OnOccupantChanged;
			occupants.OwnerChanged -= OnOwnerChanged;
		}
	}

	private void OnPlotRemoved(GdPlot gdPlot)
	{
		if (!_plotsById.Remove(gdPlot.Id, out var entry))
			return;

		Plots.Remove(entry.Item);
		entry.Unsubscribe();
	}

	private void OnLocalPlotChanged(GdPlot? plot) =>
		SelectedPlot = plot is not null && _plotsById.TryGetValue(plot.Id, out var entry) ? entry.Item : null;

	private void OnActionRejected(string actionId, string reason)
	{
		if (actionId is nameof(SetPlotAction))
			OnLocalPlotChanged(LocalPlot);
	}
}

public sealed partial class PlotItem : ObservableObject
{
	public int Id { get; init; }

	[ObservableProperty] public partial string OwnerName { get; internal set; } = string.Empty;
	[ObservableProperty] public partial string Occupancy { get; internal set; } = string.Empty;
}
