using System.Globalization;
using Avalonia.Controls;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.ViewModels;
using Calendar = Avalonia.Controls.Calendar;

namespace EnsembleRoot.Ui.Views;

public sealed partial class ClockView : UserControl, IViewFor<ClockViewModel>
{
	public ClockView()
	{
		InitializeComponent();
	}

	// A new calendar each time, as one keeps the day and culture it was built with
	private void OnFlyoutOpening(object? sender, EventArgs e) =>
		((Flyout)sender!).Content = new Calendar
		{
			FirstDayOfWeek = CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek,
			SelectionMode = CalendarSelectionMode.None,
			BorderThickness = default
		};
}
