using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.TextMate;
using EnsembleRoot.Ui.Abstractions;
using EnsembleRoot.Ui.Controls;
using EnsembleRoot.Ui.Extensions;
using EnsembleRoot.Ui.ViewModels;
using Serilog;
using TextMateSharp.Grammars;

namespace EnsembleRoot.Ui.Views;

public sealed partial class LuaEditorView : UserControl, IViewFor<LuaEditorViewModel>
{
	private const string LanguageExtension = ".lua";
	private const ThemeName SyntaxTheme = ThemeName.OneDark;
	private const int IndentationSize = 2;
	private const int RulerPosition = 60;
	private const double LogoSize = 48d;

	private TextMate.Installation? _textMate;

	public LuaEditorView()
	{
		InitializeComponent();
		EditorMenu.Apply(Editor);

		// A layer covers only the code, so the logo stays beside the line numbers as they widen. Their ruler adds 2 to
		// its left margin.
		Editor.TextArea.TextView.InsertLayer(
			new LuaLogo
			{
				HorizontalAlignment = HorizontalAlignment.Left,
				VerticalAlignment = VerticalAlignment.Bottom,
				Width = LogoSize,
				Height = LogoSize,
				Margin = new Thickness(2, 0, 0, 4),
				Opacity = 0.75,
				Effect = (IEffect)Application.Current!.FindResource("StrokeEffect")!,
				IsHitTestVisible = false
			},
			KnownLayer.Background,
			LayerInsertionPosition.Above);
	}

	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		Dispatcher.UIThread.Post(InitializeEditor, DispatcherPriority.Background);
	}

	// The installation subscribes to the shared document, so it would otherwise keep this view alive
	protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnDetachedFromVisualTree(e);

		_textMate?.Dispose();
		_textMate = null;
	}

	private void OnEditorTemplateApplied(object? sender, TemplateAppliedEventArgs e)
	{
		if (Editor.FindTemplateScrollViewer() is { } scrollViewer)
			ScrollBarInset.Apply(scrollViewer, Actions);
	}

	private void InitializeEditor()
	{
		if (_textMate is not null || VisualRoot is null)
			return;

		Log.Debug("Initializing {Control}...", nameof(Editor));
		var stopwatch = Stopwatch.StartNew();

		var registryOptions = new RegistryOptions(SyntaxTheme);
		_textMate = Editor.InstallTextMate(registryOptions);

		var language = registryOptions.GetLanguageByExtension(LanguageExtension);
		var scope = registryOptions.GetScopeByLanguageId(language.Id);
		_textMate.SetGrammar(scope);

		var options = Editor.Options;
		options.ShowSpaces = true;
		options.ShowTabs = true;
		options.ShowEndOfLine = true;
		options.HighlightCurrentLine = true;
		options.IndentationSize = IndentationSize;
		options.ShowColumnRulers = true;
		options.ColumnRulerPositions = [RulerPosition];

		stopwatch.Stop();
		Log.Debug("Initialized {Control} in {ElapsedMs:F3} ms", nameof(Editor), stopwatch.Elapsed.TotalMilliseconds);
	}
}
