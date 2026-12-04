using System.Diagnostics;
using System.Globalization;
using EnsembleRoot.Common.Audio;
using EnsembleRoot.Common.Text;
using EnsembleRoot.Common.Time;
using EnsembleRoot.Scripts.DiscordRichPresence;
using EnsembleRoot.Scripts.Sessions;
using Godot;
using Lua;
using Serilog;

// ReSharper disable InconsistentNaming

namespace EnsembleRoot.Execution;

public static partial class LuaExecutor
{
	// A 60 Hz frame, like Luau's task.wait()
	private const double DefaultWaitSeconds = 1 / 60d;

	// Keeps shifted dates well within DateTimeOffset's range
	private static readonly TimeSpan MaxClockOffset = TimeSpan.FromDays(100 * 365.25);

	// Task.Delay's limit
	private static readonly double MaxWaitSeconds = TimeSpan.FromMilliseconds(uint.MaxValue - 1).TotalSeconds;

	private static ValueTask<int> set_discord_on(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		DiscordRpc.IsEnabled = context.GetArgument<bool>(0);
		Log.Information("Set Discord Rich Presence to {IsOn}", DiscordRpc.IsEnabled);

		return context.ReturnNothing();
	}

	private static ValueTask<int> set_vol(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var volume = context.GetArgumentOrDefault(0, 1f);

		if (volume is not (>= 0 and <= 1))
		{
			Log.Error("Invalid volume: {Volume} (takes 0 to 1)", volume);
			return context.ReturnNothing();
		}

		Volume.Master = volume;
		Log.Information("Set volume to {Volume:P0}", Volume.Master);

		return context.ReturnNothing();
	}

	private static ValueTask<int> quit(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		// Through the engine: Environment.Exit leaves its main loop calling into a runtime that is shutting down, which
		// aborts the process
		if (context.GetArgumentOrDefault(0, false))
		{
			Log.Information("Force quitting...");
			((SceneTree)Engine.GetMainLoop()).Quit();
		}
		else
		{
			Log.Information("Quitting...");
			GMain.Quit();
		}

		return context.ReturnNothing();
	}

	private static ValueTask<int> restart(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		// The engine's arguments leave out the game's own, which follow "--". Without any of its own, the game comes
		// back to a session like the current one.
		string[] userArgs = OS.GetCmdlineUserArgs() is { Length: > 0 } given
			? given
			: [.. CommandLineSession.FormatCurrentSession()];

		Log.Information("Restarting...");
		OS.SetRestartOnExit(true, [.. OS.GetCmdlineArgs(), "--", .. userArgs]);
		GMain.Quit();

		return context.ReturnNothing();
	}

	private static ValueTask<int> set_culture(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var name = context.GetArgumentOrDefault<string?>(0);
		CultureInfo? culture;

		try
		{
			culture = name is null ? null : AppCulture.Find(name);
		}
		catch (CultureNotFoundException)
		{
			Log.Error("Unknown culture: {Name} (e.g., en-US, uk-UA, or invariant)", name);
			return context.ReturnNothing();
		}

		AppCulture.Set(culture);
		Log.Information(
			"Set culture to {Culture} ({Sample})", CultureInfo.CurrentCulture.DisplayName,
			string.Create(CultureInfo.CurrentCulture, $"{1234.5:N1}"));

		return context.ReturnNothing();
	}

	private static ValueTask<int> set_clock_offset(
		LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var seconds = context.GetArgumentOrDefault(0, 0d);

		if (!double.IsFinite(seconds) || Math.Abs(seconds) > MaxClockOffset.TotalSeconds)
		{
			Log.Error("Invalid clock offset: {Seconds} s", seconds);
			return context.ReturnNothing();
		}

		var offset = TimeSpan.FromSeconds(seconds);

		GTimeProvider.Source =
			offset == TimeSpan.Zero ? TimeProvider.System : new OffsetTimeProvider(TimeProvider.System, offset);

		Log.Information("Set clock offset to {Offset}", offset);

		return context.ReturnNothing();
	}

	private static ValueTask<int> tts(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var text = context.GetArgument<string>(0);
		var culture = context.GetArgumentOrDefault(1, "en");
		var rate = context.GetArgumentOrDefault(2, 1f);
		var pitch = context.GetArgumentOrDefault(3, 1f);
		var volume = context.GetArgumentOrDefault(4, 1f);

		TextToSpeech.Speak(text, culture, rate, pitch, volume, cancellationToken);

		return context.ReturnNothing();
	}

	// Takes and returns seconds, like Luau's task.wait(), which returns the time actually waited
	private static async ValueTask<int> wait(LuaFunctionExecutionContext context, CancellationToken cancellationToken)
	{
		var seconds = context.GetArgumentOrDefault(0, DefaultWaitSeconds);

		if (!double.IsFinite(seconds) || seconds < 0 || seconds > MaxWaitSeconds)
		{
			Log.Error("Invalid wait: {Seconds} s", seconds);
			return context.Return();
		}

		var stopwatch = Stopwatch.StartNew();
		await DelayAsync(TimeSpan.FromSeconds(seconds), cancellationToken).ConfigureAwait(true);

		return context.Return(stopwatch.Elapsed.TotalSeconds);
	}
}
