using EnsembleRoot.Common.Input;
using EnsembleRoot.Scripts.Assets;
using EnsembleRoot.Scripts.Plots;
using Godot;

namespace EnsembleRoot.Tooling.Tools;

internal readonly record struct ToolRayHit(Vector3 Position, Vector3 Normal, Node3D Collider);

internal static class ToolCommon
{
	public const string AffirmSound = "affirm";
	public const string DissentSound = "dissent";

	private const uint SelectableLayers =
		PhysicsLayers.World | PhysicsLayers.StaticInstances | PhysicsLayers.QueryOnly;

	private const string SoundBus = "master";

	public static readonly StringName CancelAction = "ui_cancel";
	public static readonly StringName TriggerAction = "tool_trigger";
	public static readonly StringName SelectionMarqueeAction = "tool_selection_marquee";
	public static readonly StringName SelectionToggleAction = "tool_selection_toggle";

	private static readonly NodePath SoundManagerPath = "SoundManager";
	private static readonly StringName PlayMethod = "play";

	private static readonly PhysicsRayQueryParameters3D CursorQuery = new() { CollisionMask = SelectableLayers };
	private static readonly PhysicsIntersectRayResult3D CursorHit = new();

	// Checks the local plot first, as a session's end frees the world before the tools hear of it
	public static PlotHandle? LocalHandle => LocalPlot is null ? null : GPlotManager.LocalHandle;

	private static Node SoundManager => field ??= ((SceneTree)Engine.GetMainLoop()).Root.GetNode(SoundManagerPath);

	public static TNode? FindInHierarchy<TNode>(Node? node) where TNode : Node
	{
		for (var current = node; current is not null; current = current.GetParent())
			if (current is TNode match)
				return match;

		return null;
	}

	public static void PlaySound(string name) => SoundManager.Call(PlayMethod, SoundBus, name);

	// Presses with the marquee key held start a marquee instead, if any enabled tool selects
	public static bool IsTriggerPressed(InputEvent @event) =>
		@event.IsActionPressed(TriggerAction) &&
		(!Input.IsActionPressed(SelectionMarqueeAction) || !GToolManager.Marquee.CanStart);

	public static bool IsHandleLocal(AssetHandle handle) =>
		LocalHandle is { } plot && ReferenceEquals(handle.Plot, plot);

	public static ToolRayHit? CastCursorRay(Viewport viewport)
	{
		if (viewport.GetCamera3D() is not { } camera)
			return null;

		var mouse = Pointer.GetPosition(viewport);
		var origin = camera.ProjectRayOrigin(mouse);

		// As far as the camera draws, so anything shown can be targeted
		CursorQuery.From = origin;
		CursorQuery.To = origin + camera.ProjectRayNormal(mouse) * camera.Far;

		return viewport.GetWorld3D().DirectSpaceState.IntersectRayInto(CursorQuery, CursorHit)
			? new ToolRayHit(CursorHit.Position, CursorHit.Normal, (Node3D)CursorHit.Collider)
			: null;
	}

	/// <summary>
	///     Finds the local plot's instances a tool can target whose boundary centers project within a viewport area.
	/// </summary>
	public static List<int> FindInstancesInArea(Viewport viewport, Rect2 area, Func<int, bool> canTarget)
	{
		if (viewport.GetCamera3D() is not { } camera || LocalPlot is not { } plot || LocalHandle is not { } handle)
			return [];

		var instanceIds = new List<int>();

		foreach (var instance in plot.Instances.Source.All)
		{
			if (!canTarget(instance.Asset.Id) || handle.GetInstanceHandle(instance.Id) is not { } asset)
				continue;

			var center = asset.GlobalTransform * GAssetManager.GetBoundary(asset.AssetId).GetCenter();

			if (!camera.IsPositionBehind(center) && area.HasPoint(camera.UnprojectPosition(center)))
				instanceIds.Add(instance.Id);
		}

		return instanceIds;
	}
}
