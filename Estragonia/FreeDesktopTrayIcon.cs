using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using Avalonia.Platform;
using SkiaSharp;

namespace Estragonia;

/// <summary>
///     Creates Avalonia's own Linux tray icon, which speaks D-Bus to the desktop and needs none of Avalonia's window
///     backends. Its class is internal, so accessors reach it.
/// </summary>
internal static class FreeDesktopTrayIcon
{
	private const string TypeName = "Avalonia.FreeDesktop.DBusTrayIconImpl, Avalonia.FreeDesktop";

	/// <summary>Null when there is no session bus.</summary>
	public static ITrayIconImpl? TryCreate()
	{
		var impl = Construct();

		if (!IsActive(impl))
		{
			((IDisposable)impl).Dispose();
			return null;
		}

		SetIconConverter(impl, ConvertIcon);
		return (ITrayIconImpl)impl;
	}

	// The width, the height, and straight-alpha ARGB pixels
	private static uint[] ConvertIcon(IWindowIconImpl? icon)
	{
		if (icon is null)
			return [];

		using var stream = new MemoryStream();
		icon.Save(stream);
		stream.Position = 0L;

		using var bitmap = SKBitmap.Decode(stream);
		return [(uint)bitmap.Width, (uint)bitmap.Height, .. bitmap.Pixels.Select(static color => (uint)color)];
	}

	[UnsafeAccessor(UnsafeAccessorKind.Constructor)]
	[return: UnsafeAccessorType(TypeName)]
	private static extern object Construct();

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "get_IsActive")]
	private static extern bool IsActive([UnsafeAccessorType(TypeName)] object impl);

	[UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_IconConverterDelegate")]
	private static extern void SetIconConverter(
		[UnsafeAccessorType(TypeName)] object impl,
		Func<IWindowIconImpl?, uint[]>? converter
	);
}
