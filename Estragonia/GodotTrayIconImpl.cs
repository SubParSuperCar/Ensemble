using System;
using System.Collections.Generic;
using System.IO;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Godot;
using Image = Godot.Image;
using NativeMenu = Avalonia.Controls.NativeMenu;

namespace Estragonia;

/// <summary>
///     An <see cref="ITrayIconImpl" /> backed by a Godot <see cref="StatusIndicator" />, which only Windows and macOS
///     support. Its menu is flat: submenus, toggles, and gestures aren't implemented.
/// </summary>
internal sealed class GodotTrayIconImpl : ITrayIconImpl, INativeMenuExporter
{
	// Native menus show their icons unscaled
	private const int MenuIconSize = 16;

	private readonly StatusIndicator _indicator;
	private readonly List<NativeMenuItemBase> _items = [];
	private readonly PopupMenu _popup;

	public GodotTrayIconImpl()
	{
		_popup = new PopupMenu { Name = "Menu" };
		_popup.IdPressed += OnIdPressed;

		_indicator = new StatusIndicator { Name = "Tray Icon", Menu = "Menu", Visible = false };
		_indicator.AddChild(_popup);
		_indicator.Pressed += OnPressed;

		// Deferred, as the root may be busy adding the scene that asks for the icon
		((SceneTree)Engine.GetMainLoop()).Root.CallDeferred(Node.MethodName.AddChild, _indicator);
	}

	public void SetNativeMenu(NativeMenu? menu)
	{
		_popup.Clear();
		_items.Clear();

		foreach (var item in menu?.Items ?? [])
		{
			AddItem(item, _items.Count);
			_items.Add(item);
		}
	}

	public INativeMenuExporter MenuExporter => this;

	public Action? OnClicked { get; set; }

	public void SetIcon(IWindowIconImpl? icon)
	{
		using var stream = new MemoryStream();
		icon?.Save(stream);
		_indicator.Icon = icon is null ? null : LoadTexture(stream);
	}

	public void SetToolTipText(string? text) => _indicator.Tooltip = text ?? string.Empty;

	public void SetIsVisible(bool visible) => _indicator.Visible = visible;

	public void Dispose() => _indicator.QueueFree();

	private void AddItem(NativeMenuItemBase item, int id)
	{
		switch (item)
		{
			case NativeMenuItemSeparator:
				_popup.AddSeparator(string.Empty, id);
				break;

			case NativeMenuItem { Header: var header, Icon: { } icon }:
			{
				using var stream = new MemoryStream();
				icon.Save(stream, PngBitmapEncoderOptions.Default);
				_popup.AddIconItem(LoadTexture(stream, MenuIconSize), header, id);

				break;
			}

			case NativeMenuItem { Header: var header }:
				_popup.AddItem(header, id);
				break;
		}
	}

	private static ImageTexture LoadTexture(MemoryStream png, int? size = null)
	{
		using var image = new Image();
		image.LoadPngFromBuffer(png.ToArray());

		if (size is { } value)
			image.Resize(value, value, Image.Interpolation.Lanczos);

		return ImageTexture.CreateFromImage(image);
	}

	private void OnIdPressed(long id)
	{
		if (_items[(int)id] is INativeMenuItemExporterEventsImplBridge item)
			item.RaiseClicked();
	}

	private void OnPressed(long mouseButton, Vector2I mousePosition)
	{
		if ((MouseButton)mouseButton is MouseButton.Left)
			OnClicked?.Invoke();
	}
}
