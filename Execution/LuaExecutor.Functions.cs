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
			"Places an asset on your plot (cubes, degrees), resting on the floor by default"),
		(new LuaFunction(nameof(ban_addr), ban_addr), "address, reason?",
			"Kicks everyone at an IP address and bans it for the session"),
		(new LuaFunction(nameof(ban_peer), ban_peer), "player, reason?", "Bans a player's IP address for the session"),
		(new LuaFunction(nameof(cap_fps), cap_fps), "fps?", "Caps the frame rate (none or 0 uncaps it)"),
		(new LuaFunction(nameof(chat), chat), "message", "Sends a chat message"),
		(new LuaFunction(nameof(clr_insts), clr_insts), "", "Removes every instance from your plot"),
		(new LuaFunction(nameof(clr_log), clr_log), "", "Clears the log view"),
		(new LuaFunction(nameof(dmp_asm_info), dmp_asm_info), "", "Logs the build and the loaded assemblies"),
		(new LuaFunction(nameof(dmp_assets), dmp_assets), "", "Lists the assets with their IDs, caps, and properties"),
		(new LuaFunction(nameof(dmp_bans), dmp_bans), "", "Lists the banned addresses"),
		(new LuaFunction(nameof(dmp_chat), dmp_chat), "", "Logs the chat history"),
		(new LuaFunction(nameof(dmp_creation), dmp_creation), "plot_id?",
			"Logs a spawned creation's assemblies and simulator"),
		(new LuaFunction(nameof(dmp_draw_modes), dmp_draw_modes), "", "Lists the draw modes"),
		(new LuaFunction(nameof(dmp_env), dmp_env), "", "Logs every global in the Lua environment"),
		(new LuaFunction(nameof(dmp_inp_map), dmp_inp_map), "", "Logs every input action and its bindings"),
		(new LuaFunction(nameof(dmp_insts), dmp_insts), "plot_id?", "Lists a plot's instances"),
		(new LuaFunction(nameof(dmp_mats), dmp_mats), "",
			"Lists the materials with their IDs, densities, friction, and bounce"),
		(new LuaFunction(nameof(dmp_peers), dmp_peers), "", "Logs the session and its peers"),
		(new LuaFunction(nameof(dmp_plots), dmp_plots), "", "Lists the plots with their instances and occupants"),
		(new LuaFunction(nameof(dmp_saves), dmp_saves), "", "Lists the saved creations"),
		(new LuaFunction(nameof(dmp_scripts), dmp_scripts), "", $"Lists the scripts in {ScriptsDir}"),
		(new LuaFunction(nameof(dmp_vsync_modes), dmp_vsync_modes), "", "Lists the VSync modes"),
		(new LuaFunction(nameof(dmp_window_modes), dmp_window_modes), "", "Lists the window modes"),
		(new LuaFunction(nameof(gc), gc), "", "Runs a full garbage collection and logs the memory reclaimed"),
		(new LuaFunction(nameof(help), help), "query?, names_only?",
			"Lists the functions, or those whose names contain the query, with their help or by name alone"),
		(new LuaFunction(nameof(host_mp), host_mp),
			"{name, port, password, max_clients, upnp, disconnect_timeout, idle_timeout}?",
			"Hosts a multiplayer session, by default with the menu's remembered settings (timeouts in seconds; an " +
			"idle timeout kicks players without input that long)"),
		(new LuaFunction(nameof(host_server), host_server),
			"{port, password, max_clients, upnp, profanity_filter, disconnect_timeout, idle_timeout}?",
			"Starts a headless server on this machine and returns its PID once it listens"),
		(new LuaFunction(nameof(join_mp), join_mp), "address, {name, password}?",
			"Joins a session at host or host:port"),
		(new LuaFunction(nameof(kick_occupant), kick_occupant), "player", "Removes a player from their plot"),
		(new LuaFunction(nameof(kick_peer), kick_peer), "player, reason?", "Disconnects a player from the session"),
		(new LuaFunction(nameof(load_creation), load_creation), "name, password?",
			"Adds a saved creation to your plot through the network"),
		(new LuaFunction(nameof(loc_add_rand_insts), loc_add_rand_insts), "plot_id, count",
			"Scatters random instances on a plot"),
		(new LuaFunction(nameof(loc_clr_insts), loc_clr_insts), "plot_id", "Removes every instance from a plot"),
		(new LuaFunction(nameof(loc_load_creation), loc_load_creation), "plot_id, name, password?",
			"Adds a saved creation to a plot directly"),
		(new LuaFunction(nameof(loc_stress_test), loc_stress_test), "plot_id, count?, seconds?",
			"Measures frame times with random instances, returning the average and worst in ms"),
		(new LuaFunction(nameof(log_lan_ip4_addr), log_lan_ip4_addr), "", "Logs this machine's LAN IPv4 address"),
		(new LuaFunction(nameof(log_wan_ip4_addr), log_wan_ip4_addr), "",
			"Logs this network's public IPv4 address (asks api.ipify.org)"),
		(new LuaFunction(nameof(paint_all), paint_all), "",
			"Paints every paintable instance on your plot with the paint tool's brush"),
		(new LuaFunction(nameof(perf_mod), perf_mod), "render_scale?",
			"Turns off costly effects (antialiasing, sky, ocean, lights, shading), optionally rendering 3D smaller"),
		(new LuaFunction(nameof(print), print), "...", "Logs its arguments, showing tables' contents"),
		(new LuaFunction(nameof(quit), quit), "force?", "Quits the game (force skips the shutdown sequence)"),
		(new LuaFunction(nameof(redo), redo), "", "Redoes the last undone tool edit"),
		(new LuaFunction(nameof(restart), restart), "",
			"Restarts the game with the same arguments, or into a session like this one if it was given none"),
		(new LuaFunction(nameof(restart_ui), restart_ui), "",
			"Builds the UI anew, e.g., should it get stuck, closing its widgets and the console"),
		(new LuaFunction(nameof(rm_creation), rm_creation), "name, permanently?",
			"Moves a saved creation to the OS trash, or deletes it for good after a dialog"),
		(new LuaFunction(nameof(rm_insts), rm_insts), "instance_id, ...", "Removes instances from your plot by ID"),
		(new LuaFunction(nameof(run_script), run_script), "name",
			$"Runs a script from {ScriptsDir} and returns its results"),
		(new LuaFunction(nameof(save_creation), save_creation),
			"name, {plot_id, preset, format, compression, level, password, checksum}?",
			$"Saves a plot (yours by default) to {CreationsDir}; preset \"optimal\" compresses and checksums it"),
		(new LuaFunction(nameof(set_cam_fov), set_cam_fov), "degrees",
			"Sets the camera's vertical field of view, for this session"),
		(new LuaFunction(nameof(set_chat_log_on), set_chat_log_on), "is_on", "Turns chat file logging on or off"),
		(new LuaFunction(nameof(set_chat_tts_on), set_chat_tts_on), "is_on", "Turns reading chat aloud on or off"),
		(new LuaFunction(nameof(set_clock_offset), set_clock_offset), "seconds?",
			"Shifts the game's clock by seconds (none resets it)"),
		(new LuaFunction(nameof(set_construct_asset), set_construct_asset), "asset_id",
			"Picks the asset the construct (Place) tool places"),
		(new LuaFunction(nameof(set_construct_rot), set_construct_rot), "rx?, ry?, rz?",
			"Sets the construct tool's rotation in degrees"),
		(new LuaFunction(nameof(set_culture), set_culture), "name?",
			"Sets how numbers and dates read (e.g., \"en-US\" or \"invariant\"), remembered across launches (none " +
			"resets it to the system's)"),
		(new LuaFunction(nameof(set_discord_on), set_discord_on), "is_on",
			"Shows or hides your activity on Discord, remembered across launches"),
		(new LuaFunction(nameof(set_draw_mode), set_draw_mode), "mode?",
			"Draws the 3D view unshaded, as wireframe, and so on, by name or number (none draws it normally)"),
		(new LuaFunction(nameof(set_grav), set_grav), "m_per_s2?",
			"Sets the world's gravity for everyone (host only; none resets it to Earth's)"),
		(new LuaFunction(nameof(set_inst_prop), set_inst_prop), "instance_id, key, value?",
			"Sets an instance's property (nil resets it to the asset's default)"),
		(new LuaFunction(nameof(set_mouse_sens), set_mouse_sens), "multiplier?",
			"Scales how fast the mouse turns the camera, remembered across launches (none resets it)"),
		(new LuaFunction(nameof(set_net_sim), set_net_sim), "latency_ms?, jitter_ms?, loss?",
			"Simulates latency, jitter, and loss on incoming live state"),
		(new LuaFunction(nameof(set_paint), set_paint), "{color, material, apply_color, apply_material}",
			"Sets the paint tool's brush: a hex color, a material ID (-1 for none), and which of them it applies"),
		(new LuaFunction(nameof(set_plot), set_plot), "plot_id?, keeps_creation?",
			"Claims a plot, or leaves yours with none; a plot you leave last is cleared unless it keeps its creation"),
		(new LuaFunction(nameof(set_plot_simulator), set_plot_simulator), "plot_id, player?",
			"Overrides who simulates a plot's creation (host only; none resets it)"),
		(new LuaFunction(nameof(set_plot_spawned), set_plot_spawned), "is_spawned",
			"Spawns or despawns your plot's creation"),
		(new LuaFunction(nameof(set_profanity_filter_level), set_profanity_filter_level), "level?",
			"Masks only profanity at least as severe as level, from 1 to 4 (host only; none resets it to 1)"),
		(new LuaFunction(nameof(set_profanity_filter_on), set_profanity_filter_on), "is_on",
			"Turns the profanity filter on or off (host only)"),
		(new LuaFunction(nameof(set_sky_time), set_sky_time), "hours?",
			"Sets the time of day in hours, or follows the system clock with none"),
		(new LuaFunction(nameof(set_static_shader_on), set_static_shader_on), "is_on",
			"Shows or hides the temporal static shader"),
		(new LuaFunction(nameof(set_stats_on), set_stats_on), "is_on",
			"Shows or hides the stats overlay (also F3), remembered across launches"),
		(new LuaFunction(nameof(set_time_scale), set_time_scale), "scale?",
			"Slows the world down in single-player (none resets it)"),
		(new LuaFunction(nameof(set_tool_on), set_tool_on), "tool, is_on",
			"Turns the construct, destruct, property, or paint tool on or off"),
		(new LuaFunction(nameof(set_ui_accent), set_ui_accent), "hex_color?",
			"Sets the UI's accent color, or follows the system's again with none"),
		(new LuaFunction(nameof(set_ui_anims_on), set_ui_anims_on), "is_on",
			"Turns the UI's animations on or off, remembered across launches, from the next one"),
		(new LuaFunction(nameof(set_ui_dark_theme_on), set_ui_dark_theme_on), "is_on?",
			"Picks the dark or light UI theme, or the system's with none"),
		(new LuaFunction(nameof(set_ui_scale), set_ui_scale), "scale", "Sets the UI render scale"),
		(new LuaFunction(nameof(set_vol), set_vol), "volume?",
			"Sets the game's volume from 0 to 1, remembered across launches (none resets it)"),
		(new LuaFunction(nameof(set_vsync_mode), set_vsync_mode), "mode", "Sets the VSync mode by name or number"),
		(new LuaFunction(nameof(set_watchdog_on), set_watchdog_on), "is_on, token",
			"Turns the hang watchdog off or back on for a token (any string); it stays off while any token keeps it off"),
		(new LuaFunction(nameof(set_widget), set_widget), "title, is_open?, is_maximized?",
			"Opens or closes, and maximizes or restores, a widget by its title (maximizing opens it)"),
		(new LuaFunction(nameof(set_window_mode), set_window_mode), "mode",
			"Sets the window mode (e.g., \"fullscreen\" or \"windowed\") by name or number"),
		(new LuaFunction(nameof(start_sp), start_sp), "name?",
			"Starts a single-player session, by default with the remembered name"),
		(new LuaFunction(nameof(stop_servers), stop_servers), "",
			$"Stops the headless servers {nameof(host_server)} started"),
		(new LuaFunction(nameof(stop_session), stop_session), "", "Ends the current session"),
		(new LuaFunction(nameof(tp_char), tp_char), "player? | x, y, z",
			"Teleports your character to a player or position, or resets it with none"),
		(new LuaFunction(nameof(trace_frames), trace_frames), "seconds?",
			"Measures frames for seconds (5 by default) and logs where their time goes"),
		(new LuaFunction(nameof(tts), tts), "text, culture?, rate?, pitch?, volume?", "Reads text aloud"),
		(new LuaFunction(nameof(unban_addr), unban_addr), "address", "Lifts an address's ban"),
		(new LuaFunction(nameof(unban_all), unban_all), "", "Lifts every ban"),
		(new LuaFunction(nameof(undo), undo), "", "Undoes the last tool edit"),
		(new LuaFunction(nameof(wait), wait), "seconds?",
			"Yields for seconds (a frame by default) and returns the time waited")
	];

	private static void InjectCustomFunctions(LuaTable env)
	{
		foreach (var (function, _, _) in Functions)
			env[function.Name] = function;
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

		Log.Error("{Function} is only available in Single-Player, since it edits plots directly", function);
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
			name is not { Length: > 0 and <= MaxFileNameLength } || name[0] is '.' || name[^1] is '.' or ' ' ||
			!name.All(static c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '-' or '_' or '.'))
		{
			Log.Error(
				"Invalid name {Name}: use up to {Max} letters, digits, spaces, '-', '_', and '.'",
				name, MaxFileNameLength);

			return null;
		}

		var fileName = Path.HasExtension(name) ? name : name + defaultExtension;
		return Path.Join(ProjectSettings.GlobalizePath(directory), fileName);
	}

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
		private Quaternion GetRotationArguments(int index) =>
			Quaternion.FromEuler(new Vector3(
				float.DegreesToRadians(context.GetArgumentOrDefault(index, 0f)),
				float.DegreesToRadians(context.GetArgumentOrDefault(index + 1, 0f)),
				float.DegreesToRadians(context.GetArgumentOrDefault(index + 2, 0f)))).Normalized();
	}
}
