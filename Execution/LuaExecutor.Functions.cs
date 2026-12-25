using System.Globalization;
using EnsembleRoot.Common.Utils;
using EnsembleRoot.GdCore.Players;
using EnsembleRoot.GdCore.Plots;
using EnsembleRoot.Scripts.Plots;
using EnsembleRoot.Sessions.Api;
using Godot;
using Lua;
using Serilog;

namespace EnsembleRoot.Execution;

public static partial class LuaExecutor
{
	private const int MaxFileNameLength = 64;

	// Shown by help(), whose header explains the parameter notation
	private static readonly (LuaFunction Function, string Parameters, string Description)[] Functions =
	[
		(new LuaFunction(nameof(add_inst), add_inst), "asset_id, x?, y?, z?, rx?, ry?, rz?",
			"Places asset on your plot (cubes, degrees); rests on floor by default"),
		(new LuaFunction(nameof(ban_addr), ban_addr), "address, reason?",
			"Kicks everyone at IP address and bans it for session"),
		(new LuaFunction(nameof(ban_peer), ban_peer), "player, reason?", "Bans player's IP address for session"),
		(new LuaFunction(nameof(cap_fps), cap_fps), "fps?", "Caps frame rate (none or 0 uncaps)"),
		(new LuaFunction(nameof(chat), chat), "message", "Sends chat message"),
		(new LuaFunction(nameof(clr_insts), clr_insts), "", "Removes all instances from your plot"),
		(new LuaFunction(nameof(clr_log), clr_log), "", "Clears log view"),
		(new LuaFunction(nameof(dmp_asm_info), dmp_asm_info), "", "Logs build and loaded assemblies"),
		(new LuaFunction(nameof(dmp_assets), dmp_assets), "", "Lists assets with IDs, caps, and properties"),
		(new LuaFunction(nameof(dmp_bans), dmp_bans), "", "Lists banned addresses"),
		(new LuaFunction(nameof(dmp_chat), dmp_chat), "", "Logs chat history"),
		(new LuaFunction(nameof(dmp_creation), dmp_creation), "plot_id?",
			"Logs spawned creation's assemblies and simulator"),
		(new LuaFunction(nameof(dmp_draw_modes), dmp_draw_modes), "", "Lists draw modes"),
		(new LuaFunction(nameof(dmp_env), dmp_env), "", "Logs all globals in Lua environment"),
		(new LuaFunction(nameof(dmp_inp_map), dmp_inp_map), "", "Logs input actions and bindings"),
		(new LuaFunction(nameof(dmp_insts), dmp_insts), "plot_id?", "Lists plot's instances"),
		(new LuaFunction(nameof(dmp_mats), dmp_mats), "", "Lists materials with IDs, densities, friction, and bounce"),
		(new LuaFunction(nameof(dmp_peers), dmp_peers), "", "Logs session and peers"),
		(new LuaFunction(nameof(dmp_plots), dmp_plots), "", "Lists plots with instances and occupants"),
		(new LuaFunction(nameof(dmp_saves), dmp_saves), "", "Lists saved creations"),
		(new LuaFunction(nameof(dmp_scripts), dmp_scripts), "", $"Lists scripts in {ScriptsDir}"),
		(new LuaFunction(nameof(dmp_vsync_modes), dmp_vsync_modes), "", "Lists VSync modes"),
		(new LuaFunction(nameof(dmp_window_modes), dmp_window_modes), "", "Lists window modes"),
		(new LuaFunction(nameof(gc), gc), "", "Runs full garbage collection, logs memory reclaimed"),
		(new LuaFunction(nameof(help), help), "query?, names_only?",
			"Lists functions (or those named like query) with help, or names only"),
		(new LuaFunction(nameof(host_mp), host_mp),
			"{name, port, password, max_clients, upnp, disconnect_timeout, idle_timeout}?",
			"Hosts multiplayer session, by default with menu's settings (timeouts in seconds; idle timeout kicks " +
			"players without input that long)"),
		(new LuaFunction(nameof(host_server), host_server),
			"{port, password, max_clients, upnp, profanity_filter, disconnect_timeout, idle_timeout}?",
			"Starts headless server on this machine, returns PID once listening"),
		(new LuaFunction(nameof(join_mp), join_mp), "address, {name, password}?", "Joins session at host or host:port"),
		(new LuaFunction(nameof(kick_occupant), kick_occupant), "player", "Removes player from their plot"),
		(new LuaFunction(nameof(kick_peer), kick_peer), "player, reason?", "Disconnects player from session"),
		(new LuaFunction(nameof(load_creation), load_creation), "name_or_path, password?",
			"Adds saved creation to your plot via network"),
		(new LuaFunction(nameof(loc_add_rand_insts), loc_add_rand_insts), "plot_id, count",
			"Scatters random instances on plot"),
		(new LuaFunction(nameof(loc_clr_insts), loc_clr_insts), "plot_id", "Removes all instances from plot"),
		(new LuaFunction(nameof(loc_load_creation), loc_load_creation), "plot_id, name_or_path, password?",
			"Adds saved creation to plot directly"),
		(new LuaFunction(nameof(loc_stress_test), loc_stress_test), "plot_id, count?, seconds?",
			"Measures frame times with random instances; returns average and worst (ms)"),
		(new LuaFunction(nameof(log_lan_ip4_addr), log_lan_ip4_addr), "", "Logs machine's LAN IPv4 address"),
		(new LuaFunction(nameof(log_wan_ip4_addr), log_wan_ip4_addr), "",
			"Logs network's public IPv4 address (asks api.ipify.org)"),
		(new LuaFunction(nameof(paint_all), paint_all), "",
			"Paints all paintable instances on your plot with paint tool's brush"),
		(new LuaFunction(nameof(perf_mod), perf_mod), "render_scale?",
			"Turns off costly effects (antialiasing, sky, ocean, grass, lights, shading); can render 3D smaller"),
		(new LuaFunction(nameof(print), print), "...", "Logs arguments, showing table contents"),
		(new LuaFunction(nameof(quit), quit), "force?", "Quits game (force skips shutdown sequence)"),
		(new LuaFunction(nameof(redo), redo), "", "Redoes last undone tool edit"),
		(new LuaFunction(nameof(restart), restart), "",
			"Restarts game into session like this one, or to menu outside one"),
		(new LuaFunction(nameof(restart_ui), restart_ui), "",
			"Rebuilds UI (e.g., if stuck), closing widgets and console"),
		(new LuaFunction(nameof(rm_creation), rm_creation), "name, permanently?",
			"Moves saved creation to OS trash, or deletes it for good after dialog"),
		(new LuaFunction(nameof(rm_insts), rm_insts), "instance_id, ...", "Removes instances from your plot by ID"),
		(new LuaFunction(nameof(run_script), run_script), "name",
			$"Runs script from {ScriptsDir}, returns its results"),
		(new LuaFunction(nameof(save_creation), save_creation),
			"name, {plot_id, preset, format, compression, level, password, checksum}?",
			$"Saves plot (yours by default) to {CreationsDir}; preset \"optimal\" compresses and checksums"),
		(new LuaFunction(nameof(set_cam_fov), set_cam_fov), "degrees",
			"Sets camera's vertical field of view for session"),
		(new LuaFunction(nameof(set_chat_log_on), set_chat_log_on), "is_on",
			"Turns chat file logging on/off; persists"),
		(new LuaFunction(nameof(set_chat_tts_on), set_chat_tts_on), "is_on",
			"Turns reading chat aloud on/off; persists"),
		(new LuaFunction(nameof(set_clock_offset), set_clock_offset), "seconds?",
			"Shifts game clock by seconds (none resets)"),
		(new LuaFunction(nameof(set_construct_asset), set_construct_asset), "asset_id",
			"Picks the asset construct (Place) tool places"),
		(new LuaFunction(nameof(set_construct_rot), set_construct_rot), "rx?, ry?, rz?",
			"Sets construct tool's rotation (degrees)"),
		(new LuaFunction(nameof(set_culture), set_culture), "name?",
			"Sets how numbers and dates read (e.g., \"en-US\", \"invariant\"); persists (none resets to system's)"),
		(new LuaFunction(nameof(set_discord_on), set_discord_on), "is_on",
			"Shows/hides your Discord activity; persists"),
		(new LuaFunction(nameof(set_draw_mode), set_draw_mode), "mode?",
			"Draws 3D view unshaded, as wireframe, etc., by name or number (none draws normally)"),
		(new LuaFunction(nameof(set_grav), set_grav), "m_per_s2?",
			"Sets world gravity for everyone (host only; none resets to Earth's)"),
		(new LuaFunction(nameof(set_inst_prop), set_inst_prop), "instance_id, key, value?",
			"Sets instance property (nil resets to asset's default)"),
		(new LuaFunction(nameof(set_mouse_sens), set_mouse_sens), "multiplier?",
			"Scales how fast mouse turns camera; persists (none resets)"),
		(new LuaFunction(nameof(set_net_sim), set_net_sim), "latency_ms?, jitter_ms?, loss?",
			"Simulates latency, jitter, and loss on incoming live state (none resets)"),
		(new LuaFunction(nameof(set_paint), set_paint), "{color, material, apply_color, apply_material}",
			"Sets paint brush: hex color, material ID (-1 for none), and which to apply"),
		(new LuaFunction(nameof(set_plot), set_plot), "plot_id?, keeps_creation?",
			"Claims plot, or leaves yours with none; last to leave clears it unless it keeps creation"),
		(new LuaFunction(nameof(set_plot_simulator), set_plot_simulator), "plot_id, player?",
			"Overrides who simulates plot's creation (host only; none resets)"),
		(new LuaFunction(nameof(set_plot_spawned), set_plot_spawned), "is_spawned",
			"Spawns/despawns your plot's creation"),
		(new LuaFunction(nameof(set_profanity_filter_level), set_profanity_filter_level), "level?",
			"Masks only profanity at least this severe, 1 to 4 (host only; none resets to 1)"),
		(new LuaFunction(nameof(set_profanity_filter_on), set_profanity_filter_on), "is_on",
			"Turns profanity filter on/off (host only); persists"),
		(new LuaFunction(nameof(set_sky_time), set_sky_time), "hours?",
			"Sets time of day (hours), or follows system clock with none"),
		(new LuaFunction(nameof(set_static_shader_on), set_static_shader_on), "is_on",
			"Shows/hides temporal static shader"),
		(new LuaFunction(nameof(set_stats_on), set_stats_on), "is_on", "Shows/hides stats overlay (also F3); persists"),
		(new LuaFunction(nameof(set_time_scale), set_time_scale), "scale?",
			"Slows world down in single-player (none resets)"),
		(new LuaFunction(nameof(set_tool_on), set_tool_on), "tool, is_on",
			"Turns construct, destruct, property, or paint tool on/off"),
		(new LuaFunction(nameof(set_ui_accent), set_ui_accent), "hex_color?",
			"Sets UI accent color, or follows system's with none"),
		(new LuaFunction(nameof(set_ui_anims_on), set_ui_anims_on), "is_on",
			"Turns UI animations on/off; persists, from next launch"),
		(new LuaFunction(nameof(set_ui_dark_theme_on), set_ui_dark_theme_on), "is_on?",
			"Picks dark or light UI theme, or system's with none"),
		(new LuaFunction(nameof(set_ui_scale), set_ui_scale), "scale", "Sets UI render scale"),
		(new LuaFunction(nameof(set_vol), set_vol), "volume?", "Sets game volume, 0 to 1; persists (none resets)"),
		(new LuaFunction(nameof(set_vsync_mode), set_vsync_mode), "mode", "Sets VSync mode by name or number"),
		(new LuaFunction(nameof(set_watchdog_on), set_watchdog_on), "is_on, token",
			"Turns hang watchdog off or back on for token (any string); off while any token holds it; " +
			"returns whether it changed"),
		(new LuaFunction(nameof(set_widget), set_widget), "title, is_open?, is_maximized?",
			"Opens/closes and maximizes/restores widget by title (maximizing opens it)"),
		(new LuaFunction(nameof(set_window_mode), set_window_mode), "mode",
			"Sets window mode (e.g., \"fullscreen\", \"windowed\") by name or number"),
		(new LuaFunction(nameof(start_sp), start_sp), "name?",
			"Starts single-player session, by default with remembered name"),
		(new LuaFunction(nameof(stop_servers), stop_servers), "",
			$"Stops headless servers {nameof(host_server)} started"),
		(new LuaFunction(nameof(stop_session), stop_session), "", "Ends current session"),
		(new LuaFunction(nameof(tp_char), tp_char), "player? | x, y, z",
			"Teleports your character to player or position, or resets it with none"),
		(new LuaFunction(nameof(trace_frames), trace_frames), "seconds?",
			"Measures frames for seconds (5 by default), logs where time goes"),
		(new LuaFunction(nameof(tts), tts), "text, culture?, rate?, pitch?, volume?", "Reads text aloud"),
		(new LuaFunction(nameof(unban_addr), unban_addr), "address", "Lifts address's ban"),
		(new LuaFunction(nameof(unban_all), unban_all), "", "Lifts all bans"),
		(new LuaFunction(nameof(undo), undo), "", "Undoes last tool edit"),
		(new LuaFunction(nameof(wait), wait), "seconds?",
			"Yields for seconds (a frame by default), returns time waited")
	];

	private static void InjectCustomFunctions(LuaTable env)
	{
		foreach (var (function, _, _) in Functions)
			env[function.Name] = function;

		// Lua's own exits the process under the engine, which aborts it (see quit)
		env["os"].Read<LuaTable>()["exit"] = new LuaFunction("exit", static (context, _) =>
		{
			GMain.Quit();
			return context.ReturnNothing();
		});
	}

	// Building actions need it, and the host explains a rejection only in its own debug log
	private static (GdPlot Plot, PlotHandle Handle)? GetEditablePlot(string function)
	{
		if (LocalPlot is { IsSpawned: false } plot && GPlotManager.LocalHandle is { } handle)
			return (plot, handle);

		Log.Error("{Function} needs a claimed plot that isn't spawned", function);
		return null;
	}

	// An omitted plot ID means the local plot
	private static GdPlot? FindPlot(int? plotId, string function)
	{
		if ((plotId ?? LocalPlot?.Id) is not { } id)
		{
			Log.Error("{Function} needs a plot ID or a claimed plot", function);
			return null;
		}

		var plot = GPlots.GetPlot(id);

		if (plot is null)
			Log.Error("Plot with ID {PlotId} not found", id);

		return plot;
	}

	private static GdPlot? FindDirectPlot(int plotId, string function)
	{
		if (GSessionManager.Mode is SessionMode.SinglePlayer)
			return FindPlot(plotId, function);

		Log.Error("{Function} needs a single-player session, since it edits plots directly", function);
		return null;
	}

	/// <summary>Finds a player by peer ID (a number), player ID, or, if unique, display name.</summary>
	private static GdPlayer? FindPlayer(LuaValue query)
	{
		var player = query.Type switch
		{
			LuaValueType.Number when ToInt(query) is { } peerId && GSessionManager.GetPeer(peerId) is { } peer =>
				GPlayers.GetPlayer(peer.PlayerId),
			LuaValueType.String => FindPlayerByIdOrName(query.Read<string>()),
			_ => null
		};

		if (player is null)
			Log.Error("Player {Query} not found", query);

		return player;
	}

	/// <summary>Like <see cref="FindPlayer(LuaValue)" />, but takes any peer ID, registered or not.</summary>
	private static int? FindPeerId(LuaValue query)
	{
		if (query.Type is not LuaValueType.Number)
			return FindPlayer(query) is { } player ? GSessionManager.GetPeerByPlayerId(player.Id)?.Id : null;

		if (ToInt(query) is { } peerId)
			return peerId;

		Log.Error("Invalid peer ID: {PeerId}", query);
		return null;
	}

	private static int? ToInt(LuaValue value) =>
		value.Type is LuaValueType.Number && value.Read<double>() is var number && double.IsInteger(number) &&
		number is >= int.MinValue and <= int.MaxValue
			? (int)number
			: null;

	private static GdPlayer? FindPlayerByIdOrName(string query)
	{
		var players = GPlayers.GetAll();

		if (players.FirstOrDefault(player => string.Equals(player.Id, query, StringComparison.Ordinal)) is { } byId)
			return byId;

		var named = players
			.Where(player => string.Equals(player.Name, query, StringComparison.Ordinal))
			.Take(2)
			.ToArray();

		if (named.Length > 1)
			Log.Error("Several players are named {Name}; use a peer or player ID instead", query);

		return named.Length is 1 ? named[0] : null;
	}

	// Plain names only, portable to every OS's file system
	private static string? GetUserFilePath(string directory, string name, string defaultExtension)
	{
		if (
			name is { Length: > 0 and <= MaxFileNameLength } && name[0] is not '.' && name[^1] is not ('.' or ' ') &&
			name.All(static c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.'))
			return Path.Join(ProjectSettings.GlobalizePath(directory), WithDefaultExtension(name, defaultExtension));

		Log.Error(
			"Invalid name {Name}: use up to {Max} letters, digits, spaces, '-', '_', and '.'", name, MaxFileNameLength);

		return null;
	}

	private static string WithDefaultExtension(string path, string extension) =>
		Path.HasExtension(path) ? path : path + extension;

	// A line per file, with its size and modification time
	private static (string Path, string Files) ListFiles(string directory, string pattern)
	{
		var info = new DirectoryInfo(ProjectSettings.GlobalizePath(directory));
		IEnumerable<FileInfo> files =
			info.Exists ? info.GetFiles(pattern).OrderBy(static file => file.Name, StringComparer.Ordinal) : [];

		var lines = files.Select(static file => string.Create(
			CultureInfo.InvariantCulture,
			$"{file.Name} ({ByteFormat.Humanize((ulong)file.Length)}, {file.LastWriteTime:yyyy-MM-dd HH:mm:ss})"));

		return (info.FullName, string.Join('\n', lines));
	}

	private static void LogInvalidOption(LuaValue key, LuaValue value, string[] keys) =>
		Log.Error("Invalid option: {Key} = {Value} (takes {Keys})", key, value, string.Join(", ", keys));

	extension(LuaFunctionExecutionContext context)
	{
		// An explicit nil skips an optional argument, too
		private bool IsArgumentOmitted(int index) =>
			!context.HasArgument(index) || context.GetArgument<LuaValue>(index).Type is LuaValueType.Nil;

		private T GetArgumentOrDefault<T>(int index, T fallback = default!) =>
			context.IsArgumentOmitted(index) ? fallback : context.GetArgument<T>(index);

		private T? GetArgumentOrNull<T>(int index) where T : struct =>
			context.IsArgumentOmitted(index) ? null : context.GetArgument<T>(index);

		private ValueTask<int> ReturnNothing() => new(context.Return());

		// Euler angles in degrees, like the Godot editor's, each 0 when omitted
		private bool TryGetRotationArguments(int index, out Quaternion rotation)
		{
			var degrees = new Vector3(
				context.GetArgumentOrDefault(index, 0f),
				context.GetArgumentOrDefault(index + 1, 0f),
				context.GetArgumentOrDefault(index + 2, 0f));

			rotation = Quaternion.FromEuler(new Vector3(
				float.DegreesToRadians(degrees.X),
				float.DegreesToRadians(degrees.Y),
				float.DegreesToRadians(degrees.Z))).Normalized();

			if (degrees.IsFinite())
				return true;

			Log.Error("Invalid rotation: {Degrees} (takes finite degrees)", degrees);
			return false;
		}
	}
}
