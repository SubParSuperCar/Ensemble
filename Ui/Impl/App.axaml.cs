using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Reactive;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using CommunityToolkit.Mvvm.Messaging;
using EnsembleRoot.Common.Input;
using EnsembleRoot.Common.Messages;
using EnsembleRoot.Sessions;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.Extensions;
using Estragonia;
using Iciclecreek.Terminal;
using LiveMarkdown.Avalonia;
using Serilog;

namespace EnsembleRoot.Ui;

public sealed class App : Application
{
	public const string ShownClass = "shown";
	public const string HiddenClass = "hidden";

	private static readonly object FocusSinkToken = new();

	private static readonly FuncDataTemplate<string> ToolTipTextTemplate =
		new(static (text, _) => new WholeTextBlock { Text = text, TextWrapping = TextWrapping.Wrap });

	private Color? _accentOverride;

	private static bool IsInSession => SessionManager.Instance?.IsActive is true;

	public override void Initialize()
	{
		NumberBoxes.Register();
		PixelSnapping.Register();
		AvaloniaXamlLoader.Load(this);
	}

	public override void OnFrameworkInitializationCompleted()
	{
		AsyncImageLoader.DefaultDecoders = [SvgImageDecoder.Shared, DefaultBitmapDecoder.Shared];
		MarkdownRenderer.ConfigurePipeline += static pipeline => pipeline.UseMermaid();
		MarkdownNode.Register<MermaidBlockNode>();

		InputElement.KeyDownEvent.AddClassHandler<TopLevel>(OnKeyDownOrUp, RoutingStrategies.Tunnel);
		InputElement.KeyUpEvent.AddClassHandler<TopLevel>(OnKeyDownOrUp, RoutingStrategies.Tunnel);
		InputElement.PointerPressedEvent.AddClassHandler<TopLevel>(OnPointerPressed, RoutingStrategies.Tunnel);
		TemplatedControl.TemplateAppliedEvent.AddClassHandler<ToolTip>(OnToolTipTemplateApplied);

		var focusObserver = new AnonymousObserver<(object, RoutedEventArgs)>(OnFocusChanged);
		InputElement.GotFocusEvent.Raised.Subscribe(focusObserver);
		InputElement.LostFocusEvent.Raised.Subscribe(focusObserver);

		WeakReferenceMessenger.Default.Register<App, SetUiThemeMessage>(this,
			static (app, message) => app.RequestedThemeVariant = message.Value switch
			{
				true => ThemeVariant.Dark,
				false => ThemeVariant.Light,
				_ => ThemeVariant.Default
			});

		base.OnFrameworkInitializationCompleted();

#if DEBUG
		try
		{
			// F12 opens the Avalonia developer tools
			this.AttachDeveloperTools(static options => options.Gesture = KeyGesture.Parse("F12"));
		}
		catch (Exception exception)
		{
			Log.Error(exception, "Failed to attach Avalonia developer tools");
		}
#endif

		WeakReferenceMessenger.Default.Register<App, SetUiAccentColorMessage>(this,
			static (app, message) => app.SetAccentColor(message.Value));

		ApplyAccentColor();
		PlatformSettings?.ColorValuesChanged += OnColorValuesChanged;
	}

	private void OnColorValuesChanged(object? sender, PlatformColorValues e) => ApplyAccentColor();

	// Sinks game input while a text control has focus
	private static void OnFocusChanged((object Sender, RoutedEventArgs Args) value)
	{
		if (value.Args is not FocusChangedEventArgs focus)
			return;

		if (focus.NewFocusedElement is TextBox or TextArea or SelectableTextBlock or TerminalView)
		{
			if (InputSink.Sink.Acquire(FocusSinkToken))
				Log.Verbose("Sinking game input while {Control} has focus", focus.NewFocusedElement.GetType().Name);
		}
		else if (InputSink.Sink.Release(FocusSinkToken))
			Log.Verbose("Released game input from the UI's focus");
	}

	// Swallows Space, and Tab and the navigation keys while in session, to prevent unintended UI navigation
	private static void OnKeyDownOrUp(TopLevel topLevel, KeyEventArgs args)
	{
		if (InputSink.IsSunk)
			return;

		if (args.Key is Key.Space || (IsInSession && (args.Key is Key.Tab || IsNavigationKey(args.Key))))
			args.Handled = true;
	}

	// Pressing what can't take focus drops it, as pressing off the UI does (see Ui), so the input sink is released
	private static void OnPointerPressed(TopLevel topLevel, PointerPressedEventArgs args)
	{
		for (var visual = args.Source as Visual; visual is not (null or TopLevel); visual = visual.GetVisualParent())
			if (visual is InputElement { Focusable: true, IsEffectivelyEnabled: true })
				return;

		topLevel.FocusManager.Focus(null);
	}

	// Only text looks up data templates; a content template would also apply to controls, rebinding them
	private static void OnToolTipTemplateApplied(ToolTip toolTip, TemplateAppliedEventArgs args)
	{
		if (!toolTip.DataTemplates.Contains(ToolTipTextTemplate))
			toolTip.DataTemplates.Add(ToolTipTextTemplate);
	}

	private static bool IsNavigationKey(Key key) =>
		key is Key.Up or Key.Down or Key.Left or Key.Right or Key.PageUp or Key.PageDown or Key.Home or Key.End
			or Key.Enter;

	private void SetAccentColor(Godot.Color? color)
	{
		_accentOverride = color?.ToAvaloniaColor();
		ApplyAccentColor();
	}

	// The accent is made more vibrant in OKLCH so washed-out colors (e.g., brown) still stand out. Without one, the
	// theme's own shows.
	private void ApplyAccentColor()
	{
		if ((_accentOverride ?? PlatformSettings?.GetColorValues().AccentColor1) is not { A: > 0 } accent)
		{
			Resources.ThemeDictionaries.Remove(ThemeVariant.Default);
			Resources.ThemeDictionaries.Remove(ThemeVariant.Dark);

			return;
		}

		Resources.ThemeDictionaries[ThemeVariant.Default] = CreateAccentResources(accent.ToReadable(false));
		Resources.ThemeDictionaries[ThemeVariant.Dark] = CreateAccentResources(accent.ToReadable(true));
	}

	// Mirrors SimpleTheme's own accent opacity ramp
	private static ResourceDictionary CreateAccentResources(Color accent) =>
		new()
		{
			["HighlightBrush"] = new SolidColorBrush(accent),
			["HighlightForegroundBrush"] = new SolidColorBrush(accent.ContrastingForeground),
			["ThemeAccentBrush"] = new SolidColorBrush(accent, 0.8),
			["ThemeAccentBrush2"] = new SolidColorBrush(accent, 0.6),
			["ThemeAccentBrush3"] = new SolidColorBrush(accent, 0.4),
			["ThemeAccentBrush4"] = new SolidColorBrush(accent, 0.2)
		};
}
