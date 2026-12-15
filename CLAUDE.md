# Ensemble

A multiplayer, collaborative sandbox builder: players build creations on plots, spawn them into live physics, and play
together. Godot 4.8 + C# 15 / .NET 11, with an Avalonia 12 UI hosted in Godot through a vendored fork of Estragonia.
It's the spiritual successor to the owner's Roblox game Baja Builders (BB), and inherits its ideas: grid placement with
SAT overlap checks, plot ownership with co-op occupants, host authority, and widget-based UI.

Solo project by elio ("Noodle", they/them). They review every diff, design new UI layouts themselves, and decide on big
features through collaborative planning first.

## The Vision

**Good enough, and uniform.** Not perfection (it stalls), not accretion (it reads like 13 people took turns). The
codebase should read as if one careful author wrote all of it: the same idioms, the same density, the same decisions
everywhere. When adding to it, match what's there; when something's off, fix it everywhere, not just where you are.

- **The ideal design over the patch.** If a fix needs special cases, question the model first. Restructure when the
  model is wrong; don't speculate or abstract ahead of need.
- **Simple for asset authors.** Like BB: an asset is a model, a few parts, and authored Godot joints, not code.
- **Performance is a feature.** Measure render and physics changes; deliberate trade-offs (per-vertex shading) are not
  bugs.
- **Purity over ceremony.** Sparse comments, few but meaningful tests, no defensive boilerplate.

## Architecture

Layers, low to high, enforced by NsDepCop (`config.nsdepcop`):

- **Foundation:** `Common`, `Saving`, `Autoloading`, plus `Core`, the pure C# domain project.
- **`GdCore`** (Godot wrappers around Core) and **`Sessions`** (game-agnostic networking), independent of each other.
  One exception, by the owner's choice: GdCore gives Core the game's clock, `GTimeProvider` from Globals.
- **`Replication`** (network actions and snapshots) and **`Scripts`** (Godot node managers and handles). Scripts never
  uses Replication.
- **Asset scripts** (`EnsembleRoot.BuildAssets`, beside their scenes in `build_assets/`) build on Scripts and below;
  nothing depends on a concrete asset.
- **`Tooling`**, then **`Globals`**, **`Execution`** (the Lua console), and `Main.cs`, which loads autoloads through
  their registry, so it needs no layer above Sessions; the foundation, GdCore, and Sessions never use it.
- **`Ui`** (Avalonia), the only layer that may touch Avalonia or Estragonia.

Rules that carry the design:

- **Core is absolute.** Simple data and operations only: no geometry, placement, or tool concepts, ever. Its public API
  doesn't change without the owner's approval. Geometry lives in Scripts (managers, `AssetHandle`, placement).
- **The host is the authority.** Every world change is a validated `INetworkAction`; never trust IDs from payloads. The
  host is never restricted except to protect game integrity.
- **Networking has four channels:** actions, streams, asset states, and host broadcasts (see
  [TECHNICAL.md](.github/docs/TECHNICAL.md#channels)). Every `AnyPeer` RPC checks its sender, then its shape, then its
  rate, before it acts or relays.
- **Godot sees only what it must.** Only a Godot class's main file is Godot-visible; partials and plain C# types go in a
  `.gdignore`d `Impl/` folder beside it. `Impl` never appears in a namespace: partials keep their class's, and plain
  types take their folder's (`Scripts/Plots/Impl/Placement/` is `EnsembleRoot.Scripts.Plots.Placement`).
- **One source of truth.** Paths and shared values live in `Common/Constants.cs`; a name has one owner (e.g.,
  `CommandLineSession` owns its flag names); identifiers inside strings use `nameof`.
- **Godot types at Godot boundaries.** GDScript-facing APIs use Godot types; internals use C# collections and .NET math
  (`MathF`, `float.Lerp`) over `Mathf` where equivalent.

## Code Style

The formatter of record is Rider's CleanupCode ("Built-in: Full Cleanup") with the repo's `.editorconfig`: tabs, 120
columns. Builds must have 0 warnings, and InspectCode should be clean on touched files.

- **Comments are rare.** A comment earns its place with a non-obvious *why*: an engine quirk, a threading or performance
  reason, a format or protocol invariant, a unit. Never restate the code or a name. XML docs only on major or ambiguous
  APIs. Single-sentence `//` comments have no trailing period. The owner's `// TODO:`s are backlog: keep them. Before
  adding one, ask what a reader would get wrong without it; if nothing, leave it out.
- **Components mind their own business.** A component's code and comments don't mention what calls it or shows it
  (buttons, scripts, views), unless that relationship is itself the point.
- **Tests are reserved for make-or-break behavior:** file formats and round trips, determinism, tricky math, parsing,
  and fixed regressions. Not for trivia, and not padded.
- **Terse and canonical.** Expression bodies, one-line private helpers, pattern matching, object initializers; the
  idiomatic, least-surprising form; clean literal values. No informal abbreviations in names (the Lua API's short names
  are the exception); "ID" in prose, `Id` in identifiers.
- **Statement grouping.** Blank lines separate logical groups; related statements clump. A statement wrapped over
  several lines ends its group (`Stop()` and its wrapped log are one clump), and a comment starts one. Each
  sync-and-subscribe pair (`OnX(current); X += OnX;`) is its own group; unsubscribe in `OnDispose` / `_ExitTree`,
  mirroring setup.
- **Literals.** `float` as `1f` / `0.5f`, `double` as `1d` / `0.5`; explicit forms in declarations. Prefer base-2
  fractions where they explain themselves (`3 / 16d`); hoist config-like values to named constants.
- **ASCII only** (code points 0 to 127), everywhere; anything beyond only through escapes (`\u00b2` in code, `&deg;` in
  Markdown). `-` for dashes in prose.
- **Suppressions:** a rule firing once gets a local `// ReSharper disable once X`; several times, one sorted file-level
  block after the usings. Prefer fixing over suppressing.
- **Logging (Serilog):** message templates have no trailing period; exception and UI sentences do.
- **XAML:** one attribute per line from about three attributes on, in the house order (name, layout, content, events,
  tooltip, colors, alignment, size, margin, padding, fonts, visibility).

Deliberate oddities exist (e.g., `ConstructTool.RotateX` rotates around `Vector3.Up`); if something looks wrong but is
long-standing, ask before "fixing" it.

## Settled Conventions

Decided during the 2026-10 refinement campaign; they apply everywhere.

- **Competing forms:** count them codebase-wide and take the majority unless this file decides. Settled: a `foreach`
  whose body is one `if` has no braces; a wrapped condition opens with `if (` alone on its line; a one-statement
  constructor keeps its block body; locals are `var x = new List<T>();` (collection expressions are for fields,
  properties, and target-typed returns); enums declare `: byte` (interop mirrors keep their C type);
  rounding names its `MidpointRounding`; a measured duration is `Stopwatch.StartNew()`, with `Stop()` before it's logged
  (`Stopwatch.GetTimestamp()` is for instants kept in fields); removing from a dictionary while scanning it is in place,
  unless the loop raises events whose handlers may change it; a lone extension method takes `this`, and extension blocks
  are for properties or several members.
- **Design:** an abstraction with one implementation goes, as does a wrapper that only forwards to its owner. Unused
  isn't dead: keep members that complete an API (`IsOpen` beside `Open`, a `bool` saying whether a call acted). Parallel
  collections keyed by one ID become one collection of records; a helper duplicated across modules moves to
  `Common/Utils`, its callers keeping their own policies. A method that changes state through an existing setter reuses
  it.
- **Visibility:** private state is a field; plumbing an owner drives is `internal`; `public` is for asset scripts and
  GDScript.
- **Guards:** one per invariant, where the value is stored; drop guards an upstream invariant already guarantees, but
  keep every guard against a hostile peer. A fallback that hides a failure logs it. An action that passes `Validate`
  never throws in `Apply`. Parsers throw `InvalidDataException` for bad data.
- **Values:** a value a project setting owns is read from `ProjectSettings`; shared numbered resources (`PhysicsLayers`,
  `NetworkChannels`) live in `Constants`; asset length properties are in grid units (`Constants.GridToWorldScale`), read
  through `AssetHandle.GetLengthProperty`. Core enforces only that a property keeps its type; the game's value rules
  (finite doubles, `GdProperties.MaxStringLength`) are `GdProperties.Check`.
- **Time:** a `double` duration without a unit suffix is in seconds, and other units are named (`TimeoutMs`); a
  per-frame sampler has a `const double XInterval` and a `_sinceX` accumulator; timers and waits take a `TimeSpan` where
  the API has an overload, and `Task.Delay` passes `GTimeProvider`.
- **Godot:** lifecycle overrides live in the class's main file; `IsHost` means a peer hosts, `IsServer` that this
  machine does; native yes / no dialogs go through `Common/Interop/YesNoDialog`; relaunching passes
  `[.. OS.GetCmdlineArgs(), "--", .. userArgs]`, as Godot's own list drops the user args, and a restart's user args are
  `CommandLineSession.FormatCurrentSession()`, so it comes back to the current session rather than the launch's.
- **Logging and Lua:** a plot is `plot {PlotId}`, and `with ID {Id}` is only for registry lookups. A Lua function's
  documentation is its `Functions` entry, not an XML doc.
- **Ui:** Godot reaches view models through `DispatcherService`; `WeakReferenceMessenger` is only for the layers below
  Ui; DI registers `AsSelf`; AXAML imports with `using:`; designer sizes are never added for uniformity. Long tooltips
  break by hand at natural seams (`&#x0a;` / `\n`), into lines of about 50 to 70 characters (one sentence up to about
  80 stays whole), never by script.
- **Build:** the SDK's symbols (`DEBUG`, `GODOT_LINUXBSD` / `GODOT_MACOS` / `GODOT_WINDOWS`), custom ones only for
  `EXPORT`, `NATIVE_AOT`, and `DEDICATED_SERVER`; what a running build is comes from `BuildInfo`. XML files indent 2
  spaces with `"/>`; scripts use tabs and `#!/bin/sh`; CI names each tool by its full path.

## Working Agreements

- **Docs move with the code:** `.github/README.md` (the front page, for players), `.github/docs/GUIDE.md` (players and
  hosts in depth), `.github/docs/TECHNICAL.md` (developers), `.github/docs/ROADMAP.md` (plans). Markdown wraps at 120
  columns and links with `./` paths.
- **Docs describe, code specifies.** Docs explain behavior and design, never the code's exact values (rates, durations,
  sizes, limits): the code owns those, and a copy in prose only goes stale. Name a value only when the reader needs it
  to use the game (the README's controls) or it is the design itself. Existing over-specific passages get trimmed when
  touched, not added to. Plans never promise versions: future work is "Stage 1", "Stage 2", or "next"; versions belong
  only in history.
- **Verify, don't assume.** Build, run the tests, and when behavior changes, run the game (headless probes or a nested
  KWin session) and read the logs for errors, not just for the expected lines.
- **Commits:** local commits after a finished piece of work are welcome (`git commit -s`); pushing is always the
  owner's call. An AI-assisted commit ends with an `Assisted-by: Claude <model>` trailer, never `Co-authored-by` (GitHub
  lists co-authors as contributors). Renames and moves that ripple through code (namespaces, types, many files) are
  the owner's, in Rider; a few files that code doesn't name (e.g., a scene its folder is scanned for) can be moved with
  `git mv`, then reimported (`--headless --import`) so Godot's UID cache follows.
- **System changes:** least invasive first; explain anything needing `sudo`, its risks, and how to undo it.
- **New UI surfaces** wait for the owner's layout; build and verify the backend first.

## Commands

- Build: `dotnet build Ensemble.slnx`. NativeAOT release settings: `dotnet build EnsembleGame.csproj -c ExportRelease`.
- Test: `dotnet test --solution Ensemble.slnx` (xUnit v3 on Microsoft.Testing.Platform).
- Inspect and clean up: JetBrains' CLI tools (`jb inspectcode`, `jb cleanupcode`); run CleanupCode in a copy of the repo
  and apply its diff, never on Estragonia or Godot resource files. Leave addons out by default: they rarely change, so
  cleaning them spends time for nothing and risks corrupting them; clean an addon right after updating it. The CLI
  skips GDScript, which only the Rider IDE's Reformat Code formats.
