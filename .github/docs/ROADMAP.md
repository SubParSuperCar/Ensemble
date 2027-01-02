# Ensemble Roadmap

A living checklist. Not exhaustive, not ordered by priority within a section, and subject to change. The design behind
spawned creations, and what comes next for them, lives in [**LIVE-CREATIONS.md**](./LIVE-CREATIONS.md).

- `[ ]` not started, `[x]` done, `(WIP)` in progress, `(deferred)` parked
- `(S)` about a session, `(M)` a few sessions, `(L)` a week or more

---

## Tooling

The tool suite, in rough intended order of implementation.

- [x] DestructTool (Delete) - remove instances from the local plot
    - [x] (S) SolidHighlight, a flat-color variant of AxialHighlight, red for destruct
    - [x] (S) Raycast collision mask - the tools' rays hit World, Static Instances, and Query Only, never
      characters
    - [x] (S) "Clear All" toolbar button - visible only with DestructTool on, owner, not spawned; disabled at 0
      instances; double-click to confirm; disables DestructTool after use; undoable like any tool edit
    - [x] (M) Multi-selection - `Shift`-click to toggle, click a selected instance to delete them all, bulk
      `RemoveInstancesAction` (up to 256, token cost scales with count)
    - [x] (S) Marching ants - selected instances' highlights dash their edges, marching toward each axis's positive end,
      while the hovered one's edges pulse (a hovered selected one does both)
- ConstructTool (Place) - place the selected asset (WIP)
    - [x] (M) Raycast placement, face/grid snapping, rotation, ghost preview
    - [x] (M) OBB SAT-based intersection resolution - previews push out of overlaps by the minimum translation, snap
      their edges to the plot's grid, and never clip
    - [x] (S) Shared placement rules (`PlotPlacement`) - bounds, overlap, and quotas, also validated server-side
    - [x] (M) Asset Selector UI - categorized tree of placeable assets, feeds the tool
    - [ ] (S) Fade the placement preview in and out as it appears and disappears
    - [ ] (M) Mirror mode - each placement (and its deletion) also happens mirrored across the plot's middle, along X,
      Z, or both, so a symmetrical car or plane is built one side at a time; mirrored rotations need assets'
      handedness (a wedge mirrors into a rotated wedge, but not every asset has a mirror twin)
    - [ ] (M) Surface-aligned rotation - an option to turn the preview to the hovered face's normal (Flightpoint
      parity), toggled from the Asset Selector, whose footer may need a second row for it
    - [x] (S) Press feedback - the Asset Selector's X / Y / Z buttons (and the Property Editor's Copy / Paste) briefly
      swap their foreground and background when used, by click or keybind, so each press is visible
- PropertyTool (Edit) - view/modify asset properties not prefixed with an underscore
    - [x] (M) Selection and merged properties - one value where the selected instances agree, a neutral one (marked
      mixed) where they differ, and separate entries for same-named properties of different types
    - [x] (M) Property Editor UI - a filterable, alphabetical list with an editor per type, mixed markers, and copy /
      paste buttons, open while the tool is enabled
    - [x] (S) "Show Internal" option - also lists `_`-prefixed properties (e.g., `_colorHex` as "Color Hex"), to test
      painting and materials before the PaintTool exists; only the tool filters them (`PropertyTool.IsInternalShown`),
      since the actions already accept them
    - [x] (S) Reset buttons - a Property Editor row can reset its property to the asset's default (as Lua's
      `set_inst_prop` does with `nil`), for the whole selection, when its assets agree on one default and some
      instance differs from it
    - [ ] (M) Property metadata (deferred) - per asset, not per instance: ranges (min, max, maybe a step) for numeric
      properties, descriptions, units, and named choices for integers (enum- and flag-like), authored in the
      inspector like other asset settings, so a new `AssetHandle` needs no code for basic limits. The Property Editor
      reads them for its ranges, sliders where both ends are set (exponential where a range spans magnitudes, like
      force), tooltips, and dropdowns, and the asset's getters clamp to them; Core never enforces them. Dependent
      limits (e.g., Suspension's `targetLength` within its minimum and `maxLength`) stay in code
    - [ ] (S) More ways to pick a key - beside pressing it, type its numeric Godot key code, or search the keys by name
      and choose from the results, for keys a player's keyboard lacks or can't easily produce
    - [ ] (S) Expandable text fields - a longer string's field expands to edit it over several lines, while the list
      stays compact by default. Open: how it expands, and how to enter a line break, as Enter commits the edit
- PaintTool (Paint) - drives the `_colorHex` / `_materialId` asset attributes, which `Paintable` assets follow
  (materials come from the `MaterialBank`: a look plus density, friction, and bounce)
    - [x] (M) The tool - a brush (a color and a material, each applied or not) painted by click, by stroke (every
      instance swept while held, as one edit), by marquee, or onto the whole plot (Paint All); `Ctrl`-click or the
      eyedropper takes the brush from an instance; Lua `set_paint` and `paint_all`
    - [x] (S) Stable material IDs - a material's ID and name are its own, like an asset's, not its place in the bank
    - [x] (L) Paint Palette - a widget with a color field and sliders, RGB / HSV / hex entry, named and recent swatches
      (remembered across launches), and a searchable grid of materials with rendered previews and their stats
    - [x] (S) Paintable alpha - an opt-in `Paintable` setting under which `_colorHex` is `RRGGBBAA` instead of `RRGGBB`,
      so only assets meant to be see-through pay for transparent rendering
- [ ] TransformTool (Move; the name is open) - select instances (or all of them), then move and rotate the selection
  by the same snapping as placement, and duplicate it, so one reusable section is built once
    - [ ] (S) Core moves - `IInstances.Move(id, position, rotation)` and a `Moved` event, keeping the instance's ID and
      properties (today a move would be a remove and an add, which renumbers it and resets anything keyed by its ID)
    - [ ] (M) `MoveInstancesAction` - up to 256 references and their new transforms, validated against the plot's
      boxes as a whole (instances in the selection don't block each other), undone by moving back
    - [ ] (M) Duplicating - an `AddInstancesAction` of the selection's specs at the new transform
- [x] (M) Shared ToolCommon - TriggerAction, collision masks, etc.
- [x] (M) MultiSelector - shared multi-selection state across tools, Baja Builders click semantics
- [x] (M) Marquee Selector - Ctrl+drag to box-select, Shift to toggle-select, Esc to cancel, Baja Builders parity
- [x] (S) Plot outlines - the local plot's boundary rises from its grid in the active tool's color (white, with marching
  ants, while hovered in the Plot Selector), fading in and out as it rises and sinks
- [ ] (S) Fade the delete tool's selection highlight boxes in and out, as the plot outlines do
- [ ] (M) Selection widget - sets, adds to, or narrows the shared selection by criteria (asset ID or name, material,
  color, a property's value, inside a box), for every tool that selects; `MultiSelector` already holds the state, so
  it's queries over the plot's instances plus a layout the owner designs
- [x] (S) Scripted building - Lua `add_inst`, `rm_insts`, `set_inst_prop`, and `dmp_insts` work on the local plot
  through the same actions (and validation) as the tools, so they also work in multiplayer
- [x] (S) Console saves - `save_creation` / `load_creation` (through AddInstancesAction batches, paced under the rate
  limit) / `loc_load_creation` / `rm_creation` (to the OS trash, or for good after a Yes / No dialog) / `dmp_saves`,
  with a one-generation backup on overwrite, in `user://creations/`; the Saves UI below will share the same path
- [ ] (M) Build share codes - `copy_build()` / `paste_build(code)` turn a plot into a short compressed text code to
  paste in chat (reuses the save pipeline)
- [x] (M) Undo / redo - a local history the tools push to, not part of the actions (Lua and large scripted edits stay
  out of it): each entry pairs a redo with an undo thunk that submits the counter-action (e.g., re-adding removed
  instances), so validation still applies; `Ctrl+Z` / `Ctrl+X` (beside the clipboard keys) or `Ctrl+Y`, cleared
  when the local plot changes
- [x] (M) Clipboard - `C` / `V` (or with `Ctrl`) copy the selection's shared properties and paste them onto others,
  next to undo / redo on the same hand
- [ ] (M) Build replays - record a plot's add / remove / property actions and replay them as a time-lapse

## Multiplayer / replication

SessionManager (`Sessions/`) has the infrastructure (pluggable transports, a versioned auth handshake, server-assigned
player IDs, self-registering RPC actions and late-join snapshots, kicks, graceful shutdown notices). Actions and
snapshots live in `Replication/`, and actions are submitted with `new SetPlotAction(id).Submit()`.

- [x] (M) Main-menu session sub-menu - Single-Player / Multi-Player, Host / Join, address, port, password, remembered
  display name
- [x] (M) Late-join state sync - PlotsSnapshot (occupants, owner, spawn state, instances + properties), requested by the
  client once its world exists; actions are withheld from a peer until it is synced
- [x] (M) Add / Remove / ClearInstancesAction - ConstructTool, DestructTool, and "Clear All" go through actions
- [x] (S) Instance references - actions verify an instance's ID against its asset and transform, since freed IDs are
  reused
- [x] (S) SetPropertiesAction - type- and key-checked property edits, up to 256 instances in one request
- [x] (S) AddInstancesAction - up to 256 instances with their properties in one request, placed in order and skipped
  where they don't fit, ready for build share codes and loading saves
- [x] (M) SessionManager v2 - `Peer` objects (address, ping), `Config` / server info, `PeerRegistered(Peer)` signals
- (WIP) (S) Peer UI - ping column and host kick / IP ban context menu in the player list done (reason box TODO); server
  info panel next
- [x] (S) DTLS - ENet traffic is encrypted with the host's self-signed certificate (created once, kept in `user://`);
  clients don't verify it yet, so it stops eavesdroppers, not a man in the middle
- [ ] (S) Host certificate pinning - clients remember a host's certificate on first join and warn if it changes
- [x] (S) Headless dedicated server - `--headless -- --port=N --password=X --max-clients=N --upnp` (or `--join=HOST:P`)
- [x] (M) Server-only builds - a `-server` ZIP for `x86_64`, macOS, and JIT: Godot's dedicated-server export without
  the UI, tools, Lua console, or their packages
- [x] (S) UPnP port forwarding - opt-out host checkbox (remembered), leased + renewed off the main thread, join code
  shown under the player list
- (WIP) (M) Character replication - position / yaw and the flashlight (`F`, off by default) at 20 Hz, server-relayed,
  buffered and interpolated 100 ms behind on the sender's timeline, like creations (no animation state yet)
- [x] (S) Character reset - hold H for 1 s, or `tp_char()` / `tp_char(x, y, z)` / `tp_char(player)` in Lua
- [x] (L) Instance replication - placements, deletions, and property edits sync as validated actions, with the host as
  the authority and late joiners restored from snapshots
- (WIP) (M) Plot ownership / edit permissions over the wire - SetPlotAction + occupant/owner checks done
- [x] (S) Text chat - Text Chat widget (opens in multiplayer, `/` to type, Roblox-style nametag colors, join / leave
  notices, unread count in the drawer), chat action with the host's profanity filter (masks with `#`, or
  `<Redacted>` if nothing else remains), late-join history snapshot, optional per-session file logs, and Lua
  functions
- [x] (S) Profanity filter - host-chosen (remembered), masks chat profanity and replaces inappropriate display names
- [ ] (M) Chat bubbles over players
- [ ] (S) Quota options - a host or single-player choice to raise (say, double) or lift the asset and plot instance
  limits for bigger creations, off by default, as big ones can slow everyone down
- [x] (S) Idle and disconnect timeouts - a host option to kick players idle for a while, and a configurable timeout
  for dropped connections (ENet's peer timeout, pinned by default), so a stuttering client isn't dropped too soon or
  too late; the player list shows packet loss and dims idle players. The host menu's fields for them wait on its
  layout
- [ ] (L) Survive a lost host - when the connection drops, offer to keep playing locally: the session becomes a
  single-player one with the local copy of the world (every plot's instances are already mirrored), instead of
  returning to the menu and losing unsaved creations. `SessionManager` would need to swap transports without tearing
  down the world, which today ends with the session. The smaller first step is done: the local plot is autosaved
  whenever a session ends
- [ ] (S) Shared time of day - the host's sky time, broadcast now and then (a day of about 30 minutes, like
  Minecraft's), so everyone sees the same sky; a player can still override their own with `set_sky_time`, as it's
  only rendering
- [ ] (M) Plot join consent - joining a plot that has an owner asks them "Let <name> join your plot?" (Accept / Deny);
  no answer within 10 s denies it, and the host joins any plot without asking. A host-validated request / answer
  pair (one pending request per player, dropped when either leaves or the plot's owner changes), plus the prompt's
  layout
- [ ] (M) Plot Manager (replaces the Plot Selector) - join requests through the consent prompt above, and kicking
  occupants (owner or host; `KickOccupantAction` and `kick_occupant` done)

## Live physics

Spawned plots become live creations: welded assemblies simulated by one peer and streamed to everyone else.
[**LIVE-CREATIONS.md**](./LIVE-CREATIONS.md) explains how it works and holds the design for what comes next.

- [x] (M) Prerequisites - physics layers, a game-wide `Epsilon` (1/2048 m), multi-collider assets, the abut test, and
  weld groups (0.52.0)
- [x] (L) Single-player spawning - assemblies, pieces, mass, and a kill height (0.52.0); spawning moves the local
  character out of the creation, and characters press their weight on what they stand on
- [x] (L) Multiplayer with the host simulating - bit-packed state, proxies, epochs, keepalives, and late joins (0.53.0)
- [x] (L) Owner authority - plot owners simulate, with host-decided hand-offs, overrides, timeouts, relay limits, and
  proxies replayed 100 ms behind (0.54.0)
- [x] (S) Poor-connection simulator - `set_net_sim(latency_ms, jitter_ms, loss)` delays and drops incoming live state
- [x] (M) Creation arbitration - creations with different simulators that come close (the host's sphere tests at 1.5
  times their bounds) share one simulator, their largest's, until they've been apart for 2 s (0.55.0)
- [x] (M) Asset pieces and authored joints - `AssetPiece` children move on their own, linked by Godot joints authored in
  the asset's scene (the first: Suspension, with its coil)
- [x] (S) Suspension length constraints and units - its length properties use in-game units, the same as ConstructTool's
  snapping (one grid unit, 0.5 m), not meters (`AssetHandle.GetLengthProperty`):
    - [x] Target length (`targetLength`) - valid from the current minimum length to 8 (4 m), end to end
    - [x] Maximum length (`maxLength`) - valid from the current minimum length to 8, end to end, with `0` meaning
      uncapped
    - [x] Minimum length (`minLength`) - how short it may squash, up to 2, end to end, with `0` meaning as close as the
      plates may come
- [x] (S) Jointed assemblies collide - Godot's `exclude_nodes_from_collision` (on by default) excludes whole bodies, and
  an assembly is one body, so a Suspension's wheel side passed through its chassis side. Its plates never touch, so
  its `Spring` turns the flag off
- [ ] (M) Per-piece joint exclusion - a joint's own two pieces skip each other while everything else on their assemblies
  collides, for joints whose pieces touch as they move (a motor's head on its base). Godot only excludes whole
  bodies; options are a hairline clearance between the pieces (no contact, so no scraping; untested) or per-shape
  filtering (Jolt validates contacts with sub-shape IDs, which Godot doesn't expose). A prototype favors the
  clearance for motors (see [**driven joints**](./LIVE-CREATIONS.md#driven-joints))
- [x] (S) Terrain collision everywhere - Terrain3D builds its whole collision up front, so bodies far from the local
  character (another peer's creation, or a dedicated host's) stay on the ground
- (WIP) (L) Live asset logic - `AssetComponent` nodes under an asset's `AssetHandle` (unique behaviors may subclass
  `AssetHandle`) initialize once their whole creation exists, and tick in one batch on the creation's simulator;
  `Paintable`, the `MaterialBank`, pistons, and the `Airfoil` are done. Next: thrusters
- (WIP) (L) Drivable creations - simulation ticks, the Motor, seats, input from a plot's controller, key pickers in the
  Property Editor, the Servo, the Free Hinge, and the Piston are done, so steered cars drive. Next: a build guide
- [x] (S) Seated input - a seated player's flashlight replicates, and game keys (`Q` / `E` camera yaw, `F`, `H`) stop
  firing when the creation they control binds them
- [x] (M) Bandwidth - the host shares a budget per peer among the creations streaming to it, nearest first, thinning out
  far ones only when they don't all fit
- [x] (M) Forces - each assembly's motion read once per tick, and forces summed in C# and applied once per tick, with
  the Hover Thruster, which pushes off what its ray hits (see
  [**aerodynamics and other forces**](./LIVE-CREATIONS.md#10-aerodynamics-and-other-forces)). Next: the Thruster
- (WIP) (M) Airfoils and propellers - lift and drag from the airflow over a plate or wing: the `Airfoil` and the Wing
  Panel are done. Next: propellers, as spun airfoils or a cheaper thrust from their hinge's spin
- [ ] (M) Water and buoyancy - the ocean's surface (sea level, about -2 m, where the ocean shader draws it) becomes
  water. What's below it is pushed up by the weight of the water it displaces, so creations float or sink by their
  materials' densities (lighter than water floats, with ballast and helium assets to follow), lean and right themselves
  as their hulls tip, and slow down in the water. Each assembly gets sample points spread through its colliders at
  spawn, each carrying its share of the volume; each tick, on the simulator alone, the points under the surface add
  their share of the lift and of a drag at their own positions through the force accumulator, so only what's in the
  water costs anything. The plane is read from the ocean material's sea level, so the physics and the picture can't
  disagree; waves stay visual until matching them in C# is worth it. Swimming or wading characters, splashes, and
  underwater fog are separate items
- [ ] (M) Fly mode - Vlad's idea: a toggle that lets the character fly freely, through the world and creations alike,
  with `Q` / `E` for down and up, so building high up or inside something needs no scaffolding or `tp_char()`. It moves
  the character itself, not a detached camera, so everyone sees where the builder is, and it already replicates as any
  movement does. In multiplayer:
    - Characters are kinematic, so one flying into someone's live creation with its collisions on would shove or fling
      it. With them off, on its own machine and on every peer simulating a creation (each has its copy of the
      character), a flying character disturbs nothing, by accident or on purpose, and passing through geometry needs
      them off anyway
    - Flying gets a player anywhere, including inside others' creations. That's no more than `tp_char()` allows today,
      but easier to do by accident or as a nuisance, so the host may want to turn it off for the session
    - Open: where a character goes that stops flying inside something (pushed out, or kept flying until it's clear),
      whether seats and touch triggers ignore flying characters, how others can tell that a character is flying, and
      the toggle's key, since `Q` / `E` turn the camera today
- [ ] (M) Characters riding moving creations (platform velocity)
- [ ] (M) Toy-like mass - creations weigh far more than in Plane Crazy and similar games (a hover thruster struggles
  with a few cubes), so densities, forces, and the character's push may be rebalanced together toward a lighter,
  more toy-like feel, before many saves depend on today's
- [ ] (S) Free Prismatic - to the Suspension what the Free Hinge is to the Motor: a linear joint without a spring,
  with a maximum length (the owner models it)
- [ ] (S) Hover Thruster glow - its nozzles tint with its power (blue, white, yellow, orange, red), which is already
  an asset state, so every peer sees it
- [ ] (S) Wide detection - a Hover Thruster option to sense with a shape cast as wide as its face instead of one ray
- [ ] (M) More assets - rope, conveyors, control surfaces, ballast and helium, a magnet (poles that attract and repel,
  maybe metal materials), lights, a gyro, text blocks, and later a camera
- [ ] (M) Light blocks - a point light and a spot light (headlights) with color, brightness, range, and cone
  properties, and a key that toggles them as an asset state, so every peer sees it. Performance first, for older
  laptops as much as fast desktops: the Mobile renderer caps the lights that reach each mesh and renders every
  shadowed light into its shadow atlas, so shadows start off, lights fade out with distance, and a budget (per plot,
  capped by the host) and a quality setting (honored by `perf_mod()`) bound the cost; measure before choosing limits
- [ ] (M) Offsetter - two sides held at a fixed offset, by default retracted half a cube like Plane Crazy's Motor Lock
  (so what's built flush stops touching), with properties for any linear and angular offset. Design:
    - It's a jointed asset like the Suspension: each side is a piece that welds to its own neighbors, so welding
      (unchanged, no special stage) leaves the two sides in different assemblies
    - Once the assemblies exist and before anything simulates (`OnInitialized`), the child side's assembly, with all
      that welds to it, is moved by the offset relative to the base side, then a joint with every axis locked holds
      them there; it never breaks, so it acts as a weld that moved its side first
    - Moving before the first tick avoids the snap a joint pulling to its target would give; each peer applies the
      same offset to the same assemblies, so nothing extra replicates
    - A loop (the sides also weld through other pieces) leaves one assembly to move against itself: the offset is
      skipped with a warning, as a rigid loop can't be offset
- [ ] (M) Joint and force visualization - a debug view of a live creation: its joints (axes, limits, and the two sides
  each links), its welded assemblies (each tinted its own color), and the forces on them (thrust, lift and drag,
  gravity) as arrows, toggled from Lua. `set_draw_mode()` already switches Godot's viewport modes, so this could be
  further modes of it, or its own function where several views should show at once. What Godot offers:
    - Joint gizmos are editor-only code, so nothing draws a joint in a running game; their shapes (an axis, an arc for
      the limits, a line to each body) are worth copying
    - `SceneTree.DebugCollisionsHint` draws every collision shape, and does nothing in release exports
    - Jolt's own debug renderer isn't reachable through Godot
    - So the lines would be ours: one mesh rebuilt per frame while shown, from the joints and assemblies a
      `LiveCreation` already knows and the forces that pass through `Assembly.AddForce`, costing nothing while hidden.
      Forces exist only on the creation's simulator, so other peers would see joints and assemblies alone
- [ ] (S) Center of mass indicator - an option that marks the local plot's creation's center of mass (and maybe each
  assembly's), for balancing planes; the spawn log already reports it, and while built it's the sum of the instances'
  masses at their positions, so it can update as pieces are placed
- [x] (M) Anchors - an asset that freezes its assembly while it holds it, switched by a key
- [ ] (M) Flip button - lets a seated simulator right the assembly their seat is on, beside the Spawn / Despawn button
- [ ] (S) Seat proximity prompt - a Seat option, off by default, to sit only by holding a key (or pressing an on-screen
  prompt) within reach of the seat, like Roblox's ProximityPrompt, rather than on touching it, so brushing past or
  building near a seat doesn't seat anyone; the host still validates the seating, and the prompt's layout waits for
  the owner

Known hard parts:

- Collisions between creations with different simulators: arbitration hands close ones to one simulator, but fast ones
  may meet before the hand-off arrives (one-sided pushes until then)
- Joint stability across large mass ratios
- Characters standing on someone else's moving creation

## Gameplay / content

- (WIP) (M) Plot spawn / despawn - `SetPlotSpawnedAction`, the floating Spawn / Despawn button (owner only), and
  `set_plot_spawned` done; an emptied plot despawns. Next: live asset logic (see [**Live physics**](#live-physics))
- [ ] (M) Player models - replace the placeholder crystal, with animation state to replicate
- [ ] (M) Tutorial - building a basic car, plane, and engine, that controls need a seat, and who gets the input (the
  longest-seated rider of a seat with controls)
- [ ] (S) Ratcheting camera - the camera doesn't pop in past an obstruction behind it (a pole, a pillar): it stays
  behind it until zoomed in, and zooming back out stops at it, so players place the camera instead of the camera
  jumping
- [ ] (M) Spawn location selection - the plot's owner picks where its creation spawns (on its plot, as today, or at one
  of the map's spawn locations: a runway, the water, a test track), from a flyout at the right of the Spawn / Despawn
  button, marked with a location pin. That button is the owner's alone already, and the choice covers everyone on the
  plot. What it takes:
    - Spawn locations are named markers in the map's scene, each with room for a plot's bounds, so a map brings its own
    - `SetPlotSpawnedAction` carries the chosen one, and the host validates it (it exists, and nothing is in the way),
      so every peer builds the creation in the same place
    - Creations spawn in place today, so the move applies to the assemblies before the first tick, and whoever stands
      on the plot has to come along or be able to reach their seats
- [ ] (M) Plots of other sizes and shapes - Core's plots have no geometry, so a size is the scene's: a plot's boundary
  and grid come from its node, and placement checks a box. Rectangles of any size fit as they are (a `Size` per plot
  node, used by the grid shader, the outlines, and `PlotPlacement`); irregular shapes would need the boundary as a
  set of boxes and the same SAT checks the instances use
- [x] (M) A holdover map - Terrain3D's demo, ported as `map.tscn` (its terrain, grass, rocks, and a crystal-lit tunnel,
  under Sky3D and the ocean) in place of the flat test terrain; the plots sit on its central meadow
- [ ] (S) Underwater camera - fog, tint, and muffled sound while the camera is below the sea, faded in by a map script
  beside `tunnel_lighting.gd`, which does the same for the tunnel's light
- [ ] (M) A lighter ocean for modest GPUs - the frame rate halves on an entry-level Mac when the ocean fills the screen.
  Measure there first: the see-through water (its screen and depth reads, which also make it transparent) against the
  waves' normals, and against rendering the 3D view below full resolution and upscaling it, which helps everywhere.
  Whatever wins becomes a quality setting between full and `perf_mod()`, picked by measured frame rate rather than by
  GPU name, and never overriding the player's own choice
- [ ] (L) A real map, built with Unibuilder
- [ ] (L) Map selection in single-player - choosing the map when starting a single-player session, so players with
  modest hardware can pick a smaller, lighter one than the main map. Single-player only: in multiplayer, every client
  would also have to load the host's map before it syncs, and server exports are trimmed around the one map. The menu is
  the small part, as much assumes a single map:
    - `world.tscn` instances `map.tscn` beside the sky, the plots, and the plots' base, and `WorldManager` always loads
      it. The session would name its map instead, and what depends on the map (where the plots and players go, the
      plots' base, the sea level) would move into the map's scene
    - The world, the players, and the Lua console reach the terrain and grass by fixed paths, which a map without
      Terrain3D wouldn't have, so those become optional, or something each map's root offers
    - Creations are saved relative to their plot, so they should carry over between maps as they are
- [ ] (L) Speaker asset (and/or a music player widget) - plays audio to nearby players. Open problems: moderating
  inappropriate audio, replicating playback, and storing / fetching the audio in the first place

## UI / UX framework

Avalonia + Estragonia. MVVM, NavigatorService, ViewLocatorService in place.

- [x] (S) Split DocFileView / WebBrowserView - base views/VMs moved to Views/Common + ViewModels/Common, no
  NavigatorService dependency; MenuDocFileView / MenuWebBrowserView wrappers add the Back button for menu use
- (WIP) (L) Widget system - scoped `WidgetManagerService`, one widget per view model, draggable / resizable /
  maximizable frames with fades, a collapsible widget drawer with badges; Plot Selector, Asset Selector, Property
  Editor, Paint Palette, Web Browser, Lua Editor, Log Output, and Text Chat are widgets. Next: settings, docs, and
  persisted layouts (an option in the widget drawer to keep widgets' places and sizes across sessions and launches)
- [ ] (M) System terminal and docs as widgets - in place of their own window and menu page, which needs a widget
  desktop outside sessions too (widgets only live in the game view today) and a slimmer docs tab bar. Avalonia
  windows already fall back to being drawn inside the main one where native windows aren't possible (Wayland, the
  editor's game view)
- [ ] (S) Recent assets - an Asset Selector tab of the assets placed or selected lately, kept for the session only
- [ ] (S) Clear before loading - when the Saves UI loads a creation, an option to clear the plot first (and maybe
  save what was there), as loading today adds to whatever is placed
- [x] (S) Plot-wide buttons without the shift - Clear All and Paint All rise over the widget desktop like the ToolBar,
  from an overlay sharing its column widths, so showing one moves no widget
- [ ] (S) Frosted widgets - a translucent, blurred backdrop for widgets, if it reads better over the world. Avalonia's
  acrylic needs a transparent native window, which Estragonia's isn't, so the blur would be Godot's: a backdrop
  shader sampling the 3D frame under each widget, at a GPU cost to measure first
- [ ] (M) Data between widgets - a widget opened by another with a payload (e.g., a Creation Info widget for the plot
  picked in the Plot Selector): `WidgetManagerService.Open` taking an argument the new view model receives, keyed by
  its type, rather than a shared service every widget polls. Menu pages already get theirs this way, as constructor
  arguments through `NavigatorService.GoTo`; a widget that's already open still needs a way to receive a new one
- [ ] (M) Minimize for cacheable widgets - a widget whose descriptor opts in gets a Minimize button beside Maximize
  and Close. Minimizing hides it but keeps its view model and view alive, so reopening it (from the drawer, a tool, or
  a key) brings it back as it was, without a rebuild; Close still disposes it, so widgets stay fresh by default. The
  Web Browser would keep its pages (and, like a minimized window, keep playing), and heavier widgets such as the Paint
  Palette would skip the hitch of building again on every tool switch. Open: how the drawer marks a minimized widget,
  and whether its view stays in the visual tree, hidden, or detaches
- [x] (S) Tray icon menu - Avalonia's `TrayIcon`, which supports KDE and other Linux desktops where Godot's doesn't:
  show the window, open the system terminal or the user data folder, see which process it belongs to, and quit
- [x] (M) Developer console - Lua functions for sessions (`start_sp`, `host_mp`, `join_mp`, and `host_server` for a
  local headless server to join), the tools and their history, creations, plots, and moderation; `help()` with
  descriptions, readable tables in `print` and results, and `user://scripts/` for `run_script` and `require`
- [ ] (M) Lua Editor completion - AvaloniaEdit's `CompletionWindow` fed by the console's `Functions` (names and help
  text as signatures), Lua keywords, and globals; layout waits for the owner. C# completion would come with the Code
  Editor (below), from Roslyn's own completion service
- [ ] (S) Lua Editor command history - Vlad's idea: "Also about the console: it would be neat to have the feature for
  quickly going back through last sent commands with the up arrow key, for example." The catch is that the Lua Editor
  is a multiline script editor, where up and down already move the caret, as Vlad noted too: "Well, maybe Ctrl + up/down
  arrows, because what if someone typed more than one line and they wanted to simply go up/down? We have to think it
  through." Open: the keys (`Ctrl+Up` / `Ctrl+Down`, or plain arrows only on the first and last lines, as some REPLs
  do), what happens to an unsent draft while browsing, whether a whole script is one entry, and whether the history
  outlives the session
- [ ] (M) Settings menu (hosted in a window)
- [ ] (M) In-game HUD pass
    - [ ] (M) Instruments - while the local player controls a creation, a cluster of gauges: speed (in the units the
      stats overlay shows), altitude above sea level and above the ground, vertical speed, G-force, and heading, with
      room for the creation's own readouts later (motor RPM, throttle). Sampled a few times a second from the seat's
      assembly, whose state every peer has (proxies replay it), and smoothed, as G-force differentiates velocity; the
      height above ground is one ray down. A HUD element rather than a widget, as it appears and goes with the seat;
      the backend comes first, and the layout waits for the owner
- [ ] (S) Calculator widget - a plain one, for gear ratios and dimensions while building
- [ ] (M) Task manager widget - CPU and GPU use, memory (DRAM and VRAM), and the running processes with what each uses,
  in the spirit of the system terminal and the Web Browser: not every widget has to serve the building, and odd ones are
  features too. Process lists and counters differ per OS (GPU ones most of all, per vendor too), so what a platform
  can't tell is left out. Sampled only while the widget is open
- [ ] (M) US emergency alerts widget - the Emergency Alert System's alerts for the player's area, as Baja Builders had.
  The National Weather Service's public API lists current and recent alerts by state, zone, or point, without a key;
  alerts from other agencies come through FEMA's IPAWS archive. Offered only where the system's region is the US, and
  the player enters their state or county rather than being located by their IP address, which stays private
- [ ] (S) Main menu personality - community links (e.g., Discord) and randomized flavor text
- [x] (S) Web browser on WPE WebKit 2.54+ - Avalonia's WPE adapter drives the WPEPlatform API since WebView 12.1.2,
  which the browser accepts alongside the legacy API. It renders on Linux only (other engines need native windows
  Estragonia doesn't have)

## Housekeeping / infra

- [x] (S) Saving/ - binary + JSON serializers, Zstd/Brotli compression, AES-256-GCM encryption, SHA-256 integrity
- [x] (S) Tests/ project (xUnit v3, MTP) - Occupants ownership, Instances IDs (HoleyArray), CoreVariant, save-pipeline
  roundtrips, HostEndPoint parsing, OBB/grid math, welds, placement, chat text, the profanity filter,
  NavigatorService, Lua value formatting
- [x] (S) Sessions/Impl gdignored; Sentinels dependency removed
- [x] (S) NsDepCop - namespace dependency rules between subsystems, enforced as build warnings
- [x] (S) Dedicated 3D physics layers - World, Character, Static Instances, Dynamic Instances, and Query Only
- [ ] (M) Project folder reorg - Scripts/ has many single-file folders, while others fill up (Ui/Impl/Controls,
  Scripts/Plots/Impl, Scripts/Creations/Impl, Ui/Impl/Views/Game); regroup them by what they do, in Rider, so
  namespaces and the scenes' script paths follow
- [x] (S) Save serialization improvements
    - [x] Leave null-valued properties (e.g., `Properties: null`) out of the JSON format, for slightly smaller files
    - [x] The JSON stays indented, as the readable format beside the compact binary one, with each vector on one line
      (2,000 instances: 453 KB to 277 KB)
    - [x] Magic values: the envelope's `ENSV` stays, but a save without compression, encryption, or a checksum is its
      bare payload, so a plain JSON save is a JSON file and a plain binary one starts with its own `ENSB`
- [ ] (S) Euler rotations in saves? - degrees would read and hand-edit better in the JSON format than quaternions, but
  quaternions stay exact and unambiguous for any orientation, need no axis order, and cost little (rotations repeat,
  so compression takes most of their size). Worth it, if at all, as the JSON format's form only (a fixed axis order,
  values rounded to the rotation steps), with the binary format and the game keeping quaternions
- [ ] (M) Save migrations - each save records the game version that wrote it, beside its content `Version`, and loading
  passes older saves through a translation layer, one step per change, so renamed or re-meant properties (the Piston's
  `targetLength` becoming `maxLength`, measured from fully in), moved origins (the Seat's) or faces (the Hover
  Thruster's, grown about its middle), and retired assets carry over instead of being dropped or misplaced. The layer
  works on `CreationSaveData`, which is apart from Core and the same whatever the file's format. Breaking changes are
  fine while saves are few and the game is an alpha; this comes before that stops
- [ ] (S) Feature flags - a `user://` JSON file (e.g., `{ "features": { "widgetCaching": true, "discordRpc": false } }`)
  read once at startup, for switches that need a restart: optional autoloads (an `AutoloadAttribute` flag name the
  loader checks), experiments, and workarounds, like Roblox's FFlags. Unknown names are logged, not fatal
- [ ] (M) Log source locations - each log line names where it came from, as Roblox's output does
  (`[Main.LoadAutoloads]`, maybe with the line). Resolved at compile time: capturing a stack trace per event costs too
  much, loses inlined frames, names lambdas and async methods by their generated names, and has no line numbers in
  NativeAOT builds. Either an interceptor source generator beside AutoloadGenerator redirects each Serilog call to one
  that adds the enclosing type, member, and line as properties, with no call site changing, or caller-info attributes
  reach them through a wrapper at every call site (`Log.Here().Debug(...)`). Both name a lambda's or local function's
  enclosing member, and an async method by its own name. Files would carry it as a property; the Log Output could show
  it on hover, so lines stay short
- [ ] (S) I/O resilience audit - corrupt or failing files and network I/O never take the game down
- [ ] (S) Audit global using static (Globals / Constants / GContext / Sentinels) - keep only what must be global
- [x] (S) Fold bin.yml's repeated steps (checkout, Godot version, build ID, .NET and Godot setup, smoke tests) into YAML
  anchors, which GitHub Actions accepts (shared steps run in bash on Windows too)
- [x] (S) Session smoke test - CI hosts a session and joins it headless, from source on every push and with the
  packages it builds, failing on any logged error

## Later / big

- [ ] (M) Save envelope - optional plaintext metadata block (name, thumbnail, timestamps, instance count) so a browser
  can list encrypted saves (deferred)
- [ ] (L) Comprehensive Saves UI - browser, thumbnails, autosave ring buffer, per-save password prompt, soft delete
  (deferred)
- [ ] (L) Code Editor with C# (JIT builds only) - the Lua Editor becomes a Code Editor with Lua and C# modes. C#
  snippets compile with Roslyn scripting (`Microsoft.CodeAnalysis.CSharp.Scripting`) and run on the main thread with
  the whole game in reach, so nothing needs a binding first. Caveats:
    - NativeAOT releases can't run it: there's no JIT and no loading assemblies at runtime, and trimming drops what only
      a snippet would use. It fits editor runs, debug exports, and the `-jit` builds (untrimmed), with Roslyn (about 10
      MiB) referenced only without `NATIVE_AOT` and the mode hidden where `BuildInfo.IsNativeAot`
    - Every snippet is a new assembly, so they need a collectible `AssemblyLoadContext` that resolves the game's
      assemblies from the game's own context (`AssemblyLoadContext.GetLoadContext(typeof(Main).Assembly)`); otherwise
      each run leaks, type identities split, and a snippet pinning the game assembly blocks the editor's assembly
      reloads (the godot#78513 failure mode)
    - Snippets can use the game's types but not declare Godot script classes (no source generators or script
      registration at runtime), compile against the loaded assemblies' files, and must keep Godot calls on the main
      thread
    - The first compile takes a second or two (warm Roslyn up off the main thread), later ones tens to hundreds of
      milliseconds
    - Full access cuts both ways: a snippet can corrupt state or crash the game. Lua's `io` and `os` are unrestricted
      already, so the trust model is the same: it's your own console
- [ ] (M) GDScript mode for the Code Editor - Godot compiles GDScript at runtime (a `GDScript` with its `source_code`
  set, `reload()`, then a method called on an instance), which, unlike C#, needs no JIT, so it would work in every
  build, releases included (to verify in an export first). A snippet reaches the whole engine API (the scene tree,
  nodes, servers) and the game's C# nodes through what Godot sees of them (their methods, properties, and signals), but
  not plain C# types (Core, services) without a binding. It runs on the main thread, its errors come back through the
  engine log, and it shares Lua's and C#'s trust model
- [ ] (L) Logic - components that plug into assets like motors (buttons, levers, AND / OR / NAND gates, arithmetic),
  so signals drive creations at variable speeds (Mechanica and Benchwork on Roblox), a large expansion of the game
- [ ] (L) In-world screens (low priority) - Avalonia UI rendered onto 3D meshes, e.g., a "monitor" asset showing the
  console, Lua editor, chat, or system terminal, for whole in-game workstations (with speakers). Feasible: Estragonia
  already runs several top levels at once, sharing one compositor, render tick, and Skia context (Ensemble's native
  windows are such top levels), so a second `AvaloniaControl` in a `SubViewport`, whose texture a mesh's material
  shows, needs no change there. The work is Ensemble's: a screen node in `Scripts` for assets, with a `Ui` service
  attaching the control (only `Ui` may touch Avalonia); a 3D input bridge (a raycast to a pixel,
  `SubViewport.PushInput`, keys to the focused screen, hover exit, and dropping focus when a press misses);
  `DispatcherService.UiProcess` raised by any top level; screens torn down with the real UI; and an unshaded material,
  checked for color. Estragonia would gain idling (Avalonia's `StopRendering` while hidden) and a way to opt out of
  the root window's file drops. A new top level shows nothing for its first few frames, which is the timing to mind.
  Spike first: a quad showing a button
