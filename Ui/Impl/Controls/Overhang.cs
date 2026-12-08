using Avalonia;
using Avalonia.Controls;

namespace EnsembleRoot.Ui.Controls;

/// <summary>
///     Centers its child on its slot, at least as wide as the slot, while asking for no width of its own: a wider child
///     overhangs its neighbors rather than widening a shared column.
/// </summary>
public sealed class Overhang : Decorator
{
	protected override Size MeasureOverride(Size availableSize)
	{
		if (Child is not { } child)
			return default;

		child.Measure(availableSize.WithWidth(double.PositiveInfinity));
		return new Size(0d, child.DesiredSize.Height);
	}

	protected override Size ArrangeOverride(Size finalSize)
	{
		if (Child is not { } child)
			return finalSize;

		var width = Math.Max(child.DesiredSize.Width, finalSize.Width);
		child.Arrange(new Rect((finalSize.Width - width) / 2, 0d, width, finalSize.Height));

		return finalSize;
	}
}
