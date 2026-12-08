using Avalonia;
using Avalonia.Controls;

namespace EnsembleRoot.Ui.Controls;

/// <summary>
///     Transitions its template in while <see cref="IsShown" /> and out otherwise, presenting its data context, for
///     content that comes and goes rather than changes. Hiding plays the transition reversed, so what slid in slides
///     back out.
/// </summary>
public sealed partial class ToggledContentControl : TransitioningContentControl
{
	[GeneratedStyledProperty] public partial bool IsShown { get; set; }

	protected override Type StyleKeyOverride => typeof(TransitioningContentControl);

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property != IsShownProperty && change.Property != DataContextProperty)
			return;

		IsTransitionReversed = !IsShown;
		Content = IsShown ? DataContext : null;
	}
}
