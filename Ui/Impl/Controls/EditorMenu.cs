using Avalonia.Controls;
using AvaloniaEdit;

namespace EnsembleRoot.Ui.Controls;

/// <summary>Gives a text editor a context menu like a text box's, as AvaloniaEdit has none.</summary>
public static class EditorMenu
{
	public static void Apply(TextEditor editor)
	{
		(string Header, RoutedCommand Command)[] edits =
		[
			("Undo", ApplicationCommands.Undo),
			("Redo", ApplicationCommands.Redo),
			("Cut", ApplicationCommands.Cut),
			("Copy", ApplicationCommands.Copy),
			("Paste", ApplicationCommands.Paste),
			("Select All", ApplicationCommands.SelectAll)
		];

		var menu = new MenuFlyout();

		foreach (var (header, command) in edits)
		{
			if (editor.IsReadOnly && command != ApplicationCommands.Copy && command != ApplicationCommands.SelectAll)
				continue;

			var item = new MenuItem { Header = header, InputGesture = command.Gesture };

			item.Click += (_, _) => command.Execute(null, editor.TextArea);
			menu.Opening += (_, _) => item.IsEnabled = command.CanExecute(null, editor.TextArea);
			menu.Items.Add(item);
		}

		editor.ContextFlyout = menu;
	}
}
