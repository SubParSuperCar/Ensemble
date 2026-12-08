using Avalonia.Controls;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.ViewModels;

namespace EnsembleRoot.Ui.Views;

public sealed partial class PlayerListView : UserControl, IViewFor<PlayerListViewModel>
{
	public PlayerListView()
	{
		InitializeComponent();

		// Keeps the column headers over their columns, which the list's scroll bar narrows while it shows
		ScrollBarInset.Apply(PlayersScroll, ColumnHeaders);
	}
}
