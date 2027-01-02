#if DEDICATED_SERVER
using Godot;

namespace EnsembleRoot.Ui;

// The main scene names this script, so a server, which has no UI, still needs the class
[GlobalClass]
public partial class Ui : Control
{
	public override void _Ready() => QueueFree();
}

#else
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Messaging;
using EnsembleRoot.Common.Messages;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.Extensions;
using EnsembleRoot.Ui.Services;
using EnsembleRoot.Ui.ViewModels;
using Estragonia;
using Godot;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Control = Godot.Control;
using Dispatcher = Avalonia.Threading.Dispatcher;
using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;
using VerticalAlignment = Avalonia.Layout.VerticalAlignment;

namespace EnsembleRoot.Ui;

[GlobalClass]
public partial class Ui : Control
{
#if DEBUG
	// Uncapped, so the UI's cost shows in the frame rate
	public const double ProcessInterval = 0d;
#else
	public const double ProcessInterval = 1 / 120d;
#endif

	public static readonly StringName ProcessTimeMonitor = $"{GameName}/Time/UIProcess";

	private static bool _isAntialiased = true;

	private DispatcherService? _dispatcher;
	private AvaloniaControl _host = null!;
	private double _lastUiProcessTime;
	private ulong _processStartTicks;
	private ServiceProvider? _services;
	private MainViewModel? _viewModel;
	private ViewLocatorService? _locator;

	public override void _Ready()
	{
		if (Main.IsHeadlessServer)
		{
			QueueFree();
			return;
		}

		Dispatcher.UIThread.UnhandledException += OnAvaloniaUnhandledException;

		Console.WriteLine($"Starting {nameof(Ui)} (loading screen)...");
		var stopwatch = Stopwatch.StartNew();

		try
		{
			GetWindow().SetImeActive(true);

			_host = new AvaloniaControl
			{
				Name = "Avalonia Host",
				FocusMode = FocusModeEnum.All,
				MouseForcePassScrollEvents = false
			};

			_host.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
			_host.Processing += OnHostProcessing;
			_host.Processed += OnHostProcessed;

			// The loading screen takes the real UI's scale, so the swap doesn't change it
			SetRenderScale(GetRenderScale(GetWindow().Size));
			_host.Control = CreateLoadingScreen();
			AddChild(_host);

			// Popups render in the top level's overlay layer, outside every view, so they inherit from here
			ApplyAntialiasing(_host.GetTopLevel());

			stopwatch.Stop();
			Console.WriteLine(string.Create(
				CultureInfo.InvariantCulture, $"Started {nameof(Ui)} in {stopwatch.Elapsed.TotalMilliseconds:F3} ms"));

			RegisterMessages();
			Tray.Show(() => _viewModel?.OpenTerminalCommand.Execute(null));

			if (Main.AreAutoloadsLoaded)
				SwapToRealUi();
			else
				Main.AutoloadsReady += OnAutoloadsReady;
		}
		catch (Exception exception)
		{
			var message = Main.FormatFailureMessage(
				$"{GameName} UI failed to load", exception, $"{GameName} UI may not appear.");

			if (!Main.AskUser("UI Load Failed", message))
				Main.FailFast(exception);

			QueueFree();
		}
	}

	public override void _ExitTree()
	{
		Main.AutoloadsReady -= OnAutoloadsReady;

		if (Performance.HasCustomMonitor(ProcessTimeMonitor))
			Performance.RemoveCustomMonitor(ProcessTimeMonitor);

		WeakReferenceMessenger.Default.Unregister<SetUiRenderScaleMessage>(this);
		WeakReferenceMessenger.Default.Unregister<DisableUiAntialiasingMessage>(this);
		WeakReferenceMessenger.Default.Unregister<RestartUiMessage>(this);
		Dispatcher.UIThread.UnhandledException -= OnAvaloniaUnhandledException;
	}

	public override void _Notification(int what)
	{
		if (what != NotificationQuitting)
			return;

		// Unsubscribes the view models and services from static and autoload events. Not in _ExitTree, since quitting
		// frees the autoloads first.
		DisposeRealUi();
		Tray.Hide();
	}

	public override void _Input(InputEvent @event)
	{
		// Clicking off the UI drops its focus, releasing the input sink before the game handles the click
		if (
			@event is InputEventMouseButton { Pressed: true, ButtonIndex: <= MouseButton.Middle } press &&
			_host.MakeInputLocal(press) is InputEventMouseButton local && !_host._HasPoint(local.Position))
		{
			_host.GetTopLevel().FocusManager.Focus(null);
			_dispatcher?.OnPressedOutside();
		}

		_dispatcher?.OnInput(@event);
	}

	/// <summary>
	///     Applies the UI's antialiasing to a top level. Separate windows don't inherit the main one's, so they apply
	///     it themselves.
	/// </summary>
	public static void ApplyAntialiasing(Visual visual)
	{
		RenderOptions.SetEdgeMode(visual, _isAntialiased ? EdgeMode.Antialias : EdgeMode.Aliased);
		TextOptions.SetTextRenderingMode(visual,
			_isAntialiased ? TextRenderingMode.Antialias : TextRenderingMode.Alias);
	}

	private void SetRenderScale(double scale)
	{
		_host.RenderScaling = scale;
		PixelSnapping.Scale = scale;
	}

	private void DisableAntialiasing()
	{
		_isAntialiased = false;
		ApplyAntialiasing(_host.GetTopLevel());
	}

	private static TextBlock CreateLoadingScreen() =>
		new()
		{
			Text = $"Loading {GameName}'s Autoloads\u2026\nThis shouldn't take long.",
			FontFamily = new FontFamily("sans-serif"),
			FontWeight = FontWeight.Regular,
			FontSize = 48,
			Foreground = Brushes.White,
			HorizontalAlignment = HorizontalAlignment.Center,
			VerticalAlignment = VerticalAlignment.Center,
			TextAlignment = TextAlignment.Center
		};

	// Buckets by diagonal, expressed as the height of a 16:9 window with the same diagonal, so the thresholds sit
	// halfway between standard resolutions (720p, 900p, 1080p, 1440p, and 2160p)
	private static float GetRenderScale(Vector2I size)
	{
		var diagonal = Math.Sqrt((double)size.X * size.X + (double)size.Y * size.Y);
		var height = diagonal * 9 / Math.Sqrt(16 * 16 + 9 * 9);

		Log.Debug(
			"Window resolution: {Size} (Diagonal={Diagonal:F2}, EquivalentHeight={EquivalentHeight:F2})",
			size, diagonal, height);

		return height switch
		{
			< (720 + 900) / 2d => 0.75f,
			< (900 + 1080) / 2d => 0.875f,
			< (1080 + 1440) / 2d => 1f,
			< (1440 + 2160) / 2d => 1.25f,
			_ => 1.5f
		};
	}

	private static void OnAvaloniaUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs args)
	{
		args.Handled = true;
		Log.Error(args.Exception, GameName + " mitigated an unhandled exception in Avalonia");
	}

	private void OnHostProcessing(double delta)
	{
		_processStartTicks = Time.GetTicksUsec();
		_dispatcher?.OnUiProcess(delta);
	}

	private void OnHostProcessed(double delta) =>
		_lastUiProcessTime = (Time.GetTicksUsec() - _processStartTicks) / (double)TimeSpan.MicrosecondsPerSecond;

	private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
	{
		if (e.PropertyName is nameof(MainViewModel.IsRendered))
			_host.Visible = _viewModel!.IsRendered;
	}

	private void OnAutoloadsReady()
	{
		Main.AutoloadsReady -= OnAutoloadsReady;
		SwapToRealUi();
	}

	private void RegisterMessages()
	{
		WeakReferenceMessenger.Default.Register<Ui, SetUiRenderScaleMessage>(
			this, static (ui, message) => ui.SetRenderScale(message.Value));

		WeakReferenceMessenger.Default.Register<Ui, DisableUiAntialiasingMessage>(
			this, static (ui, _) => ui.DisableAntialiasing());

		// Deferred, as the request may come from the UI being torn down (e.g., the console)
		WeakReferenceMessenger.Default.Register<Ui, RestartUiMessage>(
			this, static (ui, _) => Callable.From(ui.RestartUi).CallDeferred());
	}

	private void RestartUi()
	{
		if (_viewModel is null)
			return;

		Log.Information("Restarting {Class}...", nameof(Ui));

		DisposeRealUi();
		SwapToRealUi();
	}

	private void DisposeRealUi()
	{
		_viewModel?.PropertyChanged -= OnViewModelPropertyChanged;
		_viewModel?.Dispose();
		_services?.Dispose();

		if (_locator is not null)
			Application.Current!.DataTemplates.Remove(_locator);

		if (Performance.HasCustomMonitor(ProcessTimeMonitor))
			Performance.RemoveCustomMonitor(ProcessTimeMonitor);

		_viewModel = null;
		_locator = null;
		_services = null;
		_dispatcher = null;
	}

	private void SwapToRealUi()
	{
		Log.Debug("Swapping loading UI to real UI...");
		var stopwatch = Stopwatch.StartNew();

		try
		{
			var collection = new ServiceCollection();
			collection.AddServices();

			var services = _services = collection.BuildServiceProvider();
			_dispatcher = services.GetRequiredService<DispatcherService>();

			var locator = _locator = services.GetRequiredService<ViewLocatorService>();
			Application.Current!.DataTemplates.Add(locator);

			Performance.AddCustomMonitor(
				ProcessTimeMonitor,
				// A hidden host does no work at all
				Callable.From(() => _host.Visible ? _lastUiProcessTime : 0d),
				[],
				Performance.MonitorType.Time);

			// Again, should the window have changed size since, and before the real UI is laid out. The scale doesn't
			// follow later window resizes.
			SetRenderScale(GetRenderScale(GetWindow().Size));
			Log.Debug("Initial {Class} render scale: {Scale}", nameof(Ui), _host.RenderScaling);

			var viewModel = _viewModel = services.Create<MainViewModel>();
			_host.Control = locator.Build(viewModel);

			_host.Visible = viewModel.IsRendered;
			viewModel.PropertyChanged += OnViewModelPropertyChanged;

			stopwatch.Stop();
			Log.Debug("Swapped loading UI to real UI in {ElapsedMs:F3} ms", stopwatch.Elapsed.TotalMilliseconds);
		}
		catch (Exception exception)
		{
			var message = Main.FormatFailureMessage(
				$"{GameName} UI failed to swap to the real UI", exception,
				$"{GameName} UI may not appear as the real UI.");

			if (!Main.AskUser("UI Swap Failed", message))
				Main.FailFast(exception);

			QueueFree();
		}
	}
}

#endif
