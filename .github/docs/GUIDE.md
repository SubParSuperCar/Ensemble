# Ensemble: Player and Host Guide

Everything past the basics in the [**README**](../README.md): hosting and joining in depth, dedicated servers,
moderation, chat, the console, and choosing or troubleshooting a build. For how the game is made, see
[**TECHNICAL.md**](./TECHNICAL.md).

## Contents

1. [**Multiplayer**](#multiplayer)
2. [**Chat and the Profanity Filter**](#chat-and-the-profanity-filter)
3. [**The Console**](#the-console)
4. [**Builds in Detail**](#builds-in-detail)

---

## Multiplayer

Multiplayer is host-authoritative and peer-to-host over UDP (ENet), and everyone must run the **same version**. Traffic
is encrypted (DTLS), but players don't verify the host's identity yet, so it stops eavesdropping, not impersonation. A
host password only controls who can join, so don't use one that matters elsewhere.

### Hosting

Choose *Play &rarr; Multi-Player (Online) &rarr; Host (Server)*. Leave the port empty for the default (`7777`), and
optionally set a password and a client limit. Then share your address with joining players:

- **Same network (LAN):** run `log_lan_ip4_addr()` in the console (`` ` `` or `F9`).
- **Over the internet:** keep *Auto Forward Port (UPnP)* checked, then copy the join code from under the player list
  (`Tab`; it's hidden, since it contains your public IP address) and share it. If your router has UPnP turned off, or
  sits behind another NAT (e.g., CGNAT), forward the UDP port manually and share the address from `log_wan_ip4_addr()`
  instead.
- **Either way,** your firewall must let UDP traffic in on the port. Windows usually asks the first time you host, but
  an enabled Linux firewall (e.g., ufw or firewalld) blocks it silently: allow it, e.g., `sudo ufw allow 7777/udp`.

Ending a session others are in, by *Quit Session* or by closing the window, asks first, since it ends for everyone.

### Joining

Choose *Play &rarr; Multi-Player (Online) &rarr; Join (Client)*, then enter the host's address (or host name) and port,
or a single `<address>:<port>` code. Display names are remembered between sessions.

On macOS, joining a host on your own network needs permission. Allow it when macOS asks, then join again, as the first
attempt fails while it's asking. You can change it later under *System Settings &rarr; Privacy & Security &rarr; Local
Network*.

### Dedicated Servers

Run the executable headless with user arguments after `--`, e.g.,
`Ensemble.x86_64 --headless -- --port=7777 --password=abc --max-clients=8`. A `-server` download is always headless, so
it can leave `--headless` out. The same arguments work in a regular window, which then hosts as a player, joins, or
starts single-player instead of opening the menu.

| Argument                       | Short | Effect                                                         |
|--------------------------------|-------|----------------------------------------------------------------|
| `--port=PORT`                  | `p`   | Hosts on this UDP port (`7777` if left out)                    |
| `--password=TEXT`              | `pw`  | Asks joining players for this password                         |
| `--max-clients=COUNT`          | `mc`  | Limits how many players can be connected at once               |
| `--upnp`                       | `u`   | Asks the router to forward the port                            |
| `--profanity-filter=false`     | `pf`  | Turns the profanity filter off (it's on by default)            |
| `--disconnect-timeout=SECONDS` | `dt`  | Drops a silent player sooner or later than usual               |
| `--idle-timeout=SECONDS`       | `it`  | Kicks players who go that long without input                   |
| `--join=ADDRESS:PORT`          | `j`   | Joins a session instead of hosting one                         |
| `--name=NAME`                  | `n`   | Sets your display name (a dedicated server has none)           |
| `--single-player`              | `sp`  | Starts single-player instead of opening the menu (window only) |

Short forms take the same values, e.g., `--p=7777 --pw=abc`.

### What Everyone Shares

Players who join late receive the current state of every plot. Plot changes, placements, and deletions are
synchronized, and characters are replicated. A spawned creation is simulated by its plot's owner and streamed to
everyone else; when the owner leaves, the next one takes over, and the host steps in if a simulator stops responding.
Creations of different plots that come close share one simulator until they part.

The player list (`Tab`) shows each player's ping and packet loss, and dims players who have been away for a few minutes.

### Moderation

The host has authority over the session: they can clear any plot they occupy, change the gravity with `set_grav(3.7)`
(Mars-like; `set_grav()` resets it), and their chat messages bypass the profanity filter. From the console:

- `dmp_peers()` lists the peers, with their link stats.
- `kick_peer(player, "reason")` removes a player, and `ban_peer(player, "reason")` also bans their IP address for the
  rest of the session; both are in the player list's right-click menu too. A `player` is a peer ID, a player ID, or a
  display name.
- `ban_addr("address", "reason")` bans an address directly, kicking anyone connected from it; `dmp_bans()` lists the
  bans, and `unban_addr("address")` and `unban_all()` lift them.
- `kick_occupant(player)` kicks a player off a plot, which plot owners can also do on their own plots.

### Trying It Alone

To try a poor connection without outside players, run `set_net_sim(120, 40, 0.05)` (latency and jitter in
milliseconds, and a loss rate) on a client. To try multiplayer from one window, run
`host_server() join_mp("127.0.0.1")`: it starts a headless server on your machine and joins it (`stop_servers()` or
quitting stops it).

---

## Chat and the Profanity Filter

Chat happens in the Text Chat widget, which opens in multiplayer: press `/` to type and `Enter` to send. A message the
host turns away (say, for sending too fast) comes back to the box to send again. Nametags are colored per display name,
like in Roblox's legacy chat, joins and leaves are announced, and late joiners receive the recent history. The widget's
options can also save each session's chat to `user://chat_logs/` and read new messages aloud. The console offers
`chat("message")`, `dmp_chat()`, `set_chat_log_on(true)`, and `set_chat_tts_on(true)`.

The profanity filter masks profane words in chat (with `#`, or `<Redacted>` if nothing else remains), telling the sender
when it changed their message, and gives joining players with inappropriate display names the default name instead.
Hosts choose it in the host menu (on by default, and remembered), and can toggle it mid-session in the chat's options or
with `set_profanity_filter_on(false)`, or leave milder words unmasked with `set_profanity_filter_level`.

---

## The Console

The console (`` ` `` or `F9`) runs Lua. `help()` lists every function, and `help("creation")` lists those whose names
match. Run `dmp_inp_map()` for the full input map, including gamepad bindings.

- **Keeping builds:** `save_creation("castle")` saves your plot (`save_creation("castle", { preset = "optimal" })` for
  a smaller, checked file), and `load_creation("castle")` adds it to your plot again, even in another session. Saving
  over it keeps the previous version as `castle.bak.ensb`; `rm_creation("castle")` moves it to your Recycle Bin (or
  Trash), and `rm_creation("castle", true)` deletes it for good once you confirm.
- **Getting a build back:** when a session ends, whether you leave, quit, or lose the host, the plot you're on is saved
  as `autosave`, so `load_creation("autosave")` adds it to your plot in the next one. The one before it stays as
  `autosave.bak.ensb`. A crash skips this, so save anything you care about under its own name.
- **Sharing builds:** `load_creation` takes a path, too, so a file someone sent you can load from anywhere:
  `load_creation("/home/you/Downloads/castle.ensb")`, or `load_creation("C:/Users/You/Downloads/castle.ensb")` on
  Windows (with `/`, as Lua reads `\` as an escape). A relative one, such as `"../castle"`, starts from the folder your
  saves are in, which `dmp_saves()` shows.
- **Settings:** numbers read with your system's decimal separator unless you pick another culture
  (`set_culture("invariant")` for a period), `set_mouse_sens(2)` doubles how fast the mouse turns the camera, and
  `set_ui_accent("#3080FF")` picks an accent color instead of your system's.
- **Modest hardware:** `perf_mod()` trades looks for frame rate, and `set_watchdog_on(false, "slow")` keeps a long load
  from tripping the hang watchdog until `set_watchdog_on(true, "slow")`.
- **Restarting:** `restart()` relaunches the game and comes back to where you were: a client rejoins its host, a host
  hosts again with the same settings, single-player starts again, and from the menu it returns to the menu.

---

## Builds in Detail

### Which Download

Each platform has a lean ZIP. Windows and Linux have one for `x86_64` and one for Arm devices (`arm64`), such as a
Raspberry Pi or a Windows laptop on Arm. The `x86_64` and macOS builds also have a `-debug` ZIP that adds symbol files,
and a much smaller `-server` ZIP to host without playing. The `-jit` ZIP is for testing and troubleshooting.

To try the latest commit, run the
[Build Binaries (CI/CD)](https://github.com/SubParSuperCar/Ensemble/actions/workflows/bin.yml) workflow ("Run
workflow"; on a fork if you lack write access), then download the artifacts from the finished run.

### Arm Builds

The `arm64` builds run on 64-bit Arm Linux with Vulkan, such as a Raspberry Pi 4 or 5 on a 64-bit OS, and on Windows
on Arm. Native message boxes aren't available there.

### JIT Build

The regular builds are compiled ahead of time with NativeAOT: fast to start and run, but one download per platform. The
`-jit` ZIP instead runs Ensemble's code on the regular .NET runtime, which compiles it just in time (JIT). It is slower
to start, larger, and **not recommended for playing**, but it bundles both Windows and Linux (`x86_64`) in one download
and keeps every assembly and debug symbol as a separate file, which helps with testing and troubleshooting.

It is also a debug build: `F12` opens Avalonia's developer tools, the UI shows render overlays, `Pause` deliberately
hangs the main thread to test the watchdog, which then ends the game, and single-player starts with test assets and
players. Run `Ensemble.exe` (Windows) or `Ensemble.x86_64` (Linux) from the extracted folder; each uses its own
self-contained .NET runtime in its `data_EnsembleGame_<platform>_x86_64` folder, so keep those folders next to the
executables.

### Debug Symbols

NativeAOT stack traces name each method but have no line numbers, so in NativeAOT builds every logged exception is
followed by its `Native frames:` as module offsets (e.g., `EnsembleGame.so+0x7d805b`). The `-debug` ZIPs carry the
matching symbols to turn those into files and lines. Both ZIPs of a version share the same binaries, so offsets logged
by the lean build work too:

- **Linux:** pipe the log through the bundled script, e.g., `./symbolize.sh < log.txt` (needs `addr2line`).
- **Windows:** `llvm-symbolizer --obj=EnsembleGame.dll --relative-address <offset - 1>`, with `EnsembleGame.pdb` beside
  `EnsembleGame.dll`.
- **macOS:** `atos -o EnsembleGame.dylib.dSYM/Contents/Resources/DWARF/EnsembleGame.dylib -l 0 <offset - 1>`.

The `-jit` ZIP needs none of this: its stack traces already include parameter names and line numbers.

### Graphics

Ensemble renders through [Godot](https://godotengine.org)'s rendering hardware interface, with an embedded
[Avalonia UI](https://avaloniaui.net) overlay on top of it (through a heavily modified fork of
[Estragonia](https://github.com/MrJul/Estragonia)). Both use Vulkan directly on Windows and Linux, and Apple's native
Metal API on macOS. For troubleshooting on macOS, setting Godot's `rendering/rendering_device/driver.macos` project
setting to `vulkan` renders the 3D scene through [MoltenVK](https://github.com/KhronosGroup/MoltenVK) instead, but
without the Avalonia UI, since SkiaSharp's macOS build has no Vulkan support.
