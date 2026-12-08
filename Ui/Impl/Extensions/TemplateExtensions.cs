using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;

namespace EnsembleRoot.Ui.Extensions;

public static class TemplateExtensions
{
	/// <summary>
	///     Finds the scroll viewer in a control's applied template, by type, as SimpleTheme leaves some unnamed (e.g.,
	///     a tree view's). Its own template may not be applied yet.
	/// </summary>
	public static ScrollViewer? FindTemplateScrollViewer(this TemplatedControl control) =>
		control.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
}
