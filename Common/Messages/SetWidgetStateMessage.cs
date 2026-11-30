using CommunityToolkit.Mvvm.Messaging.Messages;

namespace EnsembleRoot.Common.Messages;

/// <summary>
///     Opens or closes, and maximizes or restores, the widget with a title (any case); maximizing opens it. Answered
///     with whether such a widget exists, and only while the game shows widgets.
/// </summary>
public sealed class SetWidgetStateMessage(string title, bool? isOpen, bool? isMaximized) : RequestMessage<bool>
{
	public string Title { get; } = title;
	public bool? IsOpen { get; } = isOpen;
	public bool? IsMaximized { get; } = isMaximized;
}
