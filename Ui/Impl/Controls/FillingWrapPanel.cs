using Avalonia;
using Avalonia.Controls;

namespace EnsembleRoot.Ui.Controls;

/// <summary>
///     A wrap panel whose items share each row's width: as many as fit at <see cref="MinItemWidth" />, widened to
///     leave no space at the end.
/// </summary>
public sealed partial class FillingWrapPanel : WrapPanel
{
	[GeneratedStyledProperty] public partial double MinItemWidth { get; set; }

	protected override Size MeasureOverride(Size constraint)
	{
		// ReSharper disable once InvertIf
		if (MinItemWidth > 0 && double.IsFinite(constraint.Width))
		{
			var columns = Math.Max(1d, Math.Floor(constraint.Width / MinItemWidth));

			// Floored, as rounded-up widths could add up past the row and wrap its last item
			ItemWidth = Math.Floor(constraint.Width / columns);
		}

		return base.MeasureOverride(constraint);
	}
}
