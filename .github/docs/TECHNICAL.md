# Ensemble: Technical Overview

How Ensemble is built: its stack, architecture, subsystems, and repository layout. For playing and hosting, see the
[**README**](../README.md) and the [**Player and Host Guide**](./GUIDE.md); for setting up a development environment,
see [**CONTRIBUTING.md**](../CONTRIBUTING.md); for spawned creations in depth, see
[**LIVE-CREATIONS.md**](./LIVE-CREATIONS.md).

> [!NOTE]
> Ensemble moves fast, and this document may trail the code. Where they disagree, the code is right, and the document is
> due a fix.

## Contents

1. [**Stack**](#stack)
2. [**Architecture at a Glance**](#architecture-at-a-glance)
3. [**Module Layering**](#module-layering)
4. [**Startup and Autoloads**](#startup-and-autoloads)
5. [**Scene Tree**](#scene-tree)
6. [**World State: Core, GdCore, and Scripts**](#world-state-core-gdcore-and-scripts)
7. [**Networking: Sessions and Actions**](#networking-sessions-and-actions)
8. [**Live Creations**](#live-creations)
9. [**Tools**](#tools)
10. [**Rendering and Physics**](#rendering-and-physics)
11. [**UI**](#ui)
12. [**Chat and Moderation**](#chat-and-moderation)
13. [**Lua Console and Diagnostics**](#lua-console-and-diagnostics)
14. [**Saving**](#saving)
15. [**Builds and CI**](#builds-and-ci)
16. [**Repository Layout**](#repository-layout)
17. [**Principles**](#principles)

---

## Stack

| Layer          | Technology                                                                         |
|----------------|------------------------------------------------------------------------------------|
| Engine         | Godot 4.8 (.NET build), Mobile rendering method                                    |
| Language       | C# 15 on .NET 11; GDScript only in third-party addons and the map's own scripts    |
| UI             | Avalonia 12 through a forked Estragonia bridge, MVVM with CommunityToolkit.Mvvm    |
| Physics        | Jolt, through Godot's built-in integration, at 120 ticks per second                |
| Networking     | Godot's `SceneMultiplayer` over ENet (DTLS-encrypted), with UPnP port forwarding   |
| Scripting      | Lua 5.2 through LuaCSharp                                                          |
| Logging        | Serilog: console, rolling JSON files, an in-game log view, and toasts for warnings |
| Builds         | NativeAOT with full trimming for releases; a JIT build for testing; server builds  |
| Tests and lint | xUnit v3, NsDepCop layering rules, Meziantou and .NET analyzers                    |
| World addons   | Terrain3D (terrain), Sky3D (sky and day-night cycle), Resonate (audio)             |

---

## Architecture at a Glance

Ensemble is one Godot C# project (`EnsembleGame.csproj`) plus a few sibling projects, all listed in `Ensemble.slnx`:

| Project              | Purpose                                                                         |
|----------------------|---------------------------------------------------------------------------------|
| `EnsembleGame`       | The game itself: everything in this document not covered by the rows below      |
| `EnsembleCore`       | `Core/`: the pure C# domain model (assets, instances, plots, players). No Godot |
| `EnsembleEstragonia` | `Estragonia/`: the Avalonia-in-Godot bridge (forked and maintained here)        |
| `AutoloadGenerator`  | A source generator that builds `AutoloadRegistry` from `[Autoload]` classes     |
| `Tests`              | xUnit v3 tests, run with `dotnet test --solution Ensemble.slnx`                 |

At run time, `Main` creates the autoloads (long-lived services), `WorldManager` loads the world for each session, and
every change to the world flows through validated network actions, even in single-player:

```mermaid
graph TD
    Main["Main (main.tscn)"] -->|"creates in order"| Autoloads["Autoloads: GdCore, SessionManager, ChatManager, ..."]
    Main --> Ui["Ui: the Avalonia app (views, view models, widgets)"]
    Ui --> Tools["ToolManager: ConstructTool, DestructTool, selection"]
    Ui --> Lua["Lua console (Execution)"]
    Tools -->|"Submit"| Actions["Network actions (Replication)"]
    Lua -->|"Submit"| Actions
    Actions -->|"validate, rate limit, broadcast"| Sessions["SessionManager: EnetSession or OfflineSession"]
    Actions -->|"Apply on every peer"| GdCore["GdCore: Godot wrappers with signals"]
    GdCore --> Core["EnsembleCore: players, assets, plots, instances"]
    PlayerSync["PlayerSync"] -->|"peers become players"| GdCore
    Sessions -.-> PlayerSync
    WorldManager["WorldManager"] -->|"on session start"| World["World (world.tscn): terrain, sky, map"]
    World --> Plots["PlotManager: a PlotHandle per plot"]
    World --> Players["PlayerManager: a PlayerHandle per player"]
    World --> Assets["AssetManager: the build_assets/ catalog"]
    GdCore -.->|"signals"| Plots
    Plots --> Static["Static AssetHandles (build mode)"]
    Plots -->|"while spawned"| Live["LiveCreation: one Assembly per welded group"]
    Live -->|"streams state through the host"| Sessions
```

---

## Module Layering

Each top-level folder is a module with its own namespace. Layering is enforced at build time by
[NsDepCop](https://github.com/realvizu/NsDepCop) (`config.nsdepcop`), which reports any forbidden dependency as a build
warning. Simplified, dependencies only point down:

```mermaid
graph TD
    Ui["Ui (Avalonia views and view models)"]
    Execution["Execution (Lua console)"]
    Tooling["Tooling (tools and selection)"]
    Replication["Replication (network actions and snapshots)"]
    BuildAssets["build_assets (asset scripts)"]
    Scripts["Scripts (Godot nodes: managers, handles, cameras)"]
    Sessions["Sessions (SessionManager, transports, peers, RPC)"]
    GdCore["GdCore (Godot wrappers over Core)"]
    Foundation["Autoloading, Common, Saving"]
    Core["EnsembleCore (pure domain)"]
    Ui --> Execution
    Ui --> Tooling
    Execution --> Tooling
    Execution --> Replication
    Tooling --> Replication
    Tooling --> Scripts
    Replication --> Scripts
    Replication --> Sessions
    Replication --> GdCore
    BuildAssets --> Scripts
    Scripts --> Sessions
    Scripts --> GdCore
    Sessions --> Foundation
    GdCore --> Core
    GdCore --> Foundation
```

- Only `Ui` may reference `Avalonia.*`, `Estragonia.*`, or `EnsembleRoot.Ui.*`.
- Asset scripts (`EnsembleRoot.BuildAssets.*`, beside their scenes in `build_assets/`) may depend on `Scripts`, but
  nothing in the engine may depend on a concrete asset.
- `Sessions` knows nothing of the game: not `GdCore`, `Scripts`, or Core's domain (only its shared `Guids` and
  `Sentinels`), so the network layer could carry any game.
- `Main.cs` loads autoloads through their registry, so it needs no layer above `Sessions`, and the foundation,
  `GdCore`, and `Sessions` never use it (NsDepCop would otherwise let child namespaces use their parent's implicitly).
- `Globals` is cross-cutting. It is imported everywhere through `global using static`, except by the foundation modules:

| Accessor                                          | Returns                                  |
|---------------------------------------------------|------------------------------------------|
| `GMain`                                           | The `Main` node                          |
| `GCore`, `GAssets`, `GPlots`, `GPlayers`          | `GdCore` and its wrappers                |
| `GSessionManager`                                 | The `SessionManager` autoload            |
| `GChatManager`, `GProfanityFilterManager`         | The chat and profanity filter autoloads  |
| `GPlotManager`, `GAssetManager`, `GPlayerManager` | The world's managers in `Scripts`        |
| `GToolManager`                                    | The `ToolManager` autoload               |
| `GTimeProvider`                                   | A wrapped `TimeProvider` (testable time) |

Each accessor throws a descriptive error, rather than returning null, when its target doesn't exist yet. `GContext`
exposes the local player's state (`LocalPlot`, `IsPlotOwner`, `IsLocalPlotSpawned`, each with a change event), and
`Constants` (in `Common/`, so the foundation can use it; e.g., `AnimationDuration`, `GameVersion`, `PhysicsLayers`) and
Core's `Sentinels` (`Unlimited = -1`, `None = -1`, `Default = 0`) are imported the same way.

### What Godot Sees

Godot only needs the files that define its script classes, so only each Godot class's main file is visible to it:

- Folders named `Impl/` hold partial classes and plain C# types, hidden from Godot by a `.gdignore` file in each (Godot
  has no global ignore list, so every such folder carries its own). `Impl` never appears in a namespace: partials keep
  their class's, and plain types take their folder's (`Scripts/Creations/Impl/Welds.cs` is in
  `EnsembleRoot.Scripts.Creations`, and `Scripts/Creations/Impl/Packets/` is `EnsembleRoot.Scripts.Creations.Packets`).
- Pure C# modules (`Core/`, `Common/`, `Saving/`, `Autoloading/`, `Execution/`, `Replication/`, `Globals/`, `Tests/`)
  are hidden whole.
- Every visible script has a committed `.uid` sidecar, which scenes and resources reference.

---

## Startup and Autoloads

Godot's autoload list holds only `AvaloniaLoader` (alongside the Resonate addon's `SoundManager` and `MusicManager`).
Ensemble's own services are classes marked `[Autoload(Order, Scope, FailurePolicy)]`, collected at compile time by
`AutoloadGenerator`. Once the loading screen has drawn, `Main` creates them in order, filtered by scope (a regular
client and/or a headless server), and calls `Initialize()` on those implementing `IAutoload`. Each failure policy
decides what a failure means: log and continue, ask the user, or fail fast.

```mermaid
sequenceDiagram
    participant G as Godot
    participant AL as AvaloniaLoader
    participant M as Main
    participant R as AutoloadRegistry
    G->>AL: load (Godot autoload)
    AL->>AL: configure Avalonia
    G->>M: _Ready() in main.tscn
    M->>M: LoadDeferredAsync(): wait for the loading screen to draw
    M->>R: GetAll()
    R-->>M: definitions (source-generated)
    loop each definition by Order, matching Scope
        M->>M: create the node, AddChild, Initialize()
    end
    M-->>G: AutoloadsReady
```

| Order          | Autoload                 | Scope  | Role                                             |
|----------------|--------------------------|--------|--------------------------------------------------|
| `First`        | `Logger`                 | all    | Serilog setup and sinks                          |
| `Early`        | `GdCore`                 | all    | Owns the Core instance and its Godot wrappers    |
| `Early + 1`    | `SessionManager`         | all    | Single-player / host / join sessions, peers, RPC |
| `Early + 2`    | `PlayerSync`             | all    | Mirrors session peers as GdCore players          |
| `Early + 3`    | `ToolManager`            | client | Creates and gates tools                          |
| `Standard`     | `ChatManager`            | all    | Chat history, logs, and read-aloud               |
| `Standard + 1` | `ProfanityFilterManager` | all    | The host's profanity filter for chat and names   |
| `Standard + 2` | `ExeHasher`              | all    | Logs the executable's path, size, and hash       |
| `Standard + 3` | `DiscordRpc`             | client | Discord Rich Presence (exports only)             |
| `Standard + 4` | `DiagnosticLogger`       | all    | Logs a system report in the background           |
| `Standard + 5` | `MaterialBank`           | all    | Loads the asset materials from their folder      |
| `Late`         | `WorldManager`           | all    | Instantiates the world scene for each session    |
| `Late + 1`     | `UpdateChecker`          | client | Checks GitHub for newer releases                 |
| `Late + 2`     | `CommandLineSession`     | all    | Hosts or joins a session from command-line args  |
| `Last`         | `Watchdog`               | all    | Detects main-thread stalls                       |

---

## Scene Tree

The node tree of a running session, with the scene or script behind each node:

```text
Main                                main.tscn, Main.cs
|- Avalonia UI                      Ui.cs: hosts the Avalonia application
|- Sound Bank                       Resonate's sound events
|- Temporal Static                  a full-screen static effect (hidden by default)
'- (autoloads)                      created by Main in order: Logger, GdCore, SessionManager, ...
   '- WorldManager
      '- World                      world.tscn, WorldHandle.cs (created on session start, freed on stop)
         |- Players                 PlayerManager.cs
         |  '- Player               player.tscn, PlayerHandle.cs (one per player)
         |     |- Character         CharacterBody3D; CharacterController.cs on the local player only
         |     |                    (collider, mesh, nametag, flashlight)
         |     '- PopperCam Boom    poppercam.tscn, PopperCam.cs (local player only)
         |- Asset Registrar         AssetManager.cs: scans build_assets/ for asset scenes
         |- Plots                   PlotManager.cs
         |  '- Plot 1 - 4, Test     plot.tscn, PlotHandle.cs
         |     |- Boundary          the plot's bounds
         |     |- Instances/Static  build mode: one AssetHandle per instance
         |     |- Instances/Dynamic live mode: the LiveCreation while spawned
         |     '- Floor             the plot's grid floor, whose surface is its origin
         |- Plots Base              the platform beneath the plots
         |- Sky                     Sky3D: sun, moon, and the day-night cycle
         '- Map                     map.tscn: the terrain (Terrain3D, with the ocean), grass, and scenery
```

---

## World State: Core, GdCore, and Scripts

State lives in three layers:

- **Core** holds plain data and rules: assets with per-asset instance limits, plots with occupants, an owner, and an
  instance quota, and instances with grid positions, rotations, and properties. It knows nothing of geometry or Godot,
  so it is unit-tested like any plain library.
- **GdCore** wraps Core in `RefCounted` objects with signals, so scene code and the network layer can observe changes.
- **Scripts** turns that into nodes: a `PlotHandle` per plot and an `AssetHandle` per instance, with physics,
  highlights, and outlines, and a `LiveCreation` per spawned plot, which exists only until the plot despawns.

```mermaid
classDiagram
    direction LR
    class ICore {
        IPlayers Players
        IAssets Assets
        IPlots Plots
    }
    class IAsset {
        int Id
        string Name
        int MaxInstanceCount
        Properties
    }
    class IPlot {
        int Id
        IOccupants Occupants
        IInstances Instances
        bool IsSpawned
    }
    class IInstances {
        int Count
        int MaxCount
        Add(assetId, position, rotation)
        TryGet(instanceId)
    }
    class GdCore
    class PlotManager
    class PlotHandle
    class LiveCreation
    class Assembly
    class AssetManager
    class AssetHandle
    class AssetPiece

    ICore --> IAsset
    ICore --> IPlot
    IPlot --> IInstances
    GdCore ..> ICore : wraps
    PlotManager --> PlotHandle : one per plot
    PlotHandle --> AssetHandle : one per instance (static)
    PlotHandle --> LiveCreation : while spawned
    LiveCreation --> Assembly : one per welded group
    Assembly --> AssetHandle : carries
    Assembly --> AssetPiece : carries
    AssetHandle --> AssetPiece : moving parts
    AssetManager ..> IAsset : registers
    PlotHandle ..> IInstances : mirrors
```

Assets are scenes in `build_assets/`, registered by `AssetManager` on load: each is an `AssetHandle` (a `StaticBody3D`)
with an `AssetId`, a name, a description (the Asset Selector's tooltip, kept by `AssetManager`, as Core has no use for
it), default properties, an instance limit, a density, and the box that snaps to the grid. Its direct colliders are
piece 0; `AssetPiece` children are further pieces that can move on their own. Reusable behaviors are `AssetComponent`
nodes dropped under the handle (such as `Paintable`, which applies the instance's `_colorHex` and `_materialId`), and
unique behaviors subclass `AssetHandle` (such as `Suspension`, `Piston`, or `Motor` and `Servo` through `DrivenHinge`).
Saves store each instance's `AssetId`, so shipped IDs never change. A collider may sit slightly inside its asset's cell
(`MinColliderInset` to `MaxColliderInset`) to keep a face from welding: `Epsilon`, the distance within which faces
touch, is half the narrowest inset, and placement snaps the asset itself, not its inset colliders, onto the grid.

Placement is validated by shared rules (`PlotPlacement`: bounds, overlaps, and quotas) that run on the client for
previews and on the host for authority. Overlaps are resolved with oriented bounding boxes and the separating axis
theorem over a spatial hash of each plot's boxes, so previews slide out of collisions without clipping. Snapping is one
rule: per axis, whichever edge of the box lands nearer a line of the plot's grid wins, rounding away from the surface it
touches. A box spanning whole cells therefore stays on the grid against any face, even one off the grid, leaving a gap
rather than following it, while thin boxes sit flush wherever their far edge finds a line, and thin plates can also
stand in a cell's middle. Spans a hair short of whole cells (inset colliders, tessellated round ones) snap as whole,
and an asset whose collider is inset to keep its faces from welding still lands its origin on the grid. A box stays
where the cursor aims: if settling would take it off the spot aimed at, or a step or more off the face, as where it
doesn't fit, it stays there and can't be placed, rather than jumping to wherever there is room. A finer increment
reaches the rest, and a zero increment turns snapping off, which rests the box flush against whatever it touches.

---

## Networking: Sessions and Actions

`SessionManager` drives one `ISession` transport at a time: `EnetSession` (multiplayer over ENet, which also owns UPnP
through the optional `IPortMappingSession` capability) or `OfflineSession` (single-player). Other transports can be
plugged in through `SessionManager.StartSession(ISession)`. In single-player, the same path runs locally, with the
player acting as the server. Clients only ever talk to the host: Godot's server relay is off, so whatever other peers
need (actions, characters, live creations) reaches them through the host's checks.

- **Handshake.** Versions must match exactly. Password-protected hosts send a salt and a nonce, which clients answer
  with an HMAC-SHA256 keyed by the password's Argon2id hash, so the password never crosses the network and a sniffed
  exchange costs an attacker one Argon2id run per guess. ENet traffic is DTLS-encrypted with the host's self-signed
  certificate, which clients don't verify yet.
- **Identity.** The host assigns every player a GUID and validates display names (alphanumeric, at most 24 characters),
  replacing inappropriate ones with the default name when its profanity filter is on.
- **Actions.** Every world change (and chat message) is a `readonly record struct` implementing `INetworkAction<TSelf>`
  with `ToPayload` / `FromPayload`, `Validate`, an optional host-only `Rewrite`, and `Apply`. Actions register
  themselves through module initializers and are sent with `action.Submit()`.
- **Rate limiting.** Each peer has a token bucket of 100 tokens that refills in 5 seconds, and each action costs tokens,
  so costs read as percentages. Requests beyond it queue for up to another bucket's worth, and are then rejected with a
  reason. Clients pace their own requests to a copy of their bucket before sending them, so a large edit (a loaded
  save, a big undo) arrives later rather than partly rejected.
- **Late joiners** receive snapshots (plots, instances, and live creations; characters; chat history; the filter state;
  gravity) before any further action reaches them, so nothing arrives out of order.
- **Characters** replicate at 20 Hz while moving and once a second while idle, relayed by the host. Each state carries
  the sender's physics-tick sequence, which `StreamTimeline` (shared with live creations) maps to local time, and other
  peers show characters 100 ms in the past, between the buffered states around that moment.

```mermaid
sequenceDiagram
    participant C as Client
    participant S as Server (SessionManager)
    participant O as Other peers

    C->>S: RpcRequestAction(id, payload)
    S->>S: rate limit (TokenCost)
    S->>S: Validate(source)
    alt valid
        S->>S: Rewrite()
        S->>S: Apply(source)
        S->>C: RpcConfirmAction
        S->>O: RpcConfirmAction
        C->>C: Apply(source)
        O->>O: Apply(source)
    else invalid
        S->>C: RpcRejectAction(reason)
    end
```

| Action                     | Effect                                           |
|----------------------------|--------------------------------------------------|
| `SetPlotAction`            | Claims or releases a plot; the last to leave may |
|                            | keep its creation there                          |
| `SetPlotSpawnedAction`     | Spawns or despawns a plot (owner or host)        |
| `SetSeatAction`            | Sits a player in a seat, or stands them up       |
| `AddInstancesAction`       | Places up to 256 instances with their properties |
| `RemoveInstancesAction`    | Deletes up to 256 instances                      |
| `SetPropertiesAction`      | Changes the properties of up to 256 instances    |
| `ClearInstancesAction`     | Removes every instance on a plot (owner or host) |
| `KickOccupantAction`       | Removes a player from their plot (owner or host) |
| `PostChatMessageAction`    | Posts a chat message (filtered by the host)      |
| `SetProfanityFilterAction` | Toggles the profanity filter (host only)         |
| `SetGravityAction`         | Sets the world's gravity (host only)             |

Snapshots (`Replication/Snapshots/`): `PlotsSnapshot`, `CharactersSnapshot`, `ChatSnapshot`,
`ProfanityFilterSnapshot`, and `GravitySnapshot`.

### Channels

Everything sent over the network is one of four kinds, chosen by what the message is:

| Kind            | For                                               | Delivery   | Sent by       | Limited by        |
|-----------------|---------------------------------------------------|------------|---------------|-------------------|
| Actions         | What a player asks for, which the host may refuse | Reliable   | Anyone        | Bucket, queued    |
| Streams         | What the newest value replaces, such as positions | Unreliable | One sender    | `TokenGate`, drop |
| Asset states    | What a simulator decides and peers must remember  | Reliable   | The simulator | `TokenGate`, drop |
| Host broadcasts | What only the host decides, such as simulators    | By need    | The host      | Godot's authority |

- **Choosing one:** if the host might say no, it's an action. If a later value makes an earlier one worthless, it's a
  stream, which would flood the action limiter and gain nothing from a queue. If a peer that already has the authority
  needs the others to remember what it decided, it's an asset state (`IReplicatedState`).
- **Every `AnyPeer` RPC** checks its sender first, then its shape, then its rate, and only then acts or relays. A stream
  or asset state has one rightful sender per instance, so its gate is that sender's, and a sender must be synced, so a
  kicked peer that ignores its notice stops counting at once. `RpcChannelTests` lists them all, so a new one is a
  deliberate choice.

---

## Live Creations

Spawning (`SetPlotSpawnedAction`) builds the same physics on every peer from the plot's instances, so it sends no
geometry. `PlotHandle` creates a `LiveCreation`, which lives until the plot despawns: it groups touching pieces with
`Welds.Group` (the `Obb.Abuts` face test, then union-find), and builds one `Assembly` (a `RigidBody3D`) per group,
carrying its pieces' collision shapes and mass, with its origin on its center of mass. The pieces' own bodies ride along
outside the physics space, joints authored between an asset's pieces link their assemblies, and the handles and their
components are initialized once the whole creation exists. An assembly far lighter than one it's jointed to (a
suspension's links under a car's body) gets more inertia, in proportion, since Jolt can't otherwise hold its joints in
line, and sooner where a joint other than a hinge holds it. The static instances stay in sync with Core, only hidden and
disabled while spawned, so despawning is instant.

```mermaid
graph LR
    Core["Plot instances (Core)"] --> Welds["Welds.Group"]
    Welds --> Assemblies["One Assembly per group"]
    Bank["MaterialBank"] -->|"density, friction, bounce"| Assemblies
    Assemblies --> Pieces["AssetHandle and AssetPiece bodies + components"]
    Pieces --> Joints["Authored joints between assemblies"]
```

The host decides who simulates each creation (an override, else the simulator its group shares while it's close to
another plot's creation, else the plot's owner, else itself) and broadcasts every change with an epoch, so late packets
from a previous simulator move nothing. The simulator streams its moving assemblies through the plot; the host checks,
rate limits, and relays each packet, and takes over any creation whose simulator goes silent for 3 seconds; everyone
else moves frozen proxies, which characters can still stand on, along a 100 ms replay of the received states.

```mermaid
sequenceDiagram
    participant O as Simulator (owner)
    participant H as Host
    participant P as Other peers

    H->>O: RpcSetSimulator(peer, epoch)
    H->>P: RpcSetSimulator(peer, epoch)
    loop 20 Hz
        O->>H: RpcReceiveCreation(packed states)
        H->>H: decode, check the epoch, rate limit
        H->>P: RpcReceiveCreation(packed states)
        P->>P: buffer, replay 100 ms behind
    end
```

Each state bit-packs an assembly's ID, position, rotation, and velocities (`AssemblyState`, `CreationPackets`,
`BitWriter`). Sleeping assemblies are sent once at rest and then only as slow keepalives.

Driving happens on the simulator too: each physics tick, it runs its assets' logic (`ISimulationTicked`: motors, servos,
pistons, anchors, hover thrusters, airfoils) with the keys of the plot's controller (whichever occupant has sat longest
in a seat with controls), sent through the host as a mask (`InputState`). Sitting and leaving are actions
(`SetSeatAction`), and what an asset decides that must outlast its simulator reaches every peer as asset states
(`IReplicatedState`). Assets read their assemblies' motion and push them through `Assembly` (`State`, `AddForce`), whose
forces are summed in C# and applied once per tick.

[**LIVE-CREATIONS.md**](./LIVE-CREATIONS.md) walks through all of it, with a map of the code, the designs behind it, and
what comes next (thrusters, propellers, and buoyancy).

---

## Tools

```mermaid
graph LR
    ToolBar["ToolBar (Ui)"] --> ToolManager
    AssetSelector["Asset Selector (Ui)"] --> Construct
    PropertyEditor["Property Editor (Ui)"] --> Property
    ToolManager --> Construct["ConstructTool (Place)"]
    ToolManager --> Destruct["DestructTool (Delete)"]
    ToolManager --> Property["PropertyTool (Edit)"]
    ToolManager --> Paint["PaintTool (Paint)"]
    ToolManager --> Selector["MultiSelector"]
    ToolManager --> Marquee["MarqueeSelector"]
    ToolManager --> History["UndoRedo"]
    Destruct --> Selector
    Property --> Selector
    Marquee --> Selector
    Construct -->|"AddInstancesAction"| Net["SessionManager"]
    Destruct -->|"RemoveInstancesAction"| Net
    Property -->|"SetPropertiesAction"| Net
    Paint -->|"SetPropertiesAction"| Net
```

- `ToolManager` creates tools lazily and, with `UseMutex`, keeps at most one enabled. Tools can only be enabled while
  the local plot is editable (not spawned), and optionally come back after a despawn (`RestoreOnDespawn`).
- `ConstructTool` shows a translucent preview with an axial highlight, holds the asset by its origin at the cursor,
  snaps edges (not centers) to the plot grid, resolves overlaps with oriented bounding boxes, and supports
  `RotateX/Y/Z()` and `ResetRotation()` in global or local space. While it's enabled, the local plot's finest grid
  lines follow its snapping increment, up to a cell (`PlotGrids`, an instance uniform of the shared grid material).
  A shader material fades only if its `translucent_shader` metadata names a translucent variant of its shader with an
  `opacity` uniform (such as the coil's), so opaque instances never pay for transparency.
- `MultiSelector` holds a selection shared across tools: `Shift`-clicking toggles an instance, clicking a selected
  instance acts on the whole selection, and clicking anything else clears it. `MarqueeSelector` boxes instances by
  `Ctrl`-dragging (Baja Builders parity) for the active tool: the selecting tools select them, and the PaintTool paints
  them; `Ctrl+A` selects all of the plot's instances the active selecting tool targets. Each tool hovers and boxes only
  the assets it targets (`ToolBase.CanTarget`).
- `PropertyTool` edits the selection's properties, except the engine's underscore-prefixed ones unless the editor's Show
  Internal option is on, and targets only assets with a property it shows. Instances sharing a property (by name and
  type) show one value, or a neutral one where they differ; `Ctrl+C` / `Ctrl+V` copy the agreed values and paste them
  onto another selection, and a row can reset its property when the assets agree on one default and some instance
  differs from it.
- `PaintTool` paints paintable instances (assets with a `Paintable` component) with a brush: a color and a material,
  each applied only if chosen. A press paints the hovered instance, a drag every instance it sweeps (previewed as wet
  paint, submitted as one edit on release), a marquee its box, and Paint All the whole plot. Its eyedropper, toggled by
  tapping `Ctrl` alone or by the palette's button (one state), takes the brush from the next instance pressed, or
  `Ctrl`-clicked, and then turns off. `AssetManager` records which assets are paintable and which take alpha, so the
  tool writes `RRGGBB` or `RRGGBBAA` as `Paintable` reads it. The Paint Palette widget edits the brush with Avalonia's
  color controls, and shows each material as a sphere `MaterialPreviews` renders once in an offscreen viewport of its
  own.
- `UndoRedo` records each tool edit as a pair of thunks that submit actions, so undoing is validated like any edit.
  `InstanceEdits` gives the tools one call per add, removal, or property edit; recreated instances get new IDs, so the
  history finds them by asset and transform. It clears when the local plot changes (`Ctrl+Z` / `Ctrl+X` or `Ctrl+Y`).
- Highlights (`Scripts/Adornments/`) outline a box with edges drawn over everything, and fill their `Target`'s own
  meshes through their material overlay, so only its geometry is tinted, never the space around it. `AxialHighlight`
  colors both by axis (each surface by the axes it faces, blended in Oklab, and each edge fading in from white), and
  `SolidHighlight` with one tint. Either can dash its edges into marching ants, which selections use, or pulse its
  opacity, which the hovered instance does. Only one overlay fits a mesh, so the highlight shown last fills it. A shader
  that moves vertices names a fill variant in its `fill_shader` metadata (such as the coil's, `helix_fill.gdshader`),
  as an overlay must move them alike. They opt out of physics interpolation, as they are placed between physics ticks.
  The local plot's outline rises from its grid in the active tool's color, fading in and out as it moves.

---

## Rendering and Physics

Performance comes first: the game targets very high frame rates on desktop hardware, so fidelity is traded for speed
where the difference is small.

- **Mobile renderer.** Godot's Mobile rendering method, with 2x MSAA and SMAA, and physical light units.
- **Per-vertex shading.** Asset meshes and the map base use per-vertex shading, which is much cheaper with many
  instances. `Paintable` keeps each asset's authored shading when it paints it (one shared material per material, color,
  and shading, so painted geometry still batches). Per-vertex surfaces receive no light from area lights, nor spot or
  omni light shadows; directional shadows are still sampled per pixel.
- **Unshaded overlays.** Characters, highlights, the plot grid, and forward indicators are unshaded, and the last three
  draw their lines alike (`shaders/lines.gdshaderinc`): widths are in meters, so lines recede like geometry; a line
  thinner than a pixel is drawn a pixel wide but dimmed in proportion; lines too dense to resolve blend into their
  average; and opacities render as stated over black, since blending happens in linear light.
- **Glow.** Only what is brighter than white glows; nothing blooms the whole screen.
- **Sky and sea.** The Mobile renderer's color buffer is coarse in the dark, and Godot dithers a material before
  blending it, so Sky3D's faint fog over the night ocean showed bands; our copy of its fog shader dithers after
  allowing for its own opacity. The light the sky casts refreshes over several frames instead of all at once in each,
  as it changes too slowly to tell, and the ocean's waves read their noise from a texture rather than hashing it per
  pixel.
- **The tunnel.** The terrain casts no shadows, so the sun and sky would light the map's tunnel as if it had no roof. A
  small script (`assets/map/scripts/`) fades both out as the camera nears the tunnel's path.
- **Left out, as measured.** Hiding the world behind opaque UI saves too little to pay for the extra pass and its risk
  of artifacts at the UI's edges. Texture streaming has next to nothing to stream here, as the terrain's texture arrays
  can't. Godot's separate render thread doesn't work with the UI yet: Estragonia draws and submits to Godot's Vulkan
  queue from the main thread.
- **VSync.** Exports use Adaptive (capped at the refresh rate, tearing only below it, to spare laptops' batteries and
  fans); runs from the editor use Mailbox (uncapped without tearing), so performance regressions show.
- **Shadows.** The sun uses soft shadow filter quality 3 and a 64 m shadow distance, which keeps thin shapes (like the
  suspension's coil) crisp.
- **`perf_mod(render_scale?)`** trades the rest of the looks for speed, one way: it disables 3D and UI anti-aliasing
  (including terminal windows opened afterward), glow, Sky3D, the terrain's ocean and the hills drawn beyond it, grass,
  spot and omni light shadows (an empty shadow atlas), and lighting itself (the unshaded debug draw), and renders 3D at
  `render_scale` (e.g., `0.5`) if given.
- **Jolt physics** at 120 ticks per second on its own thread, with physics interpolation. Layers: 1 World, 2 Character,
  3 Static Instances, 4 Dynamic Instances, and 5 Query Only (`Constants.PhysicsLayers`), which holds pieces that rays
  and other queries find but nothing collides with, such as a hinge's head. Nodes moved between physics ticks
  (highlights, the placement preview, other players' characters) opt out of interpolation. Its Baumgarte factor (how
  much of a constraint's error each step corrects) is 0.5, up from 0.2: with 0.2, a hard knock left jointed pieces
  (e.g., a stack of suspensions) bent, as Jolt put them to sleep before their joints had pulled them straight.
- **Terrain collision** is built for the whole terrain up front (Terrain3D's full mode), so bodies far from the local
  character, such as a creation another peer simulates or one a dedicated host takes over, stay on the ground.
  Terrain3D 1.1.0 divides by zero building it as the terrain loads
  ([#1072](https://github.com/TokisanGames/Terrain3D/issues/1072)) and reads the heights for it one vertex at a time,
  so its libraries are built from [a fork](https://github.com/SubParSuperCar/Terrain3D/tree/ensemble/v1.1.0) with the
  fix (proposed upstream in [#1077](https://github.com/TokisanGames/Terrain3D/pull/1077)) and a backport of upstream's
  bulk height reads, which make the build several times faster; the next release that includes both replaces them.

---

## UI

The UI is an Avalonia application drawn into a Godot `Control` (`Ui`). The Estragonia fork shares Godot's rendering
device (Vulkan, or native Metal on macOS) and forwards input, focus, clipboard, cursors, and windows between the two.

- **MVVM** with CommunityToolkit.Mvvm's source-generated observable properties and commands. View models derive from
  `ViewModelBase` and are created through dependency injection (`services.Create<T>()`).
- **Self-registration.** Services and view models register themselves through marker interfaces (`ITransientObject`,
  `IScopedObject`, `ISingletonObject`); views bind to view models through `IViewFor<TViewModel>` and
  `ViewLocatorService`.
- **Navigation.** `NavigatorService` handles menu navigation (`GoTo<TViewModel>()`, `GoBack()`). A page can be opened
  with arguments for its constructor, such as the document to show, and gets them again when going back to it.
- **Widgets.** In-game windows (Plot Selector, Asset Selector, Property Editor, Paint Palette, Text Chat, Web Browser,
  Lua Editor, Log Output) are widgets (`IWidget` + `WidgetDescriptor`), registered automatically and opened and closed
  by `WidgetManagerService`; they drag, resize, maximize, and reopen where they were.
- **Rendering.** Each UI frame runs Avalonia's queued work (animations, layout) and then redraws only the regions that
  changed, straight into the texture Godot draws, which keeps the rest (Debug builds' render overlays draw through a
  layer instead). A resize starts a new texture, which Godot shows once the UI has drawn to it.
  Margins and panel spacing snap to whole pixels at the UI's scale, which Avalonia's own rounding leaves out or gets a
  pixel wrong. Text that keeps growing (the log output, the chat) lives in AvaloniaEdit documents, which lay out only
  the lines in view; a text block lays out all of its text again on any change.
- **Input** over the UI stays in it, whether or not a control uses it, and the rest reaches the game. Godot's mouse
  filter does this for the mouse, its wheel included, but not for trackpad gestures, so the fork accepts those itself.
- **Theming** follows the OS's light or dark mode and accent color (unless `set_ui_accent` overrides it), adjusting
  colors in the Oklab color space to keep text readable.
- **Rich tools:** a Markdown document viewer (with Mermaid diagrams) for these docs, a Lua editor with syntax
  highlighting, a native web view (closing it ends its page's web process, which WebKit would otherwise keep running,
  media and all, until the game quits), and a pseudo-terminal.
- **Messages.** Code outside `Ui` reaches it only through messages (`Common/Messages/`), such as the Lua console
  changing the UI's scale, theme, or anti-aliasing.
- **Tray icon.** `Tray` is an Avalonia `TrayIcon`, which Estragonia backs with Avalonia's own D-Bus one on Linux (Godot
  has none there) and with Godot's `StatusIndicator` on Windows and macOS. Desktops without a tray show nothing. Its
  tooltip and menu name the process's ID, which tells several running games apart.

---

## Chat and Moderation

- Chat messages are sanitized (whitespace collapsed, control characters removed, at most 256 characters) and checked
  identically on every peer. Chat lines and read-aloud speech shorten long sender names (default names end in a random
  suffix); everything else keeps the whole name.
- The host's profanity filter matches a compressed word list case-insensitively and through common substitutions (like
  "4" for "a"), while avoiding false positives inside ordinary words. It reads text folded first (accents dropped,
  fullwidth and look-alike Cyrillic or Greek letters as Latin) and catches words spelled out a letter at a time.
  Fully masked messages become `<Redacted>`, and only the sender is told when the filter changed theirs.
- The host samples each peer's ping and packet loss, and how long it has gone without input (clients report input now
  and then, and the host times their silence), and broadcasts them; every peer logs players going idle and coming back
  at debug level. ENet's peer timeout is pinned rather than left to
  its adaptive range, and both it and an optional idle kick are host options (`HostConfig`).
- The host can kick peers and ban IP addresses (from the player list or the console). A ban lasts until the session
  ends, kicks every peer connected from the address, and turns it away on reconnect; IPv6 bans cover the whole /64,
  since devices pick addresses within it freely. Banning a peer bans its address, so both ways behave the same.
- Join and leave notices are posted locally, late joiners receive recent history, and messages can be logged to
  per-session text files (`user://chat_logs/`) and read aloud with text-to-speech.

---

## Lua Console and Diagnostics

The in-game console (`` ` `` or `F9`) runs Lua through `LuaExecutor.ExecuteAsync`; `help()` lists every function with
its parameters and what it does (`help("server")` narrows it down). Scripts get a 5-second blocking budget between
yields, and `print` and returned values show what tables hold.

| Group       | Functions                                                                                          |
|-------------|----------------------------------------------------------------------------------------------------|
| App         | `quit`, `restart`, `set_clock_offset`, `set_culture`, `set_discord_on`, `set_vol`, `tts`, `wait`   |
| Building    | `add_inst`, `clr_insts`, `dmp_assets`, `dmp_insts`, `dmp_mats`, `rm_insts`, `set_inst_prop`        |
| Chat        | `chat`, `dmp_chat`, `set_chat_log_on`, `set_chat_tts_on`, `set_profanity_filter_level`,            |
|             | `set_profanity_filter_on`                                                                          |
| Diagnostics | `clr_log`, `dmp_asm_info`, `dmp_env`, `dmp_inp_map`, `gc`, `help`, `print`, `set_watchdog_on`,     |
|             | `trace_frames`                                                                                     |
| Display     | `cap_fps`, `dmp_draw_modes`, `dmp_vsync_modes`, `dmp_window_modes`, `restart_ui`, `set_cam_fov`,   |
|             | `set_draw_mode`, `set_mouse_sens`, `set_stats_on`, `set_ui_accent`, `set_ui_anims_on`,             |
|             | `set_ui_dark_theme_on`, `set_ui_scale`, `set_vsync_mode`, `set_widget`, `set_window_mode`          |
| Moderation  | `ban_addr`, `ban_peer`, `dmp_bans`, `kick_peer`, `unban_addr`, `unban_all`                         |
| Network     | `dmp_peers`, `log_lan_ip4_addr`, `log_wan_ip4_addr`, `set_net_sim`                                 |
| Plots       | `dmp_creation`, `dmp_plots`, `kick_occupant`, `set_plot`, `set_plot_simulator`, `set_plot_spawned` |
| Saving      | `dmp_saves`, `load_creation`, `loc_load_creation`, `rm_creation`, `save_creation`                  |
| Scripts     | `dmp_scripts`, `run_script` (and `require`)                                                        |
| Sessions    | `host_mp`, `host_server`, `join_mp`, `start_sp`, `stop_servers`, `stop_session`                    |
| Tools       | `paint_all`, `redo`, `set_construct_asset`, `set_construct_rot`, `set_paint`, `set_tool_on`,       |
|             | `undo`                                                                                             |
| World       | `loc_add_rand_insts`, `loc_clr_insts`, `loc_stress_test`, `perf_mod`, `set_grav`, `set_sky_time`,  |
|             | `set_static_shader_on`, `set_time_scale`, `tp_char`                                                |

- **Conventions:** functions log their results (`dmp_` ones dump state for reading) and return nothing unless noted,
  e.g., `wait` returns the seconds waited, `host_server` its process ID, and `run_script` whatever the script returns. A
  `player` argument is a peer ID, a player ID, or a unique display name; an omitted `plot_id` means the local plot;
  `{...}` parameters are tables of options (`host_mp({ port = 7800, upnp = false })`), each optional; and `loc_`
  functions edit Core directly, skipping the network and placement rules, so they only run in single-player.
- **Sessions and tools:** `start_sp`, `host_mp`, and `join_mp` go through the same `SessionManager` calls as the menu,
  which follows along, and default to its remembered display name, port, and UPnP choice (Lua never changes them).
  `host_server()` starts a headless dedicated server on this machine (the same executable, plus `--path` for project
  runs) and returns once its UDP port is bound, so `host_server() join_mp("127.0.0.1")` tests multiplayer from one
  window; servers stop with `stop_servers()` or when the game quits, and log to the usual files.
  `set_tool_on("construct", true)` and the `set_construct_` functions drive the tools as the tool bar does (mutex
  included), and `undo` / `redo` walk the same history; headless servers have no tools. `restart()` relaunches with
  the command-line args of a session like the current one (`--single-player`, `--port=...` with the host's settings,
  or `--join=...`, which `CommandLineSession` reads in a regular window too) in place of the launch's own, which may
  describe a session that has ended, so it comes back to play, or to the menu outside a session.
- **Scripts:** files in `user://scripts/` run with `run_script("name")` (in the calling script's environment) and load
  as modules with `require("name")`, so setups and helpers can be kept and shared. Each console run still starts a fresh
  Lua state, so globals don't carry over between runs.
- **Creations:**
  `save_creation("name", { plot_id = 1, compression = "zstandard", level = 19, password = "secret", checksum = true })`
  saves a plot (every option is optional) to `user://creations/`, as JSON if the name ends in `.json` and binary
  (`.ensb`) otherwise, unless `format` says which; `preset = "optimal"` picks Zstandard, as strong as stays quick for
  the creation's size, and a checksum, and any other option set overrides it. Loading tells the formats apart by their
  content, never the name, and `dmp_saves()` lists each save's format, compression, and protection, with its instance
  count and creation date unless it's encrypted. `CreationSaves` (in `Scripts`) owns the files, so the console only
  parses and reports. `SessionManager.SessionStopping`, emitted before the players leave their plots, is when
  `PlotManager` autosaves the local one, on the main thread so quitting can't cut the write short.
  `load_creation("name", "password")` adds a save to the local plot through `AddInstancesAction` batches, so placement
  rules apply and others see it; `loc_load_creation(plot_id, "name")` adds it directly. Both take any path the OS does,
  resolved from `user://creations/` unless it's rooted: that folder is where the names already count from, while the
  working directory depends on how the game was launched. Only loading does; saving and removing keep to plain names,
  which are portable and can't reach a file that isn't a save. Loads skip unknown assets and
  invalid values, and add to what is already there (`clr_insts()` first to replace it). Overwriting a save first copies
  the old file to a backup (`castle.ensb` to `castle.bak.ensb`, one generation), and `rm_creation("name")` moves a save
  to the OS's trash (Recycle Bin, Trash), while `rm_creation("name", true)` deletes it for good after a native Yes / No
  dialog (No by default where the OS supports it; shown off the main thread, so the game keeps running). Permanent
  deletion doesn't overwrite the file first: SSDs and copy-on-write file systems (btrfs, APFS, ZFS) write overwrites
  elsewhere, snapshots keep old blocks, and atomic saves never wrote over earlier versions, so a shred would promise
  what it can't keep. Password-protected saves are the real protection, since every leftover copy stays encrypted.
- **Logging:** Serilog writes colored console output, rolling JSON files, the in-game log view, and toasts for warnings.
  The in-game history keeps the console's colors as styled runs (`AnsiText` reads its escape codes), which the log view
  tracks as segments of its document, so they move with each edit. The engine's own output (Godot's and its addons'
  errors, warnings, and prints) reaches the files and the log view too, through a Godot `Logger` (`EngineLog`); the
  console and the editor already show it, so their sinks skip it. Avalonia's own warnings and errors arrive through an
  `ILogSink` (`AvaloniaLog`), its binding failures as debug. What native libraries and child processes (e.g., WPE
  WebKit's web process) write straight to the terminal stays there: capturing the process's own output would pass
  crash backtraces through a thread that dies with it.
- **Watchdog:** a background thread fails fast if the main thread stops responding for a while, instead of hanging
  silently. The game's own blocking dialogs hold it off, and `set_watchdog_on(false, token)` does too (e.g., on hardware
  slow enough to stall that long while loading), until `set_watchdog_on(true, token)` with the same token.
- **Startup report:** the OS, hardware, build, and commit are logged at startup, so bug reports carry their context,
  with the GPU the game actually renders on beside the ones installed. Each spawned creation logs its mass, assemblies,
  joints, size, and how far its center of mass sits from its middle, and each autoload logs its unloading as well as
  its loading.
- **Partial failures:** a world that fails to load in part asks whether to carry on with what loaded, and a second
  close request while quitting (e.g., behind a dialog that never showed) quits without waiting.
- **Stats overlay:** frame, process, physics, render, and GPU times, VSync and the refresh rate, memory, draw calls, and
  network traffic, in the top-left corner (`F3` or `set_stats_on` hides it, remembered across launches; hidden, it
  costs nothing). `trace_frames(seconds)` measures every frame for a while and says whether frames spend their time
  working or waiting, which tells a slow game from one something paces (VSync, a cap, the compositor, the driver).

---

## Saving

The save format is finished; the console saves and loads creations with it (see above), and a Saves UI comes later.
Creations serialize to a compact binary format (or indented JSON), wrapped in an envelope when they use Zstandard or
Brotli compression, a SHA-256 checksum, or AES-256-GCM encryption keyed with Argon2id; a save with none of these is its
bare payload, so a plain JSON save is a JSON file. Readers reject corrupt data and bound the file size, the decompressed
size, and every count and string, so a malicious file can't exhaust memory. Loading favors recovery: unknown assets,
capped instances, and invalid property values are skipped and counted, never rejecting a whole save. Separate layout and
content versions leave room to migrate old saves.

---

## Builds and CI

- **Release builds** are NativeAOT-compiled and fully trimmed per platform: Windows and Linux (`x86_64` and `arm64`) and
  macOS (universal), each with a lean ZIP, and `x86_64` and macOS with a `-debug` ZIP carrying symbols. Each exports on
  its own architecture's runner (Terrain3D's Arm libraries come from the same fork as the others), and Linux on the
  oldest image, since NativeAOT links against the runner's glibc. NativeAOT looks for native libraries beside the
  executable, so `GdIgnore/PatchExport.cs` flattens the export layout at first launch, and on macOS, whose signed bundle
  can't change, `GdIgnore/PatchBundle.cs` points .NET at the bundle's data directory instead.
- **The JIT build** bundles Windows and Linux (`x86_64`) in one download for testing, with every assembly as a separate
  file.
- **Dedicated server builds** exist for `x86_64`, macOS, and the JIT build. Exporting with `EnsembleServer=true` in the
  environment and a `Server` preset defines `DEDICATED_SERVER`, which leaves out the UI, tools, Lua console, and the
  packages only they use, as well as the native dialog library (a headless process never opens a dialog), and Godot's
  dedicated-server mode strips textures and meshes and starts headless. `Ui.cs` and `AvaloniaLoader.cs` stay as empty
  stand-ins, since Godot resources name them. `resources/`, `world.tscn`, and the map's textures aren't stripped: a
  placeholder can't stand in for a material a C# property types exactly, nor for a texture Terrain3D validates.
- **Every export** leaves out what only development uses: each preset's exclude filter drops the Rider addon and
  Terrain3D's editor UI, and publishing skips the documentation beside referenced assemblies.
- **CI** (GitHub Actions): `test.yml` runs the tests, builds the server, and hosts and joins a session from source on
  every push (`.github/scripts/session-smoke.sh`); `bin.yml` builds every tag (or on demand, which publishes nothing
  unless asked to push to itch.io), smoke-tests every package with the same script (a server build hosts, the regular
  build joins; Windows boots a headless server instead), publishes a release with checksums, and pushes the builds to
  itch.io; a tag with a suffix (`v1.2.3-rc.1`) is a pre-release instead, which skips itch.io and the game's update
  check. `src.yml` publishes source archives, and `cloc.yml` tracks lines of code. Dependabot keeps packages and
  actions current.
- **When CI fails:** downloads and itch.io pushes retry by themselves, but a failed smoke test never does, as a crash
  that only happens sometimes is still one. It uploads its logs, and nothing is released until every package builds and
  passes. "Re-run failed jobs" keeps the packages that did.
- **Release notes** open with a table of the downloads, and `-jit` ends the JIT build's name, so that it sorts below the
  builds meant for playing.
- **Updates:** the game checks GitHub for newer releases on startup and offers each one once.

---

## Repository Layout

| Path                    | Contents                                                                                 |
|-------------------------|------------------------------------------------------------------------------------------|
| `Main.cs`               | The root node: boot, autoload creation, and shutdown                                     |
| `Core/`                 | `EnsembleCore`: the pure domain model (players, assets, instances, plots). No Godot      |
| `GdCore/`               | `RefCounted` wrappers that expose Core to Godot code, signals, and the network           |
| `Sessions/`             | `SessionManager`: transports, handshake, peers, RPCs, and action and snapshot registries |
| `Replication/`          | The game's concrete network actions and snapshots                                        |
| `Scripts/`              | Scene-tree nodes: the world, plots, live creations, assets, players, chat, and more      |
| `build_assets/`         | The placeable asset scenes, by category, with asset scripts beside them                  |
| `Tooling/`              | The building tools, selection, and their manager                                         |
| `Execution/`            | The Lua console's executor and functions                                                 |
| `Ui/`                   | The Avalonia views, view models, widgets, controls, and services                         |
| `Globals/`              | Globally imported accessors and local-player context                                     |
| `Common/`               | Shared constants and utilities: text, audio, input, bit codecs, logging, time, messages  |
| `Saving/`               | The save format and pipeline                                                             |
| `Autoloading/`          | The `[Autoload]` attribute, orders, scopes, and failure policies                         |
| `AutoloadGenerator/`    | The source generator behind `AutoloadRegistry`                                           |
| `Estragonia/`           | The Avalonia-in-Godot bridge (forked and maintained here)                                |
| `Tests/`                | Unit tests for Core, saving, geometry, welds, placement, chat text, and more             |
| `scenes/`               | The main, world, map, plot, player, and camera scenes                                    |
| `shaders/`              | Highlight, plot grid, forward-indicator, helix, and static-effect shaders                |
| `assets/`, `resources/` | Meshes, images, audio, materials, and the map's terrain, models, textures, and scripts   |
| `addons/`               | Third-party Godot addons: Terrain3D, Sky3D, Resonate, and the Rider plugin               |
| `GdIgnore/`             | Build-only code kept from Godot (`PatchBundle`, `PatchExport`)                           |
| `Properties/`           | Launch settings and the launch / side-by-side scripts                                    |
| `.github/`              | These docs, screenshots, helper scripts, and the CI workflows                            |

---

## Principles

- **Canonical over clever.** Prefer the idiomatic, least-surprising solution, and keep it consistent everywhere.
- **Structure first.** Systems get clean boundaries before they get features, so features don't turn into a tangle.
- **Performance matters.** Measure, keep hot paths in C# rather than Godot interop, and trade fidelity for speed where
  the difference is small.
- **Generic parts, specific callers.** Reusable components stay neutral; whoever uses them decides the specifics.
- **Nothing silent.** Failures are logged or shown, and background tasks never fail unobserved.
- **Tidy by default.** ASCII sources, 120-column lines, minimal comments that explain *why*, and zero build warnings.
