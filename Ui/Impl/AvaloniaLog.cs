using Avalonia;
using Avalonia.Logging;
using LogEventLevel = Avalonia.Logging.LogEventLevel;

namespace EnsembleRoot.Ui;

/// <summary>
///     Forwards Avalonia's own warnings and errors to the game's logs, formatted as Avalonia's trace sink formats them,
///     so the log files and the in-game log output carry them too.
/// </summary>
/// <remarks>
///     Its levels and message templates match Serilog's, so they pass through. Binding failures are debug: compiled
///     bindings catch the game's own at build time, which leaves those in third-party templates (e.g.,
///     LoadingIndicator's). Avalonia calls in from any thread, and it starts before the game's logger, which drops what
///     it logs until then.
/// </remarks>
internal sealed class AvaloniaLog : ILogSink
{
	public bool IsEnabled(LogEventLevel level, string area) => level >= LogEventLevel.Warning;

	public void Log(LogEventLevel level, string area, object? source, string messageTemplate) =>
		Log(level, area, source, messageTemplate, []);

	// ReSharper disable once TemplateIsNotCompileTimeConstantProblem
#pragma warning disable CA2254
	public void Log(
		LogEventLevel level, string area, object? source, string messageTemplate, params object?[] propertyValues)
	{
		if (IsEnabled(level, area))
			Serilog.Log.Write(
				area is LogArea.Binding ? Serilog.Events.LogEventLevel.Debug : (Serilog.Events.LogEventLevel)level,
				$"[{area}] {messageTemplate}{FormatSource(source)}", propertyValues);
	}
#pragma warning restore CA2254

	private static string FormatSource(object? source) =>
		source switch
		{
			null => string.Empty,
			StyledElement { Name: { } name } element => $" ({element.GetType().Name} #{name})",
			_ => $" ({source.GetType().Name})"
		};
}
