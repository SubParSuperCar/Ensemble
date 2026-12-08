# Ensemble: Project Overview

A snapshot of Ensemble as it stood at **v0.61.7 (2026-12-08)**: what the game is, how large it is, how it is built,
what it does, and an honest assessment of its engineering. It describes the code as it exists; plans are marked as
plans. For the living references, see the [**README**](../.github/README.md) (players),
[**TECHNICAL.md**](../.github/TECHNICAL.md) (developers), [**LIVE-CREATIONS.md**](../.github/LIVE-CREATIONS.md)
(spawned creations), and the [**ROADMAP**](../.github/ROADMAP.md).

> [!NOTE]
> Unlike the other docs, this one is a dated snapshot, so it quotes measured numbers. They are reproducible with the
> method in [**Measuring**](#measuring), and they will go stale; a later overview should be a new snapshot, not an
> edit of this one.

## Contents

1. [**What Ensemble Is**](#what-ensemble-is)
2. [**Scale**](#scale)
3. [**Architecture**](#architecture)
4. [**Subsystems**](#subsystems)
5. [**Features**](#features)
6. [**Strengths**](#strengths)
7. [**Weaknesses and Risks**](#weaknesses-and-risks)
8. [**Observations**](#observations)
9. [**Measuring**](#measuring)

---

## What Ensemble Is

Ensemble is a free, open-source, multiplayer sandbox builder. Each player claims a plot, builds a creation on it from
blocks, wedges, beams, round shapes, and moving parts (motors, servos, hinges, pistons, suspensions, hover thrusters,
wing panels, seats, anchors), then spawns it into live physics to drive, fly, and crash it with others. Building is
collaborative: a plot has an owner and co-op occupants, and every change is shared live with the whole session.

It is the successor to **Baja Builders**, the author's Roblox game (roughly 2022 to 2025), and inherits its ideas:
grid placement with separating-axis overlap checks, plots with owners and occupants, host authority, Baja-Builders-
style selection (`Shift`-click, `Ctrl`-drag marquees), and a desktop of movable widgets. Leaving Roblox removed its
limits on physics, networking, and UI, and the cost is that Ensemble builds everything Roblox gave for free: the
session layer, replication, saving, the console, and the UI host.

The design philosophy, from the repo's `CLAUDE.md`:

- **Good enough, and uniform.** Neither perfection (it stalls) nor accretion (it reads like many hands). The code should
  read as if one careful author wrote it.
- **Simple for asset authors.** An asset is a model, a few parts, and authored Godot joints, not code.
- **Performance is a feature.** Fidelity is traded for frame rate where the difference is small (per-vertex shading).
- **The host is the authority.** Every world change is a validated action; even single-player takes the same path.

What sets it apart from similar games (Plane Crazy, Build a Boat, Flightpoint, and the like): it is a native,
self-hostable desktop game rather than a platform experience, with dedicated servers, an in-game Lua console that can
script nearly everything, documented physics internals, and an engineering culture (layer checks, analyzers, save-format
hardening) unusual for a hobby game. It is an alpha: the README says so, and much of what a player expects from a
finished building game (a saves menu, a move tool, a tutorial, a real map) is still on the roadmap.

---

## Scale

### Code

Lines in files tracked by git, by language, split into code, comment, and blank lines. "Ensemble" is everything
outside `Estragonia/` (the vendored UI bridge) and `addons/` (third-party Godot addons); nothing in either count is
generated, since build output and Godot's caches aren't tracked.

| Part       | Language      | Files |   Code | Comment | Blank |
|------------|---------------|------:|-------:|--------:|------:|
| Ensemble   | C#            |   413 | 24,118 |   2,048 | 6,893 |
| Ensemble   | AXAML         |    39 |  2,599 |      72 |   443 |
| Ensemble   | Godot shaders |    13 |    332 |      59 |   113 |
| Ensemble   | YAML (CI)     |     5 |    639 |      22 |   104 |
| Ensemble   | MSBuild, XML  |    14 |    536 |      33 |    58 |
| Ensemble   | Shell, Batch  |     6 |     99 |       7 |    29 |
| Ensemble   | Markdown      |    10 |  2,583 |       - |   446 |
| Ensemble   | Godot scenes  |    29 |  1,496 |       - |   348 |
| Estragonia | C#            |    55 |  4,341 |     599 | 1,093 |
| addons     | GDScript      |    58 |  7,355 |   1,367 | 2,242 |
| addons     | Godot shaders |     7 |  1,270 |     280 |   274 |

Of Ensemble's C#, 1,669 code lines are tests (29 files). Comments are 7.8% of its non-blank C# lines, most of them XML
docs on public APIs; plain `//` comments are kept for a non-obvious *why*. By the refinement ledger's raw-line method
(C# outside tests, AXAML, shaders, and scripts, blanks and comments included), Ensemble measured 25,936 lines on
2026-10-26 and **34,705** now: about a third more in six weeks, mostly live physics, painting, and UI.

Ensemble's C# by module (code lines; the layers are explained under [**Architecture**](#architecture)):

| Module                        | Files |  Code | What it holds                                                    |
|-------------------------------|------:|------:|------------------------------------------------------------------|
| `Scripts/`                    |    79 | 5,834 | Godot nodes: world, plots, live creations, assets, players, chat |
| `Ui/` (C#)                    |   108 | 5,646 | Avalonia views' code, view models, controls, services            |
| `Ui/` (AXAML)                 |    39 | 2,599 | Views, styles, icons                                             |
| `Execution/`                  |    16 | 2,470 | The Lua console: 91 functions and the value formatter            |
| `Sessions/`                   |    27 | 1,699 | Game-agnostic networking: transports, handshake, peers, RPC      |
| `Tests/`                      |    29 | 1,669 | xUnit v3 tests                                                   |
| `Tooling/`                    |    13 | 1,497 | Place, Delete, Edit, Paint tools, selection, undo                |
| `Common/`                     |    41 | 1,145 | Constants, text, input, bit codecs, logging, interop             |
| `Saving/`                     |    17 | 1,001 | Save format and pipeline                                         |
| `Core/`                       |    30 |   823 | The pure domain model (`EnsembleCore`)                           |
| `Replication/`                |    20 |   693 | The 11 network actions and 5 snapshots                           |
| `GdCore/`                     |    13 |   581 | Godot wrappers over Core, with signals                           |
| `build_assets/` (C#)          |     7 |   469 | Asset scripts (Motor, Servo, Piston, Suspension, Hover Thruster) |
| `Main.cs`, `Globals/`, others |    13 |   591 | Boot, global accessors, autoload attributes and generator        |

The largest classes are partial classes split by concern: `SessionManager` (9 files, 1,122 lines), `LiveCreation`
(6 files, 802), `PlotHandle` (7 files, 752), `PlayerHandle` (3 files, 677), and `LuaExecutor` (15 files, 3,029).

### Inventory

| Item                        | Count | Notes                                                                      |
|-----------------------------|------:|----------------------------------------------------------------------------|
| Lua console functions       |    91 | 13 groups, from building and saving to moderation and diagnostics          |
| Placeable assets            |    24 | 14 basic shapes, 9 advanced (moving or acting), 1 test; IDs 0 to 23        |
| Materials                   |     4 | Default, Debug, Grippy Rubber, Slick Ice (look, density, friction, bounce) |
| Network actions / snapshots |  11/5 | Every world change, and what late joiners receive                          |
| RPC methods                 |    17 | 8 accept any peer, each checking sender, then shape, then rate             |
| Autoloads                   |    14 | Created by `Main` from a source-generated registry                         |
| Godot signals               |    26 |                                                                            |
| Views / view models         | 33/31 | 8 widgets among them                                                       |
| Input actions               |    38 | In Godot's input map, most with gamepad bindings too                       |
| Shaders                     |    13 | 8 shaders and 5 includes (highlights, plot grid, lines, helix, static)     |
| Tests                       |   239 | 109 test methods, most of them theories                                    |
| NuGet packages              |    47 | Centrally versioned in `Directory.Packages.props`, analyzers included      |
| Tracked files               | 1,009 | 676 outside `Estragonia/` and `addons/`                                    |

### History

The repository's history starts on 2026-08-19 and held 855 commits and 128 version tags (`v0.1.0` on) before this
release's commits. Commits by month: 104 in August, 294 in September, 233 in October, 195 in November, and 29 so far in
December. 286 commits carry an `Assisted-by: Claude` trailer; the README's "AI Use" section describes the arrangement
(the author designs, lays out the UI, reviews every diff, and play-tests; models, icons, sounds, and the map are made by
people).

### Dependencies

| Area         | Packages and components                                                                             |
|--------------|-----------------------------------------------------------------------------------------------------|
| Engine       | Godot 4.7 (.NET), Jolt physics (built in), ENet and DTLS (built in)                                 |
| UI           | Avalonia 12.2 (Skia, HarfBuzz, X11, Wayland, Simple theme, ColorPicker, WebView), AvaloniaEdit with |
|              | TextMate, LiveMarkdown (with Mermaid and SVG), JetBrains Mono, LoadingIndicators, a terminal        |
|              | control, CommunityToolkit.Mvvm, ServiceScan (DI registration)                                       |
| Scripting    | LuaCSharp (Lua 5.2)                                                                                 |
| Persistence  | ZstdSharp, Konscious Argon2, .NET's Brotli, AES-GCM, and System.Text.Json                           |
| Diagnostics  | Serilog (console, files, expressions), Hardware.Info, MethodBoundaryAspect (Fody)                   |
| Platform     | TinyDialogsNet (native dialogs), DiscordRichPresence, BogaNet.TTS (text-to-speech)                  |
| Quality      | Meziantou.Analyzer, NsDepCop, xUnit v3; the .NET analyzers; JetBrains InspectCode and CleanupCode   |
| Godot addons | Terrain3D (built from a fork carrying a fix), Sky3D, Resonate, the Rider plugin                     |
| Vendored     | Estragonia, the Avalonia-in-Godot bridge, forked and heavily modified (4,341 code lines)            |

---

## Architecture

### Projects

| Project              | Role                                                                                     |
|----------------------|------------------------------------------------------------------------------------------|
| `EnsembleGame`       | The game: every module below except Core and Estragonia                                  |
| `EnsembleCore`       | `Core/`: plain C# domain data and rules, with no Godot reference at all                  |
| `EnsembleEstragonia` | `Estragonia/`: hosts Avalonia inside a Godot `Control`, sharing Godot's rendering device |
| `AutoloadGenerator`  | A Roslyn source generator that turns `[Autoload]` classes into a registry                |
| `Tests`              | xUnit v3 on Microsoft.Testing.Platform, referencing Core and the game                    |

### Layers

Inside `EnsembleGame`, each top-level folder is a namespace, and NsDepCop (`config.nsdepcop`) reports any dependency
that points up as a build warning, of which the build allows none. `Globals` (the managers' accessors) is imported
everywhere above the foundation, so it isn't drawn:

```mermaid
graph TD
    Ui["Ui: Avalonia views, view models, services"]
    Execution["Execution: Lua console"]
    Tooling["Tooling: tools, selection, undo"]
    Assets["build_assets: asset scripts"]
    Replication["Replication: actions, snapshots"]
    Scripts["Scripts: Godot nodes and managers"]
    GdCore["GdCore: Godot wrappers over Core"]
    Sessions["Sessions: game-agnostic networking"]
    Foundation["Common, Saving, Autoloading"]
    Core["EnsembleCore: pure domain"]
    Estragonia["EnsembleEstragonia"]

    Ui --> Execution
    Execution --> Tooling
    Ui --> Tooling
    Ui --> Estragonia
    Execution --> Replication
    Tooling --> Replication
    Tooling --> Scripts
    Replication --> Scripts
    Replication --> Sessions
    Assets --> Scripts
    Scripts --> GdCore
    Scripts --> Sessions
    GdCore --> Core
    GdCore --> Foundation
    Sessions --> Foundation
```

The reasoning behind the cuts:

- **Core is absolute.** Assets, plots, occupants, instances, and properties, as plain data with invariants (quotas,
  limits, ownership rules), and nothing about geometry, placement, or tools. That makes it trivially testable and keeps
  game rules from tangling with engine code. Geometry lives in `Scripts` (`AssetHandle`, `PlotPlacement`).
- **GdCore wraps Core** in Godot `RefCounted` objects with signals, so scene code and GDScript can observe changes. It
  is the only layer that sees Core directly; everything above goes through it.
- **Sessions knows no game.** Transports, the handshake, peers, rate limiting, and the action and snapshot registries
  are generic: an action is any `INetworkAction<TSelf>`, and `Replication` supplies the concrete ones. The network
  layer could carry another game unchanged.
- **Scripts never uses Replication.** Nodes react to state (GdCore signals) rather than to messages, so the same node
  code runs whether a change came from a local tool, a peer, a snapshot, or the console.
- **Only Ui touches Avalonia.** Godot reaches view models through one `DispatcherService`; code below `Ui` reaches it
  only by messages. The UI could be replaced without touching game code.
- **Godot sees only what it must.** Only each Godot class's main file is visible to the engine; partials and plain
  types live in `.gdignore`d `Impl/` folders, which keeps the editor's script scanning and UID cache small.

### How a change flows

Every world change, even in single-player, takes the same path through the host:

```mermaid
sequenceDiagram
    participant T as Tool or console
    participant S as SessionManager
    participant H as Host
    participant G as GdCore / Core
    participant N as Scripts nodes
    T->>S: action.Submit()
    S->>H: RpcRequestAction (or a local call when hosting)
    H->>H: rate limit, Validate, Rewrite
    H->>G: Apply on the host
    H-->>S: RpcConfirmAction to every synced peer
    S->>G: Apply on each peer
    G-->>N: signals (InstanceAdded, PlotSpawnedChanged, ...)
    N->>N: rebuild handles, highlights, live creations
```

Live physics is the exception by design: a spawned creation is simulated by one peer (its plot's owner, unless the
host decides otherwise) and streamed as bit-packed state through the host, which checks and relays it; everyone else
moves frozen proxies along a short replay. What must outlast a simulator (a motor's toggle, a thruster's power) travels
as reliable asset states. The four kinds of traffic (actions, streams, asset states, host broadcasts) are described in
[**TECHNICAL.md**](../.github/TECHNICAL.md#channels).

---

## Subsystems

**Startup.** Godot's autoload list holds only the Avalonia loader. `Main` waits for the loading screen to draw, then
creates the game's 14 autoloads in order from `AutoloadRegistry`, which a source generator builds from `[Autoload]`
attributes (order, client or server scope, failure policy). Each failure policy decides whether a failed autoload is
logged, asked about, or fatal. `WorldManager` instantiates the world scene per session and frees it after.

**UI.** The UI is an Avalonia application rendered into a Godot texture by the Estragonia fork, which shares Godot's
Vulkan or Metal device and forwards input, focus, clipboard, cursors, and windows. Since Avalonia 12.2 it renders
directly into that texture and redraws only dirty regions. On top sit MVVM with source-generated observables,
self-registering services and view models, a navigator for menus, and a widget system (dragging, resizing,
maximizing, remembering places) for the 8 in-game widgets. Theming follows the OS's light or dark mode and accent,
adjusted in Oklab for contrast. Extras: a Markdown viewer that renders the repository's own docs (Mermaid included), a
Lua editor with highlighting, a native web view, and a pseudo-terminal.

**Sessions.** One `ISession` at a time: `EnetSession` (ENet over DTLS, with UPnP port mapping) or `OfflineSession`.
Versions must match exactly; passwords are proven with an HMAC keyed by an Argon2id hash, so they never cross the
wire. Each peer has a token bucket; clients pace themselves against a copy of theirs, so large edits arrive late
rather than rejected. Late joiners get snapshots before any further action. Hosts can kick, ban addresses (IPv6 by
/64), time out idle players, and run headless as dedicated servers.

**World state.** Core holds the truth; GdCore broadcasts it; `PlotHandle` mirrors each plot's instances as
`AssetHandle` nodes. Placement is validated by shared rules on the client (previews) and the host (authority):
oriented boxes resolved by the separating axis theorem over a spatial hash, with one snapping rule for every face.

**Live creations.** Spawning builds identical physics on every peer from the plot's instances, sending no geometry:
touching pieces weld by a face test and union-find, each weld group becomes one `RigidBody3D` with its pieces' shapes
and mass, and authored Godot joints link groups. Light links on heavy bodies get extra inertia so Jolt holds their
joints in line. Asset logic runs in one batched tick on the simulator, reading cached body state and summing forces in
C# before applying them once. Close creations of different simulators are arbitrated onto one simulator until they
part. Per-peer relay budgets thin out far creations' streams first.

**Assets.** An asset is a scene in `build_assets/`: an `AssetHandle` with an ID, a name, a description, default
properties, a density, and the box that snaps to the grid; `AssetPiece` children move on their own; `AssetComponent`
nodes add reusable behavior (`Paintable`, `Seat`, `Airfoil`); a few behaviors subclass the handle (`Suspension`,
`Piston`, the driven hinges, `HoverThruster`, `Anchor`). Length properties are in grid units, read in meters.

**Tools.** Place, Delete, Edit, and Paint, created lazily by `ToolManager` and optionally mutually exclusive. A shared
selection, marquee box-selection, `Ctrl+A`, a property clipboard, and undo / redo whose entries submit counter-actions,
so undoing is validated like any edit. Highlights draw axis-tinted fills and marching-ant edges with shared shader
code for resolution-independent lines.

**Persistence.** Creations save as a compact binary format or indented JSON, optionally wrapped in an envelope for
Zstandard or Brotli compression, a SHA-256 checksum, or AES-256-GCM encryption keyed by Argon2id. Readers bound every
size and count before allocating, and loading favors recovery: unknown assets and invalid values are skipped and
counted, never failing a whole save. Saving and loading are console functions today; a Saves menu is planned.

**Scripting.** A Lua 5.2 console with 91 functions: building, saving, plots, sessions (including spawning a local
headless server to join), tools, moderation, display, and diagnostics. Each run gets a fresh state and a blocking
budget between yields; `run_script` and `require` load files from the user directory.

**Diagnostics.** Serilog to the console, rolling JSON files, the in-game log, and toasts; the engine's own output joins
the same stream. A watchdog fails fast on a stalled main thread. Startup logs a system report; NativeAOT builds log
native frames that the debug ZIPs' symbols resolve. A stats overlay and `trace_frames` separate working time from
waiting time.

**Builds.** Releases are NativeAOT, fully trimmed, for Windows and Linux (`x86_64`, `arm64`) and universal macOS, with
symbol ZIPs, server-only ZIPs (`DEDICATED_SERVER` strips the UI, tools, and console), and a JIT build for testing.
CI smoke-tests every package by booting a headless server, publishes releases with checksums, and pushes to itch.io.

---

## Features

What a player can do today, beyond the obvious:

| Area         | Implemented                                                                                           |
|--------------|-------------------------------------------------------------------------------------------------------|
| Building     | 24 assets; grid snapping at any increment (or none), per-axis rotation in global or local space,      |
|              | arithmetic in number boxes, no clipping ever, instance quotas per asset and plot                      |
| Editing      | Multi-select, marquee, select all, a filterable property editor with per-type editors and mixed       |
|              | values, copy / paste of properties, reset to defaults, undo / redo across all tools                   |
| Painting     | Any color (with alpha where an asset opts in) and material, by click, stroke, box, or whole plot; an  |
|              | eyedropper; named and recent swatches; rendered material previews                                     |
| Live physics | Spawning with welds and authored joints; motors, servos, free hinges, pistons, suspensions, anchors,  |
|              | hover thrusters, wing panels with lift and drag; seats with key bindings and a controlling rider      |
| Multiplayer  | Host or join over the internet or LAN, join codes, UPnP, passwords, client limits, dedicated servers, |
|              | owner-simulated physics with hand-offs and arbitration, kicks, bans, idle timeouts, gravity           |
| Chat         | Roblox-style nametag colors, a host-chosen profanity filter (folding look-alikes and spelled-out      |
|              | words), history for late joiners, per-session logs, read-aloud                                        |
| World        | Terrain, an ocean, a day-night cycle that can follow the real clock, a flashlight                     |
| UI           | Movable, resizable widgets; light and dark themes with the OS accent; photo mode; a stats overlay;    |
|              | the docs, a web browser, a Lua editor, and a system terminal in game                                  |
| Saving       | Binary or JSON saves with compression, checksums, encryption, backups, and trash-based deletion       |
| Platform     | Native builds for three OSes and two architectures, an update check, Discord presence                 |

Planned and not built (from the [**ROADMAP**](../.github/ROADMAP.md)): a Move tool and duplication, mirror mode, a
Saves menu, save migrations, rocket thrusters and propellers, water and buoyancy, characters riding moving creations,
player models, a tutorial, a real map, a settings menu, logic components, and host certificate pinning.

---

## Strengths

- **One path for every change.** Single-player, the host, clients, the console, undo, and loading a save all submit
  the same validated actions, so there is one set of rules to get right and the host's checks are exercised constantly
  rather than only in multiplayer. Undo is not a separate state machine but more actions.
- **Real boundaries.** Core has no engine reference; Sessions has no game reference; only Ui sees Avalonia. NsDepCop
  turns violations into build warnings, and the build tolerates none. Swapping the UI toolkit, the transport, or the
  engine glue would be contained.
- **Hostile input taken seriously.** Every any-peer RPC checks sender, shape, and rate in that order; IDs from
  payloads are always looked up; `Validate` uses the same rules `Apply` enforces; save readers bound memory before
  allocating; the profanity list is stored compressed. This release's review of all networking code found no
  authority gap.
- **Asset extensibility.** New assets are scenes. Moving parts are authored Godot joints between pieces, and behavior
  plugs in as components or a handle subclass, with ticks, forces, and replicated state provided. The Hover Thruster
  and Airfoil were added without touching the creation pipeline.
- **Physics that scales with motion, not size.** Batched ticks, cached body state, summed forces, sleeping bodies,
  bit-packed state, keepalives, and relay budgets keep per-tick work and bandwidth proportional to what moves.
- **Uniformity.** A written canon, a ledger of settled conventions, analyzers, InspectCode, and CleanupCode make the
  30,000 lines read as one author's. A six-scout review this session found a handful of real bugs and mostly nits.
- **Operability.** Startup reports, native frames with symbol ZIPs, a watchdog, engine output in the same log, a
  network-conditions simulator, a stats overlay, frame tracing, and a console that can host a local server and join it.
- **Release engineering.** NativeAOT for six targets, server-only builds, smoke tests in CI, checksums, and automatic
  itch.io publishing, maintained by one person.

## Weaknesses and Risks

- **Thin automated coverage of the engine side.** The 239 tests cover pure logic well (Core, saving, geometry, welds,
  placement, codecs, parsers), but nothing under test drives Godot nodes, the UI, or a session. Runtime behavior is
  verified by probe directors and harness scripts that live outside the repository (in a local cache), so that
  knowledge is neither versioned nor runnable by anyone else. Moving a small, curated set of probes into the repo
  (headless session smoke tests, a UI layout audit) would be the single biggest quality investment.
- **The Estragonia fork is load-bearing and deep.** It depends on Avalonia's compositor internals (direct rendering,
  partial presentation, its own render loop) and on Skia and HarfBuzz quirks (a dedicated isolation workaround). Every
  Avalonia upgrade is a risk, and third-party control updates break in quiet ways (LiveMarkdown 3 changed its heading
  controls and silently broke the docs viewer's section links until this release). It is effectively a second project
  with one maintainer.
- **Service-locator globals.** `Globals` exposes the managers through `global using static` (415 uses). It is
  convenient, but NsDepCop can't see through it, so the foundation's ban on it is enforced by convention and grep, and
  dependencies between nodes are implicit. The roadmap already lists an audit.
- **Large partial classes.** `SessionManager`, `LiveCreation`, `PlotHandle`, and `PlayerHandle` are split across many
  files by concern, which keeps files small but not classes: each is a hub that many subsystems reach into. They are
  coherent today; they are where future features will pile up.
- **`Scripts` is a catch-all.** It holds the world, plots, creations, assets, players, cameras, chat, logging,
  Discord, updates, and the watchdog. Its folders are uneven (several single-file folders, a few crowded `Impl/`
  folders); the roadmap's folder reorganization addresses the shape, not the breadth.
- **No save migrations yet.** Saves record a content version but nothing translates old ones, and several pending
  changes (renamed properties, moved origins, grown faces) are already queued behind it. This needs to land before
  players accumulate saves worth keeping.
- **Trust gaps, documented.** DTLS without certificate verification stops eavesdropping, not impersonation; the Lua
  console and terminal run with the user's full privileges by design. Both are stated plainly in the docs.
- **Bus factor of one, with an AI pair.** The process (canon, ledger, review of every diff) is what keeps the code
  uniform; it lives partly in local notes and in the author's habits. `CLAUDE.md` and the docs carry most of it.

---

## Observations

Things that only show when looking at the whole codebase:

- **The UI is a third of the code.** `Ui` and `Execution` (the console) hold 8,100 of the 24,100 C# code lines, plus
  2,600 lines of AXAML: more than live physics, assets, and plots (3,600) and networking (3,000) together. The tools
  around the game (docs viewer, editors, terminal, widgets, palettes) have been as large a project as the game.
- **Pixel-level layout is handled deliberately.** Avalonia rounds children to pixels but not the gaps between them, so
  `PanelSpacing` snaps every panel's spacing at the UI's scale (UniformGrid and WrapPanel joined this release). A
  layout audit at the owner's 1440p scale found nearly every control on whole pixels; the off-grid ones are theme
  internals.
- **Tiny wire format.** A moving assembly's state is 207 bits: a 16-bit ID, positions in 1/512 m steps, rotations as
  smallest-three quaternions, and quantized velocities. Sleeping bodies cost only slow keepalives.
- **Undo without a model.** History entries are pairs of thunks that submit actions; recreated instances get new IDs,
  so entries find them again by asset and transform.
- **The docs are in the game.** The README, TECHNICAL, LIVE-CREATIONS, and ROADMAP open in an in-game viewer with
  working section links and Mermaid diagrams, read from a local copy where there is one and from GitHub otherwise.
- **Defensive by default, but not ceremonious.** Comments are under 8% of C# lines and tests are few and pointed;
  instead, invariants are guarded once where values are stored, and hostile-input guards are kept everywhere.
- **Measured performance choices.** Per-vertex shading, Mobile rendering, unshaded overlays, and Jolt at 120 Hz were
  chosen by measurement, and the docs record the numbers behind the joint-stability settings.
- **Six weeks, a third more code.** Live physics went from welds to driven joints, forces, and aerodynamics; painting
  arrived with its palette; the UI moved to Avalonia 12.2 with direct rendering; and the build stayed warning-free.

### This release's review

v0.61.7 came out of a codebase-wide review by six read-only scouts over disjoint scopes, with every finding verified
before it was applied. Notable fixes: section links in the docs viewer (LiveMarkdown 3), `set_culture()` returning to
the system culture after a restored one, `loc_load_creation` applying the game's property rules, the JSON and envelope
parsers' exception contract, command-line range checks with one owner for ENet's client limit, hostile action IDs and
payloads handled quietly, killed pieces no longer ticking their assets, seat key bindings compared in the right
keycode space on non-QWERTY layouts, column headers that track their lists' scroll bars, and a stale anchor in the docs
viewer.

---

## Measuring

The figures above were taken at the commit that added this document:

- **Lines:** every file `git ls-files` lists, by extension, each line counted as blank, comment (`//` and `/* */` in C#
  and shaders, `<!-- -->` in XML and AXAML, `#` in scripts), or code. "Ensemble" excludes `Estragonia/` and `addons/`;
  `.godot/`, `bin/`, and `obj/` aren't tracked, so no generated code is counted.
- **Raw lines** (the refinement ledger's method, for comparison with 2026-10-26): `wc -l` over tracked `.cs` outside
  `Tests/`, `.axaml`, `.gdshader`, `.gdshaderinc`, `.sh`, and `.cmd` files outside `Estragonia/` and `addons/`.
- **Inventory:** the Lua functions are the entries of `LuaExecutor.Functions`; assets are `build_assets/**/*.tscn`;
  actions and snapshots are the types in `Replication/`; tests are what `dotnet test --solution Ensemble.slnx` runs.
- **History:** `git rev-list --count HEAD`, `git tag -l 'v*'`, and commit dates by month.
