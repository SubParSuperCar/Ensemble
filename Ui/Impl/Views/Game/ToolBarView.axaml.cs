using Avalonia.Controls;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.ViewModels;

namespace EnsembleRoot.Ui.Views;

public sealed partial class ToolBarView : UserControl, IViewFor<ToolBarViewModel>
{
	private readonly PressFlash _redoFlash;
	private readonly PressFlash _undoFlash;

	private ToolBarViewModel? _viewModel;

	public ToolBarView()
	{
		InitializeComponent();

		_undoFlash = new PressFlash(UndoButton);
		_redoFlash = new PressFlash(RedoButton);
	}

	protected override void OnDataContextChanged(EventArgs e)
	{
		base.OnDataContextChanged(e);

		_viewModel?.Undone -= _undoFlash.Flash;
		_viewModel?.Redone -= _redoFlash.Flash;

		_viewModel = DataContext as ToolBarViewModel;

		_viewModel?.Undone += _undoFlash.Flash;
		_viewModel?.Redone += _redoFlash.Flash;
	}
}
