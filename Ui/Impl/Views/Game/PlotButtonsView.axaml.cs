using Avalonia.Controls;
using Avalonia.Input;
using EnsembleRoot.Ui.ViewModels;

namespace EnsembleRoot.Ui.Views;

public sealed partial class PlotButtonsView : UserControl
{
	public PlotButtonsView()
	{
		InitializeComponent();
	}

	private void OnClearAllDoubleTapped(object? sender, TappedEventArgs e) => ToolBarViewModel.ClearAll();
}
