using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using EnsembleRoot.Ui.ViewModels;
using Godot;
using Application = Avalonia.Application;
using Environment = System.Environment;
using Geometry = Avalonia.Media.Geometry;
using Window = Godot.Window;

namespace EnsembleRoot.Ui;

/// <summary>The game's icon in the system tray, and its menu.</summary>
public static class Tray
{
	private const int IconSize = 64;
	private const int MenuIconScale = 4;

	// The desktop draws the menu, light or dark, and this stands out on both
	private static readonly IImmutableSolidColorBrush MenuIconBrush = Brushes.Gray;

	public static void Show(Action openConsole)
	{
		// Several running games' icons look alike
		var processId = Environment.ProcessId.ToString(CultureInfo.InvariantCulture);

		var icon = new TrayIcon
		{
			ToolTipText = $"{GameName} (PID {processId})",
			Icon = MenuHomeViewModel.Icon is { } bitmap
				? new WindowIcon(bitmap.CreateScaledBitmap(new PixelSize(IconSize, IconSize)))
				: null,
			Menu =
			[
				new NativeMenuItem($"Process ID: {processId}") { IsEnabled = false },
				new NativeMenuItemSeparator(),
				CreateItem($"Show {GameName}", "WindowIcon", BringToFront),
				CreateItem("Open Console", "ConsoleIcon", openConsole),
				CreateItem("Open User Data Folder", "FolderIcon", OpenUserDataFolder),
				new NativeMenuItemSeparator(),
				CreateItem("Quit", "CloseIcon", GMain.RequestQuit)
			]
		};

		icon.Clicked += static (_, _) => BringToFront();
		TrayIcon.SetIcons(Application.Current!, [icon]);
	}

	public static void Hide()
	{
		// None yet if the game quits while it starts
		if (Application.Current is { } application)
			TrayIcon.SetIcons(application, null);
	}

	private static NativeMenuItem CreateItem(string header, string iconKey, Action action)
	{
		var item = new NativeMenuItem(header) { Icon = RenderMenuIcon(iconKey) };
		item.Click += (_, _) => action();

		return item;
	}

	private static RenderTargetBitmap RenderMenuIcon(string key)
	{
		var icon = (Geometry)Application.Current!.FindResource(key)!;

		var bitmap = new RenderTargetBitmap(
			PixelSize.FromSize(new Size(16, 16), MenuIconScale), new Vector(96, 96) * MenuIconScale);

		using var context = bitmap.CreateDrawingContext();
		context.DrawGeometry(MenuIconBrush, null, icon);

		return bitmap;
	}

	private static void BringToFront()
	{
		var window = GMain.GetWindow();

		// Elsewhere, focusing a minimized window also restores it, and to the mode it had
		if (OperatingSystem.IsWindows() && window.Mode is Window.ModeEnum.Minimized)
			window.Mode = Window.ModeEnum.Windowed;

		window.GrabFocus();
	}

	private static void OpenUserDataFolder() => OS.ShellOpen(ProjectSettings.GlobalizePath(UserScheme));
}
