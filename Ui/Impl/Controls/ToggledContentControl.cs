using Avalonia;
using Avalonia.Controls;

namespace EnsembleRoot.Ui.Controls;

/// <summary>
///     Transitions its template in while <see cref="IsShown" /> and out otherwise, presenting its data context, for
///     content that comes and goes rather than changes.
/// </summary>
public sealed partial class ToggledContentControl : TransitioningContentControl
{
	[GeneratedStyledProperty] public partial bool IsShown { get; set; }

	protected override Type StyleKeyOverride => typeof(TransitioningContentControl);

	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);

		if (change.Property == IsShownProperty || change.Property == DataContextProperty)
			Content = IsShown ? DataContext : null;
	}
}
