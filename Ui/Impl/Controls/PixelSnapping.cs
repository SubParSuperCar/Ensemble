using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;

namespace EnsembleRoot.Ui.Controls;

/// <summary>
///     Keeps every margin and panel's spacing on whole pixels at the UI's scale. Avalonia rounds controls to pixels, but
///     not the spacing between a panel's, so at a fractional scale its gaps differ by a pixel, and a grid's last cells
///     overflow it. It also places a control by its margin as set but sizes it by the rounded one, so what should sit
///     centered (e.g., a text box's text) can be a pixel off.
/// </summary>
public static class PixelSnapping
{
	private static readonly StyledProperty<double>[] SpacingProperties =
	[
		Grid.RowSpacingProperty, Grid.ColumnSpacingProperty, StackPanel.SpacingProperty,
		DockPanel.HorizontalSpacingProperty, DockPanel.VerticalSpacingProperty, UniformGrid.RowSpacingProperty,
		UniformGrid.ColumnSpacingProperty, WrapPanel.ItemSpacingProperty, WrapPanel.LineSpacingProperty
	];

	// Each control's values as they were set, since the properties themselves hold the snapped ones
	private static readonly ConditionalWeakTable<Layoutable, Dictionary<AvaloniaProperty, object>> SetValues = new();

	private static bool _isSnapping;

	/// <summary>The UI's render scale, which every value is snapped for.</summary>
	public static double Scale
	{
		get;
		set
		{
			field = value;

			foreach (var (control, values) in SetValues)
				foreach (var (property, setValue) in values)
					Snap(control, property, setValue);
		}
	} = 1d;

	public static void Register()
	{
		foreach (var property in SpacingProperties)
			property.Changed.AddClassHandler<Panel>(OnChanged);

		Layoutable.MarginProperty.Changed.AddClassHandler<Layoutable>(OnChanged);
	}

	private static void OnChanged(Layoutable control, AvaloniaPropertyChangedEventArgs e)
	{
		if (_isSnapping)
			return;

		var property = e.Property;
		var value = control.GetValue(property)!;

		SetValues.GetOrCreateValue(control)[property] = value;
		Snap(control, property, value);
	}

	private static void Snap(Layoutable control, AvaloniaProperty property, object value)
	{
		_isSnapping = true;

		try
		{
			control.SetCurrentValue(property, value is Thickness margin
				? LayoutHelper.RoundLayoutThickness(margin, Scale)
				: LayoutHelper.RoundLayoutValue((double)value, Scale));
		}
		finally
		{
			_isSnapping = false;
		}
	}
}
