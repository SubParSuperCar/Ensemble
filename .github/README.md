# Ensemble

[![Latest Release](https://img.shields.io/github/v/release/SubParSuperCar/Ensemble?style=for-the-badge&label=Latest+Release&color=darkred)](https://github.com/SubParSuperCar/Ensemble/releases/latest)
[![Itch.io](https://img.shields.io/badge/itch.io-%23FF0B34.svg?style=for-the-badge&logo=Itch.io&color=darkred&logoColor=white)](https://subparsupercar.itch.io/ensemble)

[![Godot Engine](https://img.shields.io/badge/Godot-4.8-blue?logo=godot-engine)](https://godotengine.org/)
[![.NET](https://img.shields.io/badge/.NET-11-purple?logo=dotnet)](https://dotnet.microsoft.com/)
[![C#](https://custom-icon-badges.demolab.com/badge/C%23-%23239120.svg?logo=cshrp)](https://learn.microsoft.com/en-us/dotnet/csharp/)

A free, open-source, multiplayer sandbox building game: claim a plot, build a car out of blocks, motors, and
suspensions, then drive it, and crash it, with your friends. Made with Godot 4, C#, .NET, and Avalonia 12, it is created
and maintained by [**SubParSuperCar**](https://github.com/SubParSuperCar).

<img align="left" width="256" src="../assets/images/ensemble_icon.png" title="Ensemble's Icon (Made with Inkscape)" alt="Ensemble's Icon">

> *"Nothing is Arbitrary; Everything is Relative."*<br>
> <small>&mdash; *Ensemble's motto*</small>

<br clear="left"/>

> [!WARNING]
> **Ensemble** is in early development (alpha), so expect rough edges, missing features, and changes between versions;
> today's builds don't represent future 1.x releases. It's the direct successor to
> [Baja Builders](https://www.roblox.com/games/85484945236913) on Roblox, open-sourced early to welcome feedback,
> discussion, and contributions while it takes shape, and its code quality may be "sub-par" (pun intended) as it
> matures.

![Two Ensemble clients connected to a headless host, with widgets and a Bash terminal window open](https://github.com/user-attachments/assets/a317a9a8-99a5-4e05-b29c-49bc69074b48)

---

## What You Can Do

Everyone gets a plot, and everything you place on it is shared live with everyone else in the session. Build alone in
single-player, or host a session and invite your friends. If you played Baja Builders, you'll feel at home: the ideas
are the same, without Roblox's limits.

- **Build** with blocks, wedges, beams, posts, cylinders, cones, spheres, wheels, and more. Pieces snap neatly to the
  grid, as finely as you like, rotate on any axis, and never clip into one another.
- **Bring it to life** by spawning your plot: touching pieces weld together, each piece weighs what its material does,
  and the whole creation tips, falls, and rolls for real, in multiplayer too. Despawn it to keep building.
- **Drive and fly** what you build: bind motors, servos, pistons, and hover thrusters to keys, shape wings from wing
  panels that lift and drag in the airflow, and take a seat to take the wheel.
- **Crash** it: creations collide with the terrain, with characters, and with one another, whoever built them.
- **Paint** pieces any color, in materials from light carbon fiber to heavy tungsten and glowing neon, one at a time, in
  sweeps, or by the box, and pick up a piece's paint with the eyedropper.
- **Play together** over the internet or your local network. Hosting can forward its port automatically, so friends
  join with a single code. Sessions can have passwords and player limits, and run on dedicated servers.
- **Chat** with Roblox-style colored nametags, an optional profanity filter (hosts choose), and an optional mode that
  reads new messages aloud.
- **Explore** a world with terrain and a full day-night cycle that can follow your real clock.
- **Arrange your screen** with movable, resizable windows (called widgets), in light or dark themes that follow your
  system's accent color.
- **Tinker** with a built-in Lua console (which also saves and loads creations, for now), and even a web browser and a
  system terminal inside the game.

More moving parts (like rocket thrusters and propellers), a Saves menu, a Move tool, a real map, and more building
tools are on the way; see the [**roadmap**](./docs/ROADMAP.md).

---

## Getting Started

### Download

Get Ensemble from [**itch.io**](https://subparsupercar.itch.io/ensemble), where the [itch app](https://itch.io/app)
keeps it up to date, or from the [**latest release**](https://github.com/SubParSuperCar/Ensemble/releases/latest) on
GitHub. Unzip it and run `Ensemble.exe` (Windows), `Ensemble.x86_64` or `Ensemble.arm64` (Linux), or `Ensemble.app`
(macOS): there's nothing to install.

| Download           | For                                                                      |
|--------------------|--------------------------------------------------------------------------|
| The platform's ZIP | Playing: Windows and Linux on `x86_64` or `arm64`, and macOS (universal) |
| `-server`          | Hosting a dedicated server without playing                               |
| `-debug`           | The same game with symbol files, to read crash logs                      |
| `-jit`             | Testing and troubleshooting, not playing: it starts and runs slower      |

On startup, Ensemble asks GitHub for the latest release and offers each newer version once. If Discord is running, it
also shares your version and activity (e.g., "In the Main Menu" or "Playing Multi-Player") without names or addresses.

> [!IMPORTANT]
> macOS builds need one extra step before they'll open; see
> [**Bypassing Gatekeeper on macOS**](#bypassing-gatekeeper-on-macos).

### Playing Together

- **Host:** choose *Play &rarr; Multi-Player (Online) &rarr; Host (Server)*. Keep *Auto Forward Port (UPnP)* checked
  and share the join code from under the player list (`Tab`), or, on your own network, the address from
  `log_lan_ip4_addr()` in the console. Your firewall must let UDP traffic in on the port (`7777` by default).
- **Join:** choose *Play &rarr; Multi-Player (Online) &rarr; Join (Client)*, then enter the host's address and port, or
  their join code.

Everyone must run the same version. Dedicated servers, moderation, chat, and the console are covered in the
[**Player and Host Guide**](./docs/GUIDE.md).

---

## Controls

<details>
  <summary>Click to expand/collapse this section.</summary>

| Action                                | Binding                                                    |
|---------------------------------------|------------------------------------------------------------|
| Move / run / jump                     | `WASD` or `Up` `Down` / `Shift` / `Space`                  |
| Orbit / turn / zoom camera            | Right mouse / `Q` `E` or `Left` `Right` / wheel, `I` `O`   |
| Toggle place / delete / edit / paint  | `1` / `2` / `3` / `4`                                      |
| Place, delete, select, or paint       | Left mouse (drag to paint several)                         |
| Toggle selection (delete / edit tool) | `Shift` + left mouse                                       |
| Box-select (delete / edit tool)       | `Ctrl` + drag (`Shift` toggles, `Esc` cancels)             |
| Select all (delete / edit tool)       | `Ctrl+A`                                                   |
| Box-paint (paint tool)                | `Ctrl` + drag (`Esc` cancels)                              |
| Eyedropper on / off (paint tool)      | Tap `Ctrl`, then left mouse to pick up paint (`Esc` stops) |
| Copy / paste properties (edit tool)   | `C` or `Ctrl+C` / `V` or `Ctrl+V`                          |
| Undo / redo (tools)                   | `Ctrl+Z` / `Ctrl+X` or `Ctrl+Y`                            |
| Rotate placement (X / Y / Z)          | `R` / `T` / `Y`                                            |
| Reset character position              | Hold `H` for 1 second                                      |
| Toggle flashlight                     | `F`                                                        |
| Leave a seat                          | `Space`                                                    |
| Player list                           | `Tab`                                                      |
| Chat (with the widget open)           | `/` to type, `Enter` to send, `Esc` to stop typing         |
| Console / system terminal             | `` ` `` or `F9` / `F8`                                     |
| Hide or show the UI (photo mode)      | `F1`                                                       |
| Hide or show the stats overlay        | `F3`                                                       |
| Toggle fullscreen                     | `Alt+Enter` (or `Ctrl+Cmd+F` on macOS)                     |
| Back (menus)                          | `Backspace`                                                |
| Start (or restart) single-player game | `Esc` (outside multiplayer; restarting discards the build) |

While you control a creation, any key it binds drives it instead of doing what's above. The camera also zooms with `-`
`=`, `Page Down` `Page Up`, and a trackpad's two-finger scroll or pinch, and most actions have gamepad bindings. The
console's `help()` lists everything else it can do.

</details>

---

## System Requirements

| Platform | Architectures                  | Needs                                            |
|----------|--------------------------------|--------------------------------------------------|
| Windows  | `x86_64`, `arm64`              | Vulkan                                           |
| Linux    | `x86_64`, `arm64`              | Vulkan, glibc 2.35 or newer (e.g., Ubuntu 22.04) |
| macOS    | Universal (`x86_64` + `arm64`) | 14.0 (Sonoma) or newer                           |

The in-game web browser works on Linux only, through WPE WebKit: install it with your package manager, along with
GStreamer's good plugins, without which pages play no sound (`gst-plugins-good` on Arch, `gstreamer1.0-plugins-good`
on Debian and Ubuntu, `gstreamer1-plugins-good` on Fedora). On modest hardware, `perf_mod()` in the console trades
looks for frame rate. The [**guide**](./docs/GUIDE.md#builds-in-detail) covers the builds in detail.

### Bypassing Gatekeeper on macOS

<details>
  <summary>Click to expand/collapse this section.</summary>

> [!NOTE]
> Proper Apple code signing and notarization cost $99/year. Ensemble is free and open-source, so its macOS build is only
> **ad-hoc signed** &mdash; enough for the app to actually run, but not enough for Apple to vouch for it to Gatekeeper.
> This is expected, and isn't a sign that anything is wrong with the build.

Try these in order &mdash; which step you need depends on your macOS version:

1. **Right-click (or Control-click) `Ensemble.app` and choose "Open,"** then click **"Open"** again in the dialog that
   appears. This is usually all it takes.

2. If macOS instead says it **"cannot check it for malicious software"** and doesn't offer an Open button: go to
   **System Settings &rarr; Privacy & Security**, scroll down, and click **"Open Anyway"** next to the mention of
   Ensemble. (You may need to attempt step 1 first for this button to show up.) Confirm once more in the dialog that
   follows.

3. If macOS says `Ensemble.app` **"is damaged and can't be opened"** &mdash; a misleading message Gatekeeper shows for
   unsigned/ad-hoc/non-notarized apps; the download itself isn't actually corrupted &mdash; clear the quarantine flag
   yourself in Terminal:

   ```bash
   xattr -cr /path/to/Ensemble.app
   ```

   Replace the path with wherever you extracted `Ensemble.app`, then try opening it again.

You only need to do this once per downloaded build.

</details>

---

## Screenshots

<details>
  <summary>Click to expand/collapse this section.</summary>

> [!NOTE]
> Some of these screenshots may be out of date or not fully representative of the current state of the gameplay.

<!-- TODO: Organize -->
![Screenshot_20261119_192105](https://github.com/user-attachments/assets/77959776-1598-4ec5-ab75-3c27bbd9aaff)
![Screenshot_20261119_192218](https://github.com/user-attachments/assets/47f1ebd8-d91f-4ed1-bfa0-fdb8510d63c0)
![Screenshot_20261119_192405](https://github.com/user-attachments/assets/01fb6fb9-e7fe-4321-b612-68fed93d353e)
![Screenshot_20261119_192720](https://github.com/user-attachments/assets/cfb655fc-9047-406d-ac07-52a102dbb4f2)
![Screenshot_20261119_192942](https://github.com/user-attachments/assets/9d3ed082-5a68-4b02-bba2-b4e0af4f9a2e)
![Screenshot_20261119_193225](https://github.com/user-attachments/assets/761e3387-4710-48f0-83ce-ebf55921c1ab)
![Screenshot_20261119_193330](https://github.com/user-attachments/assets/cecf5760-0052-4536-8f14-f7606c94544d)
![Screenshot_20261119_193526](https://github.com/user-attachments/assets/a6ce59e2-e332-44ea-9fe8-d75bbc77165d)
![Screenshot_20261119_193821](https://github.com/user-attachments/assets/7582d534-a1c1-4384-acf0-e57855cd479c)
![Screenshot_20261119_194220](https://github.com/user-attachments/assets/050d8e34-cd5a-48cc-ac8c-3cd5e3407d73)
![Screenshot_20261119_194256](https://github.com/user-attachments/assets/f3a77faa-4fa8-41e1-906b-d8c885cdf697)
![Screenshot_20261119_194418](https://github.com/user-attachments/assets/7eb46038-4475-4cfc-a044-8a3974c88ae4)
![Screenshot_20261119_191747](https://github.com/user-attachments/assets/862259c5-67eb-4ba1-8f26-1dbf412a6f06)
![Screenshot_20261119_191801](https://github.com/user-attachments/assets/990888fc-9214-4676-8122-35014472f66e)
![Screenshot_20261119_191851](https://github.com/user-attachments/assets/13a45a54-5865-4b8a-bec7-2b85c9d0e7e8)
![Screenshot_20261119_192014](https://github.com/user-attachments/assets/ec330d44-4e8a-4aa9-9448-1fd72b6fbb1e)
![Screenshot_20261119_192024](https://github.com/user-attachments/assets/f461420f-9536-444a-b11c-6be069cb4c1f)

Ensemble's web browser displaying Ensemble's official GitHub repository page:
![Ensemble's Web Browser UI](https://github.com/user-attachments/assets/069fb79b-2d65-4460-99f6-caecd6cb74f2)

</details>

### Legacy Screenshots

<details>
  <summary>Click to expand/collapse this section.</summary>

Earlier looks at Ensemble, kept to show how it has grown.

Ensemble's placement tool, its preview, and the Plot Selector and Asset Selector widgets:
![Ensemble's Construct Tool, Assets, & Widgets](./screenshots/construct-tool.webp)

Ensemble's main menu:
![Ensemble's Main Menu UI](https://github.com/user-attachments/assets/acb0bc12-b5f9-4b9c-b6e2-a318836f7a6a)

Ensemble's document file viewer showing Ensemble's `README.md` file:
![Ensemble's Document File Viewer UI](https://github.com/user-attachments/assets/bd3e6834-2556-43ea-937a-2819d2b32651)

Ensemble's blocks during the day with the light-mode UI enabled using the `set_ui_dark_theme_on` Lua function:
![Ensemble's Blocks During the Day](./screenshots/light-theme-day.webp)

Ensemble's console, with the output log on the left and the code editor on the right:
![Ensemble's Console UI](https://github.com/user-attachments/assets/45a1dace-7458-4105-8464-c4705b634d48)

Ensemble's blocks at night, generated using the `loc_add_rand_insts` Lua function:
![Ensemble's Blocks at Night](./screenshots/random-blocks-night.webp)

Ensemble's test map:
![Ensemble's Map](https://github.com/user-attachments/assets/b4340622-e985-4c7f-9e27-7e2570ca5683)

</details>

---

## Documentation

| Document                                          | What it covers                                                   |
|---------------------------------------------------|------------------------------------------------------------------|
| [**GUIDE.md**](./docs/GUIDE.md)                   | Hosting, servers, moderation, chat, the console, and builds      |
| [**CONTRIBUTING.md**](./CONTRIBUTING.md)          | Setting up for development, and the project's conventions        |
| [**TECHNICAL.md**](./docs/TECHNICAL.md)           | Architecture, subsystems, diagrams, and the repository layout    |
| [**ASSETS.md**](./docs/ASSETS.md)                 | Making a build asset, and the art and audio the game still needs |
| [**LIVE-CREATIONS.md**](./docs/LIVE-CREATIONS.md) | How spawned creations work, and the design for what comes next   |
| [**ROADMAP.md**](./docs/ROADMAP.md)               | What's done, in progress, and planned                            |
| [**OVERVIEW.md**](./docs/OVERVIEW-v0.61.7.md)     | The whole project as it stood at v0.61.7: scale, design, review  |
| [**LICENSE.md**](../LICENSE.md)                   | Licensing for the code and the non-code assets                   |

---

## Naming

*(Pronounced "**EN-sem**-bull," not "ON-som-bull.")*

This game was originally called **Baja Builders** on Roblox from approximately 2022&ndash;2025. However, the name never
really resonated with me, and "baja" can be interpreted as "below" or "low" in Spanish. I ultimately renamed it to
**Ensemble** for two primary reasons:

1. "Ensemble" literally means a group of people, which reflects the game's multiplayer and collaborative nature.
2. It also sounds like "assemble," making it a fitting name for a building game.

---

## AI Use

Ensemble is developed with an AI coding assistant (Anthropic's Claude, through Claude Code). It writes and refactors
much of the code, runs the tests and experiments, and drafts documentation, from plans made together with the author.
The author decides the features and the design, lays out the UI, reviews every change before it is committed, and
play-tests every release. The models, icons, sounds, and map are made by people, not generated.

---

## Credits

All `OBJ` files under `/assets/meshes/`, except for `plots_base.obj`, were created by **"Shrimp Fried Koishi."** Other
third-party resources, including NuGet packages and files under `/addons/` (Terrain3D, Sky3D, Resonate, and the Rider
plugin) and `/Estragonia/`, are distributed under their respective licenses and are subject to their respective authors'
or copyright holders' terms. The map is ported from [Terrain3D](https://github.com/TokisanGames/Terrain3D)'s demo (MIT;
see `/assets/map/LICENSE.txt`), with textures from [ambientCG](https://ambientcg.com/) (CC0). The chat's profanity
filter uses David Sojevic's [profanity-list](https://github.com/dsojevic/profanity-list) (MIT; see
`/Common/Text/ProfanityList.LICENSE.txt`), with `allow_partial` set on entries that misfire inside ordinary words. It's
stored compressed, so its terms aren't readable in the source; see `/.github/scripts/profanity-list.sh`. UI icons are
from Microsoft's [Fluent UI System Icons](https://github.com/microsoft/fluentui-system-icons) (MIT; see
`/Ui/Impl/Icons.LICENSE.txt`), and the GitHub and itch.io logos from [Simple Icons](https://simpleicons.org/) (CC0); the
logos are their owners' trademarks. The Lua Editor's logo is from [lua.org](https://www.lua.org/): Copyright &copy; 1998
Lua.org, graphic design by Alexandre Nakonechnyj (see `/Ui/Impl/LuaLogo.LICENSE.txt`). Chat nametag colors use the
algorithm from Baja Builders, Ensemble's Roblox predecessor.

---

## License

Ensemble uses separate licenses for its code and non-code assets:

- **Code:** [**GNU General Public License v3.0 or later**](./LICENSE-CODE.txt)
- **Non-code assets:** [**Creative Commons Attribution-NonCommercial-ShareAlike 4.0
  International**](./LICENSE-ASSETS.txt)

The code has a few additional terms, as the GPL allows: keep the credits, mark modified versions as modified, and don't
take the license as trademark rights to the Ensemble name or icon. Forks are welcome; if you publish one, please give it
its own name and icon. See [**LICENSE.md**](../LICENSE.md) for the terms and an overview of the project's licensing.

---

## Contributing

Contributions are welcome. See [**CONTRIBUTING.md**](./CONTRIBUTING.md) to set up a development environment, and
[**TECHNICAL.md**](./docs/TECHNICAL.md) for a map of the codebase.
