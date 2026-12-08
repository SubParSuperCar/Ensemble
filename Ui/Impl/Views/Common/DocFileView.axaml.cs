using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.ViewModels;
using LiveMarkdown.Avalonia;

namespace EnsembleRoot.Ui.Views;

public sealed partial class DocFileView : UserControl, IViewFor<DocFileViewModel>
{
	private const double ScrollBarGap = 4d;

	private DocFileViewModel? _viewModel;

	public DocFileView()
	{
		InitializeComponent();

		ScrollBarInset.ApplyGap(ContentScroll, Renderer, ScrollBarGap);
		HorizontalWheel.Apply(TabScroll);
	}

	protected override void OnDataContextChanged(EventArgs e)
	{
		base.OnDataContextChanged(e);

		_viewModel?.ScrollRequested -= OnScrollRequested;
		_viewModel = DataContext as DocFileViewModel;
		_viewModel?.ScrollRequested += OnScrollRequested;
	}

	// After the layout a newly loaded document needs, as its headings aren't placed yet
	private void OnScrollRequested(int? headingIndex) =>
		Dispatcher.UIThread.Post(() => ScrollTo(headingIndex), DispatcherPriority.Background);

	private void ScrollTo(int? headingIndex)
	{
		var heading = headingIndex is { } index
			? Renderer.GetVisualDescendants().OfType<MarkdownHeading>().ElementAtOrDefault(index)
			: null;

		ContentScroll.Offset = new Vector(0, heading?.TranslatePoint(default, Renderer)?.Y ?? 0);
	}
}
