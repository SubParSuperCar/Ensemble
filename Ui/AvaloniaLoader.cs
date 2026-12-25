#if DEDICATED_SERVER
using Godot;

namespace EnsembleRoot.Ui;

// project.godot names this script, so a server, which has no UI, still needs the class
public partial class AvaloniaLoader : Node
{
	public override void _Ready() => QueueFree();
}

#else
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Rendering.Composition;
using Estragonia;
using Fonts.Avalonia.JetBrainsMono;
using Godot;
using Logger = Avalonia.Logging.Logger;
#if !NATIVE_AOT || GODOT_LINUXBSD
using EnsembleRoot.Common.Interop;
#endif

namespace EnsembleRoot.Ui;

public partial class AvaloniaLoader : Node
{
	public override void _Ready()
	{
		if (!Main.IsHeadlessServer)
			Load();

		QueueFree();
	}

	private static void Load()
	{
		Console.WriteLine("Configuring Avalonia UI...");
		var stopwatch = Stopwatch.StartNew();

		try
		{
#if !NATIVE_AOT || GODOT_LINUXBSD
			HarfBuzzIsolation.Apply();
#endif

			AppBuilder
				.Configure<App>()
				.UseGodot()
				.WithJetBrainsMonoFont()
				.With(new SkiaOptions
				{
					// Up from Avalonia's 28.125 MiB default; one 4K RGBA8 surface alone is ~31.6 MiB
					MaxGpuResourceSizeBytes = 32 * 1024 * 1024
				})
				.With(new CompositionOptions
				{
					// Redraws the changed regions apart, rather than one rectangle spanning them all (e.g., the clock
					// and a spinner across the screen, and every widget between them)
					UseRegionDirtyRectClipping = true
				})
				.With(new GodotPlatformOptions { ProcessInterval = Ui.ProcessInterval })
				.SetupWithGodot();

			Logger.Sink = new AvaloniaLog();

			stopwatch.Stop();
			Console.WriteLine(string.Create(
				CultureInfo.InvariantCulture,
				$"Configured Avalonia UI in {stopwatch.Elapsed.TotalMilliseconds:F3} ms"));
		}
		catch (Exception exception)
		{
			var message = Main.FormatFailureMessage(
				"Avalonia UI failed to configure", exception, $"{GameName} UI may not appear.");

			if (!Main.AskUser("Avalonia UI Config Failed", message))
				Main.FailFast(exception);
		}
	}
}

#endif
