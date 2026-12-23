using System;
using Avalonia;
using Avalonia.Input.Platform;
using Avalonia.Platform;

namespace Estragonia;

internal sealed class GodotWindowingPlatform : IWindowingPlatform
{
	public IWindowImpl CreateWindow()
	{
		var platformGraphics = AvaloniaLocator.Current.GetService<IPlatformGraphics>() as IGodotPlatformGraphics;
		var clipboard = AvaloniaLocator.Current.GetService<IClipboard>();

		if (platformGraphics is null || clipboard is null)
			throw new InvalidOperationException(
				"GodotPlatform isn't initialized - call UseGodot().SetupWithGodot() first"
			);

		return new GodotWindowImpl(platformGraphics, clipboard, GodotPlatform.Compositor);
	}

	public IWindowImpl CreateEmbeddableWindow() =>
		throw new NotImplementedException("Embeddable windows aren't implemented yet");

	public ITopLevelImpl CreateEmbeddableTopLevel() =>
		throw new NotImplementedException("Embeddable top levels aren't implemented yet");

	public ITrayIconImpl? CreateTrayIcon() =>
		OperatingSystem.IsLinux() ? FreeDesktopTrayIcon.TryCreate() : new GodotTrayIconImpl();

	public void GetWindowsZOrder(ReadOnlySpan<IWindowImpl> windows, Span<long> zOrder) => zOrder.Clear();
}
