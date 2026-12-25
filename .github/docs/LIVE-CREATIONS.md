# Live Creations

How spawned creations work today, from welding to replication and driving ([**section 1**](#1-how-it-works-today) walks
through it), the designs behind them, and what comes next: thrusters, propellers, and buoyancy. The
[**roadmap**](./ROADMAP.md#live-physics) tracks its progress. Decisions are numbered **(D#)**; the table at the end
lists them, resolved or open. Plans are a guide, not a contract: they bend when something unforeseen comes up.

> [!NOTE]
> Ensemble moves fast, and this document may trail the code. Where they disagree, the code is right, and the document is
> due a fix.

---

## Terms

| Term             | Meaning                                                                                    |
|------------------|--------------------------------------------------------------------------------------------|
| Creation         | A plot's build as a whole, static or live (as in saves)                                    |
| Instance         | One placed asset in Core: ID, asset, grid position, rotation, properties                   |
| Static instances | Build mode: frozen AssetHandles under `Instances/Static`, editable with the tools          |
| Spawned / live   | A plot whose creation is simulated, as a `LiveCreation`; editing is locked                 |
| Abut             | Two collider boxes share part of a face within `Epsilon`; edges and corners don't count    |
| Weld             | An automatic, unbreakable rigid link between pieces of two instances whose boxes abut      |
| Group            | The pieces connected by welds (one union-find component), even a single piece              |
| Assembly         | The `RigidBody3D` built for one group; its ID is the group's index in weld order           |
| Piece            | An asset's own colliders (piece 0) or an `AssetPiece` child, riding its group's assembly   |
| Mechanism        | Assemblies linked by joints; one plot's always share its simulator                         |
| Owner            | The peer that simulates a mechanism; the plot's owner by default (network ownership)       |
| Controller       | The occupant whose keys drive a spawned plot; never made its simulator for driving         |
| Proxy            | An assembly on a peer that doesn't simulate it: frozen, kinematic, moved by received state |
| Hand-off         | Ownership moving to another peer, which resumes simulating from the last received state    |
| Anchor           | An asset that freezes its assembly while any anchor on it holds it                         |
| Rider            | A character seated in a creation                                                           |

## 1. How it works today

A plot has two modes. In **build mode**, its instances are frozen asset scenes that players place and edit. In **live
mode**, after spawning, they become physics: a `LiveCreation` that exists only until the plot despawns, so nothing of a
spawn outlives it.

```mermaid
graph TD
    Core["Core: the plot's instances (persistent, replicated by actions)"]
    Core --> Static["PlotHandle's static instances (build mode; always mirror Core)"]
    Core -->|spawn| Live["LiveCreation (live mode; freed on despawn)"]
    Live --> Assemblies["Assemblies: one rigid body per welded group"]
    Assemblies --> Pieces["Pieces: handles and AssetPiece bodies riding along"]
    Plot["PlotHandle: who simulates (epochs, overrides, arbitration)"] -->|hands off, routes packets| Live
```

### The life of a creation

1. **Building.** Players place instances with actions, Core stores them, and each `PlotHandle` mirrors them as frozen
   `AssetHandle` scenes (under `Instances/Static`), which the tools select and characters stand on.
2. **Spawning.** The owner sends `SetPlotSpawnedAction`, and every peer, alike and on its own (no geometry is sent),
   hides the static mirror and creates a `LiveCreation`. It welds every piece whose collider boxes share a face with
   another instance's piece (`Welds`), builds one `Assembly` (a `RigidBody3D`) per welded group with its origin on its
   center of mass, moves each piece into its assembly, links the assets' joints between assemblies, and initializes the
   handles and their components. An assembly's ID is its group's index, so every peer agrees on IDs.
3. **Who simulates.** One peer simulates each creation, and everyone else shows proxies: frozen kinematic copies that
   characters can still stand on. The host decides: an override if any (from Lua, or a timeout), else the arbitrated
   simulator (step 6), else the plot's owner, else itself, and it broadcasts each change with an epoch number. A change
   hands the creation off: the new simulator unfreezes its proxies where they last were, and the old one freezes its
   bodies into proxies.
4. **Streaming.** The simulator sends its moving assemblies many times a second, bit-packed, through the host, which
   checks and rate limits every packet before relaying it, thinning out far creations for a peer when they don't all fit
   its budget. Sleeping assemblies are resent now and then, in case their final update was lost.
5. **Proxies.** Each peer replays the received states slightly in the past, along curves through the positions and
   velocities, so late or lost packets don't show.
6. **Arbitration.** When creations of different plots come close, the host hands them all to one simulator (that of the
   creation with the most assemblies), so their collisions are real physics on one machine, until they've been apart for
   2 s.
7. **Driving.** Each physics tick, the simulator runs its assets' logic (motors, servos, anchors) with the keys of the
   plot's controller: whichever occupant has sat longest in a seat with controls, whose keys reach the simulator
   through the host.
   What that logic decides and must outlast its simulator (an anchor's hold, a motor's latch) reaches every peer as
   asset states.
8. **Despawning.** The owner despawns, or the last occupant leaves. Every peer wakes other creations' bodies that rested
   on this one, frees the `LiveCreation` (and with it every assembly and stream buffer), and shows the static mirror
   again.

Late joiners get each plot's epoch, simulator, and every assembly's latest state in the plots snapshot, so their proxies
start in place.

### Where the code lives

| Path                                | Role                                                                           |
|-------------------------------------|--------------------------------------------------------------------------------|
| `Scripts/Plots/PlotHandle.cs`       | A plot, with `Impl/PlotHandle.*.cs`: the static mirror (`Instances`), spawning |
|                                     | (`Spawning`), who simulates (`Simulation`, `Arbitration`), the controller and  |
|                                     | its keys (`Input`), and packets and late joins (`Replication`)                 |
| `Scripts/Plots/PlotManager.cs`      | All plots, the host's arbitration between them                                 |
|                                     | (`Impl/PlotManager.Arbitration.cs`), and its relay budgets (`Bandwidth`)       |
| `Scripts/Plots/Impl/Placement/`     | Oriented boxes (`Obb`), their grid, and the placement rules and solver         |
| `Scripts/Creations/LiveCreation.cs` | A spawned creation, with `Impl/LiveCreation.*.cs`: building (`Building`),      |
|                                     | streaming and proxies (`Streaming`), asset states (`AssetStates`), seats and   |
|                                     | bound keys (`Seating`), and arbitration spheres and waking (`Neighbors`)       |
| `Scripts/Creations/Assembly.cs`     | One rigid body per welded group, with its proxy replay                         |
|                                     | (`Impl/Assembly.Proxy.cs`), and its motion and forces                          |
|                                     | (`Impl/Assembly.Forces.cs`)                                                    |
| `Scripts/Creations/Impl/`           | Weld groups (`Welds`), jointed ones (`Mechanism`), arbitration spheres, the    |
|                                     | tick and state interfaces (`ISimulationTicked`, `IReplicatedState`), driving   |
|                                     | keys (`DrivingKeys`), and the wire format (`Packets/`)                         |
| `Scripts/Assets/`                   | `AssetHandle` (an asset's root and piece 0), `AssetPiece`, `AssetComponent`,   |
|                                     | and `AssetManager` (each piece's colliders, bounds, and mass); `Components/`   |
|                                     | (`Paintable`, `Seat`, `Airfoil`), `Materials/`                                 |
| `Scripts/Players/`                  | Characters, with `Impl/PlayerHandle.Seating.cs`: sitting, following a seat,    |
|                                     | and standing up                                                                |
| `Common/Input/InputState.cs`        | The keys assets can bind, and a controller's pressed ones as a mask            |
| `build_assets/`                     | The asset scenes, with asset scripts beside them (`Mechanics/Hinges/`,         |
|                                     | `Mechanics/PrismaticJoints/`, `Mechanics/Thrusters/`, and others)              |
| `shaders/helix.gdshader`            | The spring coil (a helix)                                                      |

## 2. Principles

- **Core stays pure.** Live state (bodies, ownership, inputs, seats) is ephemeral: it lives in Scripts and Replication,
  and despawning discards it. Only build state (instances and their properties) is persistent and replicated by actions.
- **The engine is generic; assets are specific.** Scripts knows `AssetHandle`, `AssetComponent`, `Assembly`, and a few
  interfaces, never a concrete asset. Concrete assets depend on the engine, never the reverse, and NsDepCop enforces it,
  kept strict and up to date.
- **Pay only for what you use.** Assets opt in to engine services through interfaces. A block with no logic costs no
  ticks, checks, or allocations, and an asset that opts in gets exactly what it asked for, nothing more.
- **One interop call per body, not per asset.** Per-tick work reads each assembly's state once, works in C#, and writes
  once (as the ConstructTool's cached `ObbGrid` did for placement).
- **The network is the most important optimization.** Live state is bit-packed and quantized, and only what changed is
  sent.
- **Nodes added at run time get explicit names,** never Godot's generated ones.
- **Baja Builders parity for behavior,** improved where Godot allows.

## 3. Asset authoring

### Where asset scripts live

- Engine-provided, reusable components stay in `Scripts/Assets/Components/` (`Paintable`, `Seat`, and `Airfoil`).
- Asset-specific scripts sit beside their scene in `build_assets/`: `Mechanics/PrismaticJoints/Suspension.tscn` and
  `Suspension.cs`. Godot requires a script's file name to match its class, and asset scenes are PascalCase **(D1)**, so
  every `X.cs` pairs with its `X.tscn`. `AssetManager` only registers scenes, so the scripts don't disturb its scan.
- `EnsembleGame.csproj` nests each script under the same-named `.tscn` or `.scn` beside it in the IDE, as `.axaml.cs`
  nests under `.axaml` (the scenes are `None` items, so they can parent), and `config.nsdepcop` lets nothing but
  `EnsembleRoot.BuildAssets.*` reference an asset script.

### Behaviors: components or subclasses

Reusable behaviors are `AssetComponent` nodes dropped under the handle and configured by exports; unique assets (motor,
servo, piston) subclass `AssetHandle`. Both get `Initialize` once their creation exists, and a handle lives in one mode
(build or live) for its whole life.

### Multi-piece assets (motors, hinges, pistons, suspension; done in 0.56.0)

An asset can have several rigid **pieces** that move independently, like a suspension's top and bottom, authored much as
Baja Builders did it (a model, two parts, and a constraint):

- The handle (a `StaticBody3D`) has its direct colliders as piece 0. Each `AssetPiece` child (also a `StaticBody3D`) is
  another piece, with its own direct colliders and meshes. Neither ever moves in build mode.
- Welding works per piece: the weld parts are (instance, piece) pairs, and an asset's pieces never weld to each other
  (as in BB, where motors kept their head and base apart), though other parts may join them into one group.
- A joint is an ordinary Godot joint node, a direct child of the handle, whose nodes are the handle or its pieces, with
  every setting (springs, limits, motors) in the inspector. The handle collects its pieces and joints as it's
  instantiated and unlinks the joints, so no build or preview links bodies; a live creation relinks each joint to its
  pieces' assemblies, at the joint's place, once every assembly is in the tree.
- At spawn, each piece with colliders is reparented into its own group's assembly; the handle rides its first welded
  piece's (its own, unless it has no colliders), and pieces without colliders ride with it. The handle keeps references
  to its pieces, so components never walk the tree after reparenting.
- Godot's `exclude_nodes_from_collision` works per body, and an assembly is one body: a joint that keeps it on stops
  everything on its two assemblies from colliding, not just its pieces. Every joint so far turns it off: the
  Suspension's plates never touch, and a hinge's pieces keep a clearance (D16). Per-piece exclusion, for pieces that
  must touch, is on the roadmap.
- A piece authored on the Query Only layer (the hinges' heads) welds, weighs, and is found by the tools' rays and by
  placement like any other, but nothing collides with it while live. Layers are per body and an assembly is one body,
  so its colliders are left out of the assembly instead. Rays therefore pass through a live head too, though not
  through what is built on it.
- If a loop of welds puts both of a joint's pieces in one assembly, the joint would link a body to itself; it's skipped
  with a warning, as BB builds simply locked up.
- `AssetManager` warns at startup about anything spawning would ignore: bodies other than `AssetPiece` children, joints
  elsewhere than under the handle, and joints that don't link two of the asset's pieces.

### Asset scripts and properties

- An asset with behavior subclasses `AssetHandle` in a script beside its scene, in the namespace of its folder (the
  Suspension's is `EnsembleRoot.BuildAssets.Mechanics.PrismaticJoints`). NsDepCop lets nothing outside
  `EnsembleRoot.BuildAssets` reference an asset script, so the engine never depends on a concrete asset.
- **Properties** are the asset's defaults (the handle's `Properties` export), copied into each instance and edited per
  instance through actions (the PropertyTool's, or Lua's). Keys starting with `_` are the engine's (`_colorHex`,
  `_materialId`); the others are the asset's own. Values are booleans, integers, floats, or strings (`CoreVariant`);
  `AssetManager` warns about any other type, which reads as null. `GdProperties.Check` only makes a value keep its type,
  stay finite, and fit its length limit, so **each asset clamps what it reads** to what it supports
  (`AssetHandle.GetNumberProperty(key, min, max)`): any stored value is safe, and the limits live with the code that
  knows them.
- Exported node references (`[Export] public Node3D CoilEnd`) are resolved when the scene is instantiated, so they stay
  valid however a live creation reparents the pieces; never look them up in the tree later.
- A handle lives one of two lives, static (build mode) or live (`IsLive`), and previews are never initialized.

### Example: the Suspension

- Two plates, `Bottom` and `Top`, both `AssetPiece`s, each welding to its own neighbors. The handle has no colliders of
  its own, so it rides the bottom plate's assembly.
- `Spring`, a `Generic6DOFJoint3D` between them: its Y axis is a spring with travel limits, and every other axis is
  locked (a 6DOF axis's limits default to 0 to 0).
- `Suspension.cs` sets the spring from the instance's properties when live, clamped: `stiffness` (0 to 100,000 N/m),
  `damping` (0 to 10,000 N s/m), `targetLength` (its rest length), `minLength` (how short it may squash, up to 2; 0
  for as close as the plates may come), and `maxLength` (0 for uncapped). Lengths are end to end in grid units, up to 8
  (4 m), read through `AssetHandle.GetLengthProperty`; the plates never come closer than 0.1 m, so its `Spring` lets its
  assemblies collide.
- `Coil`, a cylinder bent into a helix by `shaders/helix.gdshader`, stands on the bottom plate and reaches `Coil End`, a
  marker on the top plate. Its color, turns, helix radius, and tube thickness are material parameters, and its length is
  its node's scale along Y, which the shader divides back out so the tube stays round, so each coil stretches on its own
  with one shared material. While live, the script sets it every physics tick, in the bottom plate's space, so physics
  interpolation stretches it between ticks along with the plates (an instance uniform jumped from tick to tick while
  the plates glided, so fast plates showed the coil a tick behind).

### Materials (the material bank)

- A `MaterialBank` autoload with a static `Instance` (no `Globals` accessor), which loads every `AssetMaterial` resource
  in `resources/materials/`, as assets are found in `build_assets/`. One that fails to load is logged and skipped, while
  a scene that listed them would lose them all. An instance's `_materialId` names one by its `MaterialId`, which, like
  an asset's ID, never changes once shipped; `-1` (matching `Sentinels`) means none, the plain color. Painted
  materials are shared per material and color (`Paints`), so painted geometry still batches. An asset opts in to
  see-through paint with `Paintable.HasAlpha`, which reads `_colorHex` as `RRGGBBAA`, so nothing else pays for
  transparent rendering.
- **(D5)** An `AssetMaterial` holds the look (`Look`, any `BaseMaterial3D` template, its albedo tinted by the instance's
  color) and the physics (`Density`, `Friction`, `Bounce`), so `Paintable` and the mass calculation read the same entry:
  rocks sink, wood floats, rubber grips, and ice slips. An instance without a material uses its asset's `Density`.
- **(D6)** ID 0 is the debug checkerboard (`resources/materials/Debug.tres`, today's look), so existing
  `_materialId = 0` instances keep their look, and new plain assets default to `-1`.
- An assembly has one physics material (Godot sets them per body), blended from its members' (mass-weighted friction,
  minimum bounce). Wheels get grip by being their own assemblies on joints.

## 4. Physics authority

### Model

- Every mechanism has exactly one **simulator** peer. Everyone else shows proxies: frozen kinematic bodies moved by
  received state, which local characters still collide with and stand on.
- **Default:** a creation's simulator is its plot's owner, else the host. The host alone decides and broadcasts each
  change with its epoch, rather than every peer deriving it: one departure can change the owner and clear an override at
  once, and peers handling those in another order would count different epochs.
- **Overrides:** the host alone sets them, per plot for now (`PlotHandle.SetSimulatorOverride`, Lua
  `set_plot_simulator`), and the host is always the fallback. An override lasts until the plot's owner changes, the plot
  despawns, or its peer leaves. Overrides are live state, so they're RPCs from the host, not Core actions. Per-mechanism
  overrides come with mechanisms.
- **Epochs:** each plot has an ownership epoch. Every peer bumps it on spawning and despawning; hand-offs take the
  host's. State packets carry it, and peers drop packets with another epoch or from the wrong sender (the host only
  accepts the simulator's), so a late packet from a previous simulator can never move a body.

### Hand-off

1. The host decides (owner left, override set or cleared, timeout), bumps the epoch, and broadcasts the new simulator
   with it (`RpcSetSimulator`, reliable, to synced peers).
2. The old simulator, on receipt, freezes its bodies into proxies where they are; they hold still until the new
   simulator's states arrive.
3. The new simulator unfreezes its proxies from their latest received state, brought forward to the present, with its
   velocities; bodies that were at rest start asleep, so a hand-off doesn't wake a whole creation. Then it streams.
4. Remaining proxies forget their timeline (another simulator's sequence numbers mean other moments).
5. Until the change reaches everyone, both may simulate briefly; the epoch keeps only the new one's packets.

### Edge cases

- **Owner leaves:** the plot's new owner becomes the default simulator. An empty plot despawns (existing rule), so the
  host fallback only matters for overrides and for owners that stop sending.
- **Simulator stops sending:** simulators send at least a header-only heartbeat a second, and the host takes over a
  creation it heard nothing about for 3 s, as an override (so a flaky connection can't flip it back and forth).
- **Owner lags or cheats:** sessions are invite-only, so checks stay light: the codec only carries finite, bounded
  values (+-16 km, +-512 m/s); the host decodes every packet before relaying it (plot, epoch, at most one packet's
  states) and rate limits relays to 1.5 times what the creation's size lets a simulator send.
- **Despawn mid-hand-off:** every peer frees the creation, and pending packets for it are dropped (no such creation).
- **Late joiners:** `PlotsSnapshot` carries each plot's epoch, simulator, and the latest state of every assembly, moving
  or asleep, so proxies start exactly in place, along with asset states and who sits where (the controller follows from
  that).
- **Lost packets for sleeping bodies:** a body's last update before sleeping may be lost, so sleeping assemblies get a
  slow round-robin keepalive, each about once a second but at most 40 a second per plot, healing stale proxies without
  scaling bandwidth with creation size (a flat 40 a second made a one-body creation resend itself 40 times).
- **Fallen and blown-up bodies:** an assembly below the kill height, or whose simulation blew up (extreme joint forces
  can leave Jolt with NaN), is switched off. The simulator first moves a blown-up one below the kill height, and killed
  assemblies stay in the keepalives, so every proxy follows it out of the world instead of freezing where it was. The
  check runs every tick, ahead of everything else, because one frame drawn with a blown-up body stalls a release build's
  renderer for seconds (editor builds reject the transform with an error instead, which hid this at first).
- **Support despawning:** Jolt leaves bodies asleep when what they rest on leaves the space, and a body handed off at
  rest starts asleep, so a tower propped against a creation that despawned kept leaning on nothing. Despawning wakes
  every peer's own sleeping bodies within the creation's bounds.

### Arbitration: shared simulators (0.55.0, done)

Collisions between bodies with different simulators are one-sided: each simulator sees the other creation as a kinematic
proxy, an immovable wall that arrives late. So when two creations with different simulators get close, the host gives
both to one simulator until they separate, and their collisions become real physics on one machine.

- **Detection, on the host only:** it already has every creation, as proxies or as bodies it simulates, and it decides.
  Every 1/8 s, while two or more plots are spawned, it puts a sphere around each assembly, its bounding sphere (half its
  colliders' bounds diagonal) times 1.5, so the hand-off happens before contact rather than during it. Each pair of
  creations is tested by their spheres' overall bounds first, then only the spheres within the other creation's bounds,
  stopping at the first touching pair (`ArbitrationSpheres`). Proxies' poses are known without asking Godot, so only
  bodies the host simulates cost a read each.
- **Why not areas:** Godot areas were measured first, on 1,462 loose cubes. An `Area3D` per assembly made Jolt track
  every overlap within the creation itself (settled physics went from 0.8 ms to as much as 22 ms a frame), and one area
  per plot, with a sphere shape per assembly, rebuilt its whole compound shape whenever a sphere moved (up to 260 ms a
  frame while the pile settled). The tests in C# cost about 0.05 ms a frame on the same pile.
- **Groups:** creations whose spheres overlap link their plots, and linked plots join with union-find
  (`Arbitration.GetLeaders`), so three creations in a pile share one simulator. Each group goes to the simulator its
  creation with the most assemblies has apart from arbitration (**D9**), which already carries the heaviest load, so the
  work stays spread across players rather than piling onto the host; the others get it as their arbitrated simulator,
  through the same broadcast as any hand-off.
- **Release with hysteresis:** a link holds for 2 s after its creations part, and arbitration moves a plot at most once
  every 2 s, so creations jostling at the edge don't flap between machines.
- **Precedence:** a manual or timeout override beats arbitration, which beats the plot's owner. Despawning ends a plot's
  links at once, and a departing simulator loses the arbitrations it held; an owner change only changes whom its group
  goes to.
- **Cost:** nothing in single-player or with fewer than two spawned plots. Otherwise, creations far apart cost a bounds
  test each review, and 1,462 bodies the host simulates cost about 0.4 ms a review, mostly reading their transforms.

## 5. Replication

- One unreliable-ordered RPC per plot per tick from the simulator (channel 2; characters use 1), relayed by the host to
  synced peers, as with characters.
- **Bit-packed, not byte-aligned.** Header: plot ID, epoch, sequence. Per moving assembly: ID (its group's index in weld
  order), position (1/512 m, relative to the plot), rotation (smallest three), and linear and angular velocity (see the
  bit budget below).
- An assembly's origin is its center of mass, so its position and velocities describe the point it rotates about (with
  the plot's origin, proxies extrapolating a rolling ball swung it meters off course).
- Sleeping assemblies send nothing beyond the keepalive round-robin (section 4).
- **Budget per stream:** past a fixed number of states per plot per stream, awake assemblies take turns, each sent less
  often, and bodies that just fell asleep go first.
- **Budget per peer:** the host shares a relay budget per peer among the creations streaming to it, nearest first
  (`RelayBudget`): each takes its full rate if that fits, or else only every second or fourth stream. Nothing thins
  until the budget runs out, and a far creation never stops altogether. A stream's packets go together or not at all. A
  proxy's replay stays further behind the rarer its streams arrive, so a thinned creation still moves smoothly, only
  later.
- **Proxies replay behind:** each state is stamped with the simulator's moment (sequence numbers advance every stream
  tick, a whole number of physics ticks) on a local timeline that follows the earliest arrivals. Proxies follow a
  Hermite curve through the buffered positions and velocities (straight across impacts, so nothing dips into what it
  hit), spin rotations by their angular velocities, extrapolate at most 1/10 s when a state is late, and snap when far
  off. Snaps use the space hop (see the Jolt kinematic note), or a snapping proxy would shove nearby bodies.
- **Testing:** Lua `set_net_sim(latency_ms?, jitter_ms?, loss?)` delays (in order) and drops this peer's incoming live
  state, creations and characters, to try poor connections without outside players.
- Input masks: unreliable full masks on change, plus a few repeats a second, controller -> host -> simulator (section
  8).
- Seats: sitting and leaving are actions (section 9); seated characters only send their flashlight.

Bit budget per moving assembly (after a header of plot ID 8 bits, epoch 16, sequence 16, and count 16):

| Field            | Encoding                                                          | Bits |
|------------------|-------------------------------------------------------------------|------|
| Assembly ID      | The group's index in weld order                                   | 16   |
| Position         | Fixed point relative to the plot origin: 1/512 m steps, +-16384 m | 72   |
| Rotation         | Smallest three: 2-bit index, 3 x 10 bits                          | 32   |
| Linear velocity  | 1/32 m/s steps, +-512 m/s (past Jolt's own limit)                 | 45   |
| Angular velocity | 1/32 rad/s steps, +-256 rad/s (the project's limit on spin)       | 42   |

## 6. Asset logic at runtime

### Ticks

- Opt-in interfaces, not base classes, so a wing component can sit on any asset:
    - `ISimulationTicked.Tick(in SimulationTick tick)` - physics logic (motors, forces, aerodynamics). Runs only on the
      peer simulating the asset's creation, once per physics tick, from one loop per creation in instance-ID order. Not
      simulating means not ticked, so assets never check ownership themselves.
    - Plain Godot `_Process` for visuals on every peer (lights, effects). Normal Godot callbacks stay available, but
      heavy per-tick work belongs in the simulation tick.
- The tick argument carries the controller's input and the tick's length, so an asset implements one method and writes
  no plumbing. Motion and forces belong to each assembly (below), which an asset reaches through the pieces it moves.
- `LiveCreation` collects the ticked handles and components once at spawn, so 1000 motors cost one engine callback plus
  1000 C# calls per tick.

### State and forces

- `Assembly.State` is the body's motion this tick (`BodyState`: its transform, whose origin is the center of mass
  (section 1), and its linear and angular velocity), read from the engine lazily, at most once per assembly per tick, so
  the assets that ask share one read and the rest pay nothing. A point's velocity is `v + w x r` from that state
  (`GetVelocityAt`), with no call of its own. Motors and servos read their pieces' motion from it too.
- `Assembly.AddForce(force, position)` and `AddTorque` take world-space values and sum them in C#: a force at a point
  becomes a force and a torque about the center of mass, so a force on a piece pushes the piece's assembly, not the
  handle's. A thousand wings make a thousand C# additions, not a thousand interop calls.
- `LiveCreation` applies each assembly's sums once every ticked asset has run, and only those that aren't zero, since
  applying a force wakes a body: a hover thruster at no power lets its creation fall asleep, as an idle motor does.
  Both are for simulation ticks, which run before the tick's physics step.
- Joint motors are driven through their joint (target velocity, max torque or force), set only when a value changes.

### Ownership-dependent state

Live asset state (a servo's target, a motor's throttle) is derived from inputs and physics, so a new simulator rebuilds
it on hand-off. Anything that must survive a hand-off travels in the replication stream (section 5); nothing else is
promised.

## 7. Mechanisms and joints

The Suspension, the Free Hinge, the Motor, the Servo, and the Piston are built.

- A **mechanism** is a set of assemblies linked by joints. A joint can't span two machines, but each plot's creation has
  one simulator (and arbitration merges close plots), so no joint ever does; mechanisms only matter once simulators can
  differ within a plot.
- Joint mapping in Godot with Jolt (the 6DOF spring, limits, and equilibrium point were verified in a prototype: a
  spring sags exactly m g / k, and a limit left at 0 to 0 locks its axis):

| Asset      | Joint                                      | Driven by                                          |
|------------|--------------------------------------------|----------------------------------------------------|
| Free Hinge | `HingeJoint3D`, free                       | -                                                  |
| Motor      | `HingeJoint3D`, free until driven          | The keys set the target velocity, under its torque |
| Servo      | `HingeJoint3D` with its motor and limits   | A P-controller toward its limit, or back to center |
| Piston     | `Generic6DOFJoint3D`, one linear axis      | A linear motor toward an extension target          |
| Suspension | `Generic6DOFJoint3D`, a linear spring axis | Authored stiffness, damping, and travel            |

- Strengths are asset properties (non-underscore, so the PropertyTool edits them), scaled for creations built at the
  default density. The mechanical assets themselves are lighter than that on purpose, so what is built from them stays
  agile.
- Joint stability suffers at large mass ratios, worst when a light link joins heavy bodies (a wheel on a motor on a
  suspension). Jolt's velocity steps stiffen every joint at no measurable cost, and light wheels keep the ratios low;
  lowering every density instead makes joints worse, as their torques and springs stay as strong.
- An assembly much lighter than one it's jointed to gets more inertia at spawn (`LiveCreation.ScaleLightInertias`),
  which its joints need to hold it in line; its mass, and so the creation's weight, stays the same. How much lighter
  depends on the joint. One that only hinges hold may be a wheel, which more inertia would make slow to spin up, so it
  is left alone longer. One held by any other joint (a suspension's plate under a car) never spins freely, so it is
  helped sooner: left alone, a hard landing could bend its joint for good, far past the axes the joint locks.
- A creation can't turn itself, but Jolt lets a fast engine do it: a part that orbits in its joint leaves its circle a
  little each step, and Jolt moves it back rather than pushing it, which drops angular momentum. The engine then turns
  the whole creation, with nothing to see for a cause. `Mechanism` gives each mechanism back what the last step dropped,
  as one body, so its insides move as they would anyway. In the air, it knows all the momentum the mechanism should
  have; while something touches it, only what the moved parts dropped. A creation still turns against an engine that
  speeds up, as a real one would.

### Driven joints

Measured in a prototype with the game's physics settings; each point is what an asset script must account for:

- **Motors** read as metric: speed in RPM and torque in newton-meters, with a negative speed reversing them. The script
  converts both, as Godot's `motor/max_impulse` is an impulse per physics tick (torque times the tick's length) and a
  positive target velocity spins `node_b` backward about the joint's Z axis.
- **The keys (D11):** forward and reverse each drive the motor. Neither pressed, or both, is idle, so opposing keys are
  never undefined.
- **Idle (D10):** a motor coasts, its joint free, unless a property holds it at zero speed as a brake.
- **Toggling:** a property makes a key press latch the motor on, until the other key reverses it or the same key stops
  it. The latch is an asset state, so it survives a hand-off. Hinges and pistons share these keys (`DrivingKeys`).
- **Torque falloff:** torque is constant by default, as Ensemble isn't after realism. An optional property makes it fall
  in a straight line from full at a standstill to none at full speed, as in a real electric motor.
- **Writing to joints:** changing a motor's parameters wakes a sleeping creation, so scripts never wake bodies, but must
  write only changes for an idle creation to fall asleep.
- **Speed limits:** Jolt caps every body's spin with a project setting, set to the most the stream carries, which still
  stays under half a turn per tick. Proxies replay even the fastest motor at its true speed.
- **Servos:** Godot's hinge reports no angle, so the script finds it from the two assemblies' transforms. Too high a
  proportional gain makes the arm chatter, since the motor answers a tick late. A key aims at the limit that way, its
  speed capping how fast it turns; with neither pressed the servo returns to center (a property can make it hold
  instead), and with both it stays put (D11). The widest limit lets it turn a full circle.
- **Pistons:** the 6DOF joint's linear motor takes its force limit in newtons, unlike a hinge's impulse per tick, and a
  positive target velocity moves `node_b` out along the joint's axis. Godot reports no extension either, so the script
  finds it from the two assemblies' transforms, and the servo's P-controller aims at its maximum length (measured out
  from fully in, unlike a suspension's end-to-end lengths) while extending, and at fully in while retracting or released
  (a property can make it hold instead). Its limits stop it at fully in and just past its reach, and its shaft stretches
  between base and plate on every peer, as a suspension's coil does.
- **Anchors** hold their assembly frozen with an `OwnershipFlag`, so several on one assembly don't undo each other. A
  frozen assembly counts as at rest, so it streams only keepalives. Whether it's switched on is an asset state.
- **Pieces keep a clearance (D16):** a motor's joint lets its two assemblies collide, with a little more than Jolt's
  contact margin between its head and base, so they never weld or touch while everything else on their assemblies still
  collides. The head itself is query-only, so it never scrapes on what surrounds it either. A head can be small or
  light, but not massless: a lone massless assembly stays frozen, and light heads held up as well as heavy ones.
- **Skid steering** needs torque beyond what the wheels' grip resists sideways, or the two sides just stall against each
  other, so it favors high torque limits and short wheelbases.
- **Rigid cars flip on sharp bumps,** and bouncy wheels flip sooner, so real driving needs suspension.

## 8. Input

- **Controller:** each spawned plot has at most one: of the plot's occupants sitting in control seats, whoever sat down
  first, owner or not, so riders hand control around by swapping seats. Players who don't occupy the plot never get
  control. No controller means no input.
- **Input state:** the controller's pressed keys (Godot `Key`s; mouse buttons stay with the camera), from a fixed table
  of up to 64 bindable keys (letters, digits, arrows, Space, Shift, ...), as a 64-bit mask. Every send carries the whole
  state, so presses and releases are found by comparing with the previous mask: no start / stop bits or toggles, and a
  lost packet can't invert a key.
- **Bindings live on assets,** as editable properties suffixed `Key` (e.g., a motor's `forwardKey`, `reverseKey`), so
  the Property Editor knows to show them as key pickers. Values are Godot `Key` codes as integers: compact in saves and
  packets, shown by name in the UI (harder to hand-edit in JSON saves, an acceptable cost). Assets read
  `tick.Input.IsPressed(Key.Q)`.
- **Flow:** the controller samples its mask each physics tick (empty while the UI sinks input) and sends it to the host
  whenever it changes, plus a few times a second regardless, so a lost press or release heals itself and a key can't
  stick. It's a custom RPC, not an action: it changes too often for the action rate limiter, and needs no validation
  beyond "the sender is the plot's current controller", which the host checks. Every peer derives the controller alike
  from the plot's occupants and seats (seat actions apply in the host's order everywhere, and snapshots keep the order
  riders sat in), so it needs no replication, and a simulator with no controller zeroes the input
  itself, as it does when a controller's updates stop arriving, so nobody can leave a key held. Only the keys the
  creation binds are sampled and sent.
- **Who receives it (D8):** only the creation's **simulator**, via the host; it drives the physics (which way motors
  spin), not the plot owner as such. Controlling never moves the simulation to the controller (D14). What an asset
  decides from input and must outlast its simulator or show on other peers (an anchor, a motor's latch, a glass that
  turns from water to wine) is an asset state, and visuals that follow physics (a spinning rotor) need nothing extra,
  since the proxies already move.
- **A new simulator** takes the keys already held as held, so a hand-off can't read them as fresh presses, and sends
  every asset state once, which also corrects any change the host refused from the old simulator mid-hand-off.
- While seated, the controller's character doesn't walk; the camera keeps mouse look and follows the seat.
- **Bound keys come first:** while a player controls a creation, a key it binds stops doing what it does in the game
  (camera yaw, the flashlight, a reset), rather than doing both.
- **Leaving a seat (D2):** the `character_seat_leave` action, defaulting to Space, unless the creation binds Space for
  its controller, who can still leave by resetting, unless it binds that too.

## 9. Seats and characters

- A `Seat` component makes any asset a seat, so seats can come in many styles. It exports an `Area3D` whose origin is
  the sit point and whose shape detects touches; the area sees only characters, and watches only while live. One Seat
  asset covers chairs and control chairs, with a `hasControls` property (D15).
- **Sitting (D3):** on touch, as with Roblox's seats in BB, with a short cooldown after leaving so you don't sit right
  back down. **Anyone may sit in any seat (D4),** but only the plot's occupants can control (section 8).
- **Sitting and leaving are actions (D12),** like every change a player asks for, so they're validated, rate limited,
  and ordered against despawning. Scripts can't reach Replication, so a local character's touch raises an event on
  `Seat`, which the action's own registration in Replication subscribes to.
- **While seated,** the character's body leaves the physics space (the same hop as teleports), and its controller stops
  moving it. A seated character adds no weight, so a creation behaves the same with or without riders.
- **Characters follow seats (D13):** the seat knows its occupant and where to sit, and the character knows its seat. On
  each physics tick, after the creation moves, the character's `PlayerHandle` copies the sit point's transform, and the
  camera follows it. They all interpolate between the same two ticks as the seat, and every peer does this against its
  own copy of the creation, so a rider can't lag behind their seat. Being parented instead would free the character with
  the seat's piece.
- **Leaving:** the body re-enters the space where it fits, found by the engine rather than spatial code of our own: it
  tests a move from above the seat's assembly down to the seat, against whatever is really there, and lands on the first
  thing it meets, so under a roof it stands on the roof. Then it regains control.
- **Anything that moves or removes a seated character leaves the seat first,** and a teleport waits for the host to free
  the seat, so peers always agree on who sits where: teleports (H reset, `tp_char`, despawn's return to the plot, spawn
  clearing), despawning, the seat's assembly being killed (which also respawns the rider, who would otherwise keep
  falling), the occupant leaving or being kicked from the plot, or leaving the session. `PlayerHandle.Teleport` leaves
  the seat before the hop, so every caller gets it.
- **Replication:** the sit action names the seat (plot ID, instance ID), and a seated character's states only matter for
  its flashlight, so it sends one only when that changes or as a keepalive. A joining peer gets the seated characters
  with the plot's snapshot, after its creation exists.

### Characters versus creations (research)

Characters are kinematic: creations can't push them, a creation hitting one stops as if it hit a wall, and a walking
character may shove a creation (see the Jolt kinematic note). The goal is the reverse: creations push characters, and
characters never disturb creations. Godot's layers and masks can't make that one-way (a pair collides if either side's
mask matches), and a collision exception would also hide creations from the character's own motion queries, so it would
fall through what it stands on. Options to prototype later:

- **Dynamic characters** (Roblox's model): pushed naturally and ride creations by friction; a large rework of
  `CharacterController`.
- **Kinematic characters that yield:** detect creations moving into the character each step and move it out of the way
  first, so contact rarely builds.
- Accept today's behavior until vehicles make it matter (the current choice). Players deliberately blocking others'
  creations could later be handled by moderation (e.g., per-plot blocklists).

## 10. Aerodynamics and other forces

- An `Airfoil` component on any asset: area (its handle's bounds across its marker's normal by default, overridable), a
  lift curve (a thin airfoil's, linear in the angle of attack up to a stall angle, then a flat plate's), and drag (skin
  friction, the drag of lift while the flow is attached, and a flat plate's from the air it turns). Each simulation tick
  it finds the airflow at its marker from the assembly's state (`v + w x r`) and adds lift and drag there: a few dozen
  float operations, no interop.
- Thrusters and propellers work the same way: input-driven forces at a point.
- Buoyancy (from material densities, section 3) and optional global air drag fit the same accumulator.
- None of this costs anything for assets without these components.

What each needs, for asset authors and for the code (each waits for its model):

- **Directions come from the scene.** A component exports a marker `Node3D` whose axes give its thrust or its
  chord and normal, so an author aims it in the editor instead of typing vectors; the component reads the marker's
  transform relative to its piece once at spawn.
- **Thruster (next):** pushes along its marker while its key is held (or latched, as motors toggle), with its thrust as
  a property. Its flame follows input, which only the simulator has (D8), so it replicates its throttle as an asset
  state.
- **Hover Thruster (built):** casts one ray from the middle of its face each tick, on the simulator alone, and pushes
  back the harder the nearer what it hits, like a spring that only pushes, damped by its closing speed so it settles
  instead of bobbing. The closing speed is relative to what it hits when that's part of its own creation, so a
  thruster pushing a crank pushes as hard on a moving car as on a parked one. The damping is a property, on by default:
  without it, a hovering creation bobs, and an engine revs faster, as its thrusters no longer ease off what moves away.
  Its power, which its keys raise and lower over its wind-up time, scales its range and force, and is an asset state.
  With its reaction force (off by default, as players of similar games expect), what it pushes off of its own creation
  is pushed back at the hit, so a creation can't push itself along, and engines built from thrusters stay put; other
  creations' bodies are only pushed by their own simulators, so they get no reaction. It can ignore other creations,
  seeing past their bodies one cast at a time. Hundreds of them cost on the order of a millisecond per physics tick.
- **Airfoil (built):** the Wing Panel is the first, a Plate with the component. Lift is about the airflow's square, so
  the airspeed it counts is capped, which keeps a light surface's drag from overshooting within a tick, and its lift and
  drag scales are clamped (`GetNumberProperty`), so no property launches it.
- **Propeller:** a driven hinge whose blades are airfoils works with no special code, but costs a few airfoils per
  propeller; a cheaper Propeller pushes along its axis in proportion to its hinge's measured spin.
- **Piston:** no accumulator; a driven joint (section 7).
- **Order:** the Hover Thruster brought the accumulator and state, and the Wing Panel the Airfoil; the Thruster, the
  Propeller, and buoyancy now cost one script or component each.

## 11. Performance

Measured on an i7-9700K, 2000 loose instances (2000 assemblies, the worst case):

| Step                                      | Before (ms) | After 2271745 (ms) |
|-------------------------------------------|-------------|--------------------|
| Prep (read instances, disable static set) | 32          | 33                 |
| Weld groups                               | 29          | 29                 |
| Instantiate members                       | 78          | 78                 |
| Enter the tree (bodies, render instances) | ~140        | 99                 |
| Register shapes                           | 36          | 5                  |
| Initialize components                     | 15          | 22                 |
| Total                                     | ~335        | ~300               |

Welded creations are cheaper (one 2000-member assembly: ~280 ms). The rest is mostly Godot's own cost per node (~12 us
to enter the tree), so the remaining wins are structural:

- Spawning works in one frame, which is simplest (nothing happens mid-build). Spreading it over a few frames (build
  assemblies in batches with frozen bodies, release together) would trade one hitch for several short frames, if the
  hitch ever matters.
- Keep asset scenes lean: every node costs on every spawn, and members can't drop their nodes.
- Measure the static set's disabling separately (the 33 ms prep includes disabling 2000 static bodies).

At runtime: the batched simulation tick, force accumulators, cached body state, and sleeping bodies keep per-tick work
proportional to what moves and thinks, not to what exists.

## 12. History

| Version | What it added                                                                                  |
|---------|------------------------------------------------------------------------------------------------|
| 0.52.0  | Single-player spawning: welds, assemblies, mass, the kill height                               |
| 0.52.x  | Spawn token cost by instance count, `dmp_creation`, faster spawning, the material bank         |
| 0.53.0  | Multiplayer with the host simulating: proxies, the bit-packed wire format, epochs, keepalives, |
|         | late joins                                                                                     |
| 0.54.0  | Plot owners simulate: host-decided hand-offs, overrides, timeouts, relay validation, the       |
|         | stream budget, center-of-mass origins, the 100 ms replay, and the poor-connection simulator    |
| 0.55.0  | Arbitration; traffic in the stats overlay; despawning wakes its neighbors                      |
| 0.56.0  | Asset pieces and authored joints, the Suspension and its coil, asset scripts with clamped      |
|         | properties, and `LiveCreation` split out of `PlotHandle`                                       |
| 0.57.x  | Suspension lengths in grid units, end to end; a jointed asset's two sides collide; joints      |
|         | straighten before their bodies sleep (Baumgarte factor 0.5)                                    |
| 0.58.0  | Simulation ticks, the Motor, seats, input from a plot's controller, and key pickers in the     |
|         | Property Editor                                                                                |
| 0.58.1  | The Servo, Free Hinge, and Anchor; riders and coils interpolate with what carries them         |
| 0.58.2  | Relay budgets per peer, asset states that survive hand-offs, and seated input                  |
| 0.60.0  | The Piston, body state and forces, the Hover Thruster, and the Airfoil (the Wing Panel)        |
| 0.61.0  | Hover Thrusters that react on their own creation, wind up, and see past others; gravity as a   |
|         | world setting; coils stretch by their scale; riders stand up beside a roof, not on it          |
| 0.63.x  | Query-only hinge heads, straighter suspensions under heavy bodies, and Hover Thrusters damped  |
|         | relative to the part of their own creation they push                                           |
| 0.63.3  | Mechanisms keep their angular momentum, so fast engines no longer flip creations in the air    |
| Next    | The Thruster, propellers, and buoyancy                                                         |

## 13. Decisions

| #   | Decision                            | Resolution                                                        |
|-----|-------------------------------------|-------------------------------------------------------------------|
| D1  | Asset scene naming                  | PascalCase scenes; `X.cs` beside `X.tscn`, nested in Rider        |
| D2  | Leaving a seat                      | `character_seat_leave` (Space), unless a seated asset binds Space |
| D3  | How to sit                          | On touch (BB parity), with a cooldown after leaving               |
| D4  | Who may sit                         | Anyone in any seat; only plot occupants control                   |
| D5  | Texture bank or material bank       | Material bank: look plus physics                                  |
| D6  | Material ID 0                       | Debug checkerboard; plain assets default to -1                    |
| D7  | Multiplayer or asset logic first    | Multiplayer first                                                 |
| D8  | Who receives input                  | The simulator only; assets replicate input-driven looks           |
| D9  | Who simulates an arbitrated pair    | The simulator of the creation with the most assemblies            |
| D10 | What an idle motor does             | Coasts, with an optional brake property                           |
| D11 | Opposing keys                       | Cancel: a motor idles, a servo stays put                          |
| D12 | How seats change hands              | Actions, as for any change a player asks for                      |
| D13 | How riders move                     | Characters follow their seat each physics tick, unparented        |
| D14 | Does controlling move the simulator | No; the plot's owner usually simulates, whoever controls          |
| D15 | Chairs and control chairs           | One Seat asset with a `hasControls` property                      |
| D16 | A motor's head against its base     | A clearance, leaving both assemblies collidable                   |
| D17 | Who controls among seated occupants | Whoever sat down first, not the oldest occupant                   |
