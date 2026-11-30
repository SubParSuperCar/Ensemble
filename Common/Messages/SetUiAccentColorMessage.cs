using CommunityToolkit.Mvvm.Messaging.Messages;
using Godot;

namespace EnsembleRoot.Common.Messages;

/// <summary>Overrides the system's accent color in the UI, or follows it again with none.</summary>
public sealed class SetUiAccentColorMessage(Color? color) : ValueChangedMessage<Color?>(color);
