using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.Extensions;
using EnsembleRoot.Ui.ViewModels;

namespace EnsembleRoot.Ui.Views;

public sealed partial class PlotSelectorView : UserControl, IViewFor<PlotSelectorViewModel>
{
	public PlotSelectorView()
	{
		InitializeComponent();
	}

	// Keeps the column headers over their columns, which the list's scroll bar narrows while it shows
	private void OnListTemplateApplied(object? sender, TemplateAppliedEventArgs e)
	{
		if (Plots.FindTemplateScrollViewer() is { } scrollViewer)
			ScrollBarInset.Apply(scrollViewer, ColumnHeaders);
	}

	private void OnItemPointerEntered(object? sender, PointerEventArgs e) =>
		PlotSelectorViewModel.SetHoveredPlot((sender as Control)?.DataContext as PlotItem);

	private void OnItemPointerExited(object? sender, PointerEventArgs e) => PlotSelectorViewModel.SetHoveredPlot(null);
}
