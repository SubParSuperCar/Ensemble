using EnsembleRoot.Common.Input;
using EnsembleRoot.GdCore.Assets;
using Godot;
using Serilog;

namespace EnsembleRoot.Tooling.Tools;

public partial class DestructTool : ToolBase
{
	public static readonly StringName ToggleAction = "tool_destruct_toggle";
	public static readonly Color Theme = Colors.Red;

	private readonly SelectionHighlights _highlights = new() { Name = "Highlights", Tint = Theme };

	public override Color ThemeColor => Theme;
	internal override bool UsesSelection => true;

	public override void _Ready() => AddChild(_highlights);

	public override void _UnhandledInput(InputEvent @event)
	{
		if (!IsEnabled || InputSink.IsSunk || !ToolCommon.IsTriggerPressed(@event) || LocalPlot is not { } plot)
			return;

		var targets = Selector.Trigger(_highlights.HoveredId, Input.IsActionPressed(ToolCommon.SelectionToggleAction));

		GdInstance[] instances = [.. targets.Select(plot.Instances.GetInstance).OfType<GdInstance>()];

		if (instances.Length is 0)
			return;

		UndoRedo.Remove(instances);
		ToolCommon.PlaySound(ToolCommon.AffirmSound);

		Log.Verbose("Submitted removal of {Count} instance(s)", instances.Length);
		_highlights.ClearHover();
	}

	/// <summary>Removes every instance from the local plot, as one edit.</summary>
	public void ClearAll()
	{
		if (LocalPlot is not { } plot)
			return;

		// Read first, as a host applies its own actions at once
		var count = plot.Instances.Count;

		UndoRedo.Clear(plot.Instances);
		Log.Debug("Submitted clearing {Count} local plot instance(s)", count);
	}

	protected override void OnEnable() => _highlights.Attach(Selector, CanTarget);
	protected override void OnDisable() => _highlights.Detach();
}
