using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using EnsembleRoot.Common.Input;
using EnsembleRoot.Common.Utils;
using EnsembleRoot.Sessions.Api;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Services;
using Godot;
#if !DEBUG
using System.Diagnostics;
#endif

namespace EnsembleRoot.Ui.ViewModels;

public sealed partial class StatViewModel : ViewModelBase
{
	private const double RefreshInterval = 1 / 3d;
	private const double SampleWindow = 1d;

	private const double MpsToMph = 2.236936292;
	private const double MpsToKph = 3.6;

#if !DEBUG
	private readonly Process _process = Process.GetCurrentProcess();
#endif

	private readonly DispatcherService _dispatcher;
	private readonly Queue<double> _uiFrameTimes = [];

	private double _sinceRefresh;

	public StatViewModel(DispatcherService dispatcher)
	{
		_dispatcher = dispatcher;

		Refresh(GetNow());
		dispatcher.UiProcess += OnUiProcess;
	}

	[ObservableProperty] public partial string Text { get; private set; } = string.Empty;

	protected override void OnDispose()
	{
		_dispatcher.UiProcess -= OnUiProcess;

#if !DEBUG
		_process.Dispose();
#endif
	}

	private void OnUiProcess(double delta)
	{
		var now = GetNow();
		_uiFrameTimes.Enqueue(now);

		while (_uiFrameTimes.Count > 0 && now - _uiFrameTimes.Peek() > SampleWindow)
			_uiFrameTimes.Dequeue();

		_sinceRefresh += delta;

		if (_sinceRefresh < RefreshInterval)
			return;

		_sinceRefresh %= RefreshInterval;
		Refresh(now);
	}

	private void Refresh(double now)
	{
		var fps = Engine.GetFramesPerSecond();
		var frameTimeMs = fps > 0 ? TimeSpan.MillisecondsPerSecond / fps : double.PositiveInfinity;

		var sampleDuration = _uiFrameTimes.Count > 1 ? now - _uiFrameTimes.Peek() : 0d;
		var uiFps = sampleDuration > 0 ? (_uiFrameTimes.Count - 1) / sampleDuration : 0d;
		var uiFrameTimeMs = uiFps > 0 ? TimeSpan.MillisecondsPerSecond / uiFps : double.PositiveInfinity;

#if DEBUG
		var dram = ByteFormat.Humanize(OS.GetStaticMemoryUsage());
#else
		_process.Refresh();
		var dram = $"{ByteFormat.Humanize((ulong)_process.PrivateMemorySize64)} (PWS)";
#endif

		var processTimeMs = FrameTimes.ProcessMs;
		var physicsTimeMs = FrameTimes.PhysicsMs;
		var renderCpuMs = FrameTimes.RenderCpuMs;
		var gpuMs = FrameTimes.RenderGpuMs;
		var uiProcessTimeMs = Performance.HasCustomMonitor(Ui.ProcessTimeMonitor)
			? Performance.GetCustomMonitor(Ui.ProcessTimeMonitor).AsDouble() * TimeSpan.MillisecondsPerSecond
			: 0d;

		var stats = new List<(string Key, object Value)>
		{
			("3D Frame Rate", string.Create(CultureInfo.InvariantCulture, $"{fps} FPS ({frameTimeMs:F3} mspf)")),
			("Process Time", string.Create(CultureInfo.InvariantCulture, $"{processTimeMs:F3} msec")),
			("Physics Time", string.Create(CultureInfo.InvariantCulture, $"{physicsTimeMs:F3} msec")),
			("UI Frame Rate", string.Create(CultureInfo.InvariantCulture, $"{uiFps:F3} FPS ({uiFrameTimeMs:F3} mspf)")),
			("UI Proc. Time", string.Create(CultureInfo.InvariantCulture, $"{uiProcessTimeMs:F3} msec")),
			("Render Time", string.Create(CultureInfo.InvariantCulture, $"{renderCpuMs:F3} msec")),
			("GPU Time", string.Create(CultureInfo.InvariantCulture, $"{gpuMs:F3} msec")),
			("VSync", FormatVsync()),
			("Used DRAM", dram),
			("Used VRAM", ByteFormat.Humanize((ulong)Performance.GetMonitor(Performance.Monitor.RenderVideoMemUsed))),
			("C# Heap Size", ByteFormat.Humanize((ulong)GC.GetTotalMemory(false))),
			("Objects", Performance.GetMonitor(Performance.Monitor.ObjectCount)),
			("Nodes", FormatNodes()),
			("Draw Calls", Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame)),
			("Render Prims.", Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame)),
			("Input Sinking", InputSink.IsSunk)
		};

		AddSessionStats(stats);

		var width = stats.Max(static stat => stat.Key.Length);
		Text = string.Join('\n', stats.Select(stat => $"{stat.Key.PadRight(width)} = {stat.Value}"));
	}

	// Only some sessions have them: traffic in multiplayer, and the character once spawned
	private static void AddSessionStats(List<(string Key, object Value)> stats)
	{
		if (GSessionManager.Mode is SessionMode.MultiPlayer)
			stats.Add((
				"Net. Traffic",
				$"{ByteFormat.Humanize((ulong)GSessionManager.ReceivedBytesPerSecond)}/s in, " +
				$"{ByteFormat.Humanize((ulong)GSessionManager.SentBytesPerSecond)}/s out"));

		if (GPlayers.Local is null || GPlayerManager.LocalHandle is not { } character)
			return;

		var position = character.Body.GlobalPosition;

		stats.Add((
			"Char. Pos.",
			string.Create(CultureInfo.InvariantCulture, $"({position.X:0.0}, {position.Y:0.0}, {position.Z:0.0})")));

		var speed = character.Velocity.Length();
		var speeds = string.Create(
			CultureInfo.InvariantCulture, $"{speed:F2} m/s, {speed * MpsToMph:F1} mi/h, {speed * MpsToKph:F1} km/h");

		stats.Add(("Char. Speed", speeds));
	}

	// Orphans only while there are any, as nothing should leave them
	private static string FormatNodes()
	{
		var nodes = Performance.GetMonitor(Performance.Monitor.ObjectNodeCount).ToString(CultureInfo.InvariantCulture);
		var orphans = Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);

		return orphans > 0 ? string.Create(CultureInfo.InvariantCulture, $"{nodes} ({orphans} orphaned)") : nodes;
	}

	// A frame rate pinned near the refresh rate, with a GPU and CPU to spare, points at the pacing
	private static string FormatVsync()
	{
		var vsync = string.Create(
			CultureInfo.InvariantCulture,
			$"{DisplayServer.WindowGetVsyncMode()} @ {DisplayServer.ScreenGetRefreshRate():F0} Hz");

		return Engine.MaxFps > 0
			? string.Create(CultureInfo.InvariantCulture, $"{vsync}, capped at {Engine.MaxFps} FPS")
			: vsync;
	}

	private static double GetNow() => Time.GetTicksUsec() / (double)TimeSpan.MicrosecondsPerSecond;
}
