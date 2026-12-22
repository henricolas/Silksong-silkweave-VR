<p align="center">
  <img src="docs/images/title-en.jpg" alt="Silkweave VR: virtual reality for Hollow Knight: Silksong" width="100%">
</p>

<p align="center">
  <b>Version 1.0.0</b> · Windows · SteamVR or another OpenXR runtime · gamepad<br>
  <a href="README.es.md">Español</a> · <a href="#install">Install</a> · <a href="#controls">Controls</a> · <a href="#build">Build</a> · <a href="#thanks">Thanks</a>
</p>

---

**Silkweave VR** turns Hollow Knight: Silksong into a diorama floating in front of you. Each eye is drawn on its own from the same game moment (real stereo through OpenXR, not a depth effect), and your head moves the camera with 6 degrees of freedom. The HUD, text, inventory and map have depth of their own, and a particle-filled surrounding around the screen reacts to the game.

Its internal name (project, plugin, folder and settings files) is still SilksongVR.

## What it looks like

A normal screenshot cannot show VR: in the headset each eye gets a different image, drawn from its own position, and your brain fuses them into one with depth. These animations alternate the two images of the same moment (left eye, right eye). What slides between them is the depth: the foreground, Hornet, the HUD and the background each sit at their own distance.

<table>
  <tr>
    <td><img src="docs/images/3d-songclave.gif" alt="Songclave in 3D: the foreground tree and the HUD shift against the background"></td>
    <td><img src="docs/images/3d-tienda.gif" alt="A shop in 3D: the purchase box and the HUD have their own depth"></td>
  </tr>
  <tr>
    <td><img src="docs/images/3d-fuego.gif" alt="A bridge over lava in 3D"></td>
    <td><img src="docs/images/3d-musgo.gif" alt="A moss meadow in 3D"></td>
  </tr>
</table>

<sub>Both eyes captured with F11 on a Steam Frame. In the headset the picture does not wobble: this only shows on a flat screen what each eye sees on its own.</sub>

## Status

Playable in VR and tested on a **Steam Frame at 120 Hz through SteamVR** (115–120 frames/s with an RTX 3070), on the game's big update (Unity 6000.0.61f1). Other headsets should work through OpenXR but have not been tried yet: the test matrix is in [docs/pruebas.md](docs/pruebas.md).

## Install

<p align="center"><img src="docs/images/installer-en.png" alt="Installer window" width="620"></p>

1. Unzip the release zip (`SilkweaveVR-1.0.0.zip`) anywhere.
2. Double click **"Instalar Silkweave VR.bat"**. This window opens: it finds the game in your Steam libraries (if not, "Change…" and choose `Hollow Knight Silksong.exe`) and shows what is installed.
3. Press **Install**. It adds BepInEx 5 if it is missing and copies the mod to `BepInEx\plugins\SilksongVR`. No game file is changed.

To uninstall, press **Uninstall**: your settings are kept unless you tick the box, and BepInEx is removed only if the installer added it and no other mod is left. Without the window, `"Instalar Silkweave VR.bat" menu` opens a text menu, and `install`, `uninstall` and `purge` [folder] work without asking. The player's readme is [install/README.txt](install/README.txt).

### Linux (experimental)

With Silksong running through Proton and SteamVR for Linux. It works in a first test on Linux, but few distributions and headsets have been tried: if something fails, open an issue with the logs.

1. Download [`SilkweaveVR-1.0.0-linux.tar.gz`](https://github.com/henricolas/Silksong-silkweave-VR/releases/tag/v1.0.0-linux), extract it and open `instalar-linux.sh` (on GNOME, right click → "Run as a Program"; on KDE, double click; or `bash instalar-linux.sh` in a terminal). A window like the Windows one opens and finds the game in your Steam libraries, Flatpak and Snap Steam included. Press "Install". It runs on the usual 64-bit distributions with nothing else to install; where it cannot open, you get a text menu.
2. First time only, in Silksong's launch options in Steam: `WINEDLLOVERRIDES="winhttp=n,b" %command%` (the window has a button to copy it and another to open the game's properties).

`bash instalar-linux.sh uninstall`, `purge` and `logs` uninstall, delete the settings or pack the logs. More in [install/README-LINUX.txt](install/README-LINUX.txt).

## Play

1. Start SteamVR (or your headset's OpenXR runtime), then Silksong from Steam. VR starts by itself.
2. The first time you enter a game with the headset on, the **setup wizard** opens: recenter, place the screen, depth, HUD and comfort, with an explanation on each step. Run it again any time from General → Setup wizard.

<p align="center"><img src="docs/images/asistente.jpg" alt="Setup wizard, comfort step" width="560"></p>

## The mod menu

Hold **L3+R3** (or press Insert) to open it in the headset. It has eleven tabs and three levels (Easy, Medium and Advanced) that set how many options show; each option explains itself at the bottom. Y (or Delete) puts an option back to its default, and three profiles of your own keep your settings. It is in English unless Windows is in Spanish.

<table>
  <tr>
    <td><img src="docs/images/menu.jpg" alt="Mod menu, General tab, Advanced level"></td>
    <td><img src="docs/images/menu-pantalla.jpg" alt="Mod menu, Screen tab, Easy level"></td>
  </tr>
</table>

<sub>Left, the General tab at the Advanced level (with live VR status and performance); right, the Screen tab at the Easy level.</sub>

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Open / close the mod menu | Insert (configurable) | Hold L3+R3 |
| Choose / change | ↑↓ / ←→ (hold to go faster) | D-pad or left stick |
| Switch tab (or wizard step) | Page Up / Page Down | LB / RB |
| Accept / close | Enter / Esc | A / B |
| Chosen option to its default (again undoes it) | Delete | Y |
| Recenter | Home or Num0 | Hold LB+RB 1 s (paused or on the title screen, RT) |
| Follow / Lock | Num5 | Paused or on the title screen, LT |
| Distance / width / head tracking scale | Num6–Num9 / Num7–Num8 / Num1–Num4 | |
| 3D / HUD / menu depth | Num− Num+ / `[` `]` / O P | |
| 2D mode | F6 | |
| Capture burst / debug HUD / eye capture / dump | F9 / F10 / F11 / F12 (to `SilksongVR_Debug/` next to the game) | |

Shortcuts can be changed in the `.cfg` (section `Atajos`) or in the "Menu and shortcuts" tab. Settings are saved in `BepInEx\config\silksongvr.mod.cfg`, and the three profiles in `silksongvr.perfil1.txt`… in the same folder.

## Build

The mod has two parts that are built separately and end up together in `build/`:

| Part | File | Built with | When you need it |
|---|---|---|---|
| Plugin (C#): menu, cameras, HUD, depth, everything that touches the game | `SilksongVR.dll` | `dotnet build` | Every time you change `src/` |
| Native (C++): the OpenXR session with the headset and Direct3D 11 drawing | `SilksongVRNative.dll` | CMake + Visual Studio | Only when you change `native/` |
| Khronos OpenXR loader | `openxr_loader.dll` | Not built: CMake copies it from the SDK | Copied by the native step |

### 1. What you need once

- **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)** for the plugin.
- **[Visual Studio 2022 Build Tools](https://visualstudio.microsoft.com/visual-cpp-build-tools/)** with the "Desktop development with C++" workload. It brings the compiler and CMake.
- **The OpenXR loader 1.1.65**: from the [OpenXR-SDK-Source releases](https://github.com/KhronosGroup/OpenXR-SDK-Source/releases/tag/release-1.1.65), download `openxr_loader_windows-1.1.65.zip` and unpack it into `external/openxr_loader_1.1.65` (you should end up with `external/openxr_loader_1.1.65/x64/bin/openxr_loader.dll` and an `include` folder).
- **The game with BepInEx 5 x64 installed.** The project carries no copies of the game's or BepInEx's DLLs: it reads them from the game folder (`Hollow Knight Silksong_Data\Managed` and `BepInEx\core`). The easiest way to get BepInEx is to install the mod once with the installer.
- **Python 3**, only to build the zip.

`external/`, `build/` and `native/build/` are not in the repository.

### 2. The native part (only if you change `native/`)

Open the "Developer PowerShell for VS 2022" (so `cmake` and the compiler are at hand), go to the repository folder and run:

```powershell
cmake -S native -B native/build -G "Visual Studio 17 2022" -A x64
```

```powershell
cmake --build native/build --config Release
```

The first one sets the project up (only the first time or when `CMakeLists.txt` changes); the second one builds. It leaves `SilksongVRNative.dll` and `openxr_loader.dll` in `build/`. It must be `-A x64`: the game is 64-bit, and CMake stops otherwise.

### 3. The plugin

From any console, in the repository folder:

```powershell
dotnet build SilksongVR.csproj -c Release
```

It leaves `SilksongVR.dll` in `build/` and then copies the three DLLs from `build/` to the game's `BepInEx\plugins\SilksongVR`, so starting the game is enough to try the change.

- **The game is running:** Windows locks the DLL and the copy fails with a warning (the build itself succeeds). Close the game and build again.
- **The game is in another folder:** by default the project looks in `E:\SteamLibrary\steamapps\common\Hollow Knight Silksong`. Add `-p:SilksongDir="game folder"`.
- **Without copying to the game:** add `-p:Deploy=false`.
- **Errors about missing BepInEx, Unity or game types (`Assembly-CSharp`):** BepInEx is missing from the game, or the game path is wrong.

### 4. The zip for players

```powershell
python install/make_package.py
```

It builds the plugin in Release (without copying it to the game) and puts together `build/package/SilkweaveVR-<version>.zip` with the installer, the three DLLs, BepInEx (copied from your game: only its loader and `BepInEx/core`), the player texts and the licences. First it checks that the native DLL in `build/` is not older than its source and that the loader is 1.1.65; afterwards it checks the zip and fails if it holds game files, other mods, settings, logs or captures. The version comes from `Plugin.Version` in `src/Plugin.cs`. If it cannot find the game in Steam, pass the game folder as an argument.

The design notes ([GUIA.md](GUIA.md)) and game notes ([docs/game-notes.md](docs/game-notes.md)) are in Spanish.

## Thanks

- **[Sterallax6DOF](https://www.nexusmods.com/hollowknightsilksong/mods/1182)** by **SadMonsterParty**. A VR mod with 6DOF head tracking for Silksong, and the inspiration for this project: its virtual screen, the separate depth for the HUD and menus, and gamepad control set what Silkweave VR had to do. Thank you. Silkweave VR contains none of its code; if you enjoy Silksong in VR, try it too (not both at once: both move the camera).
- **[OriVR](https://github.com/scubasteve2365/OriVR)** by **scubasteve2365**: the base of the OpenXR part, the in-headset menu and the installer (MIT licence).
- **[BepInEx](https://github.com/BepInEx/BepInEx)** and **HarmonyX**, which make loading and patching the game possible.
- **Khronos Group**, for the [OpenXR loader](https://github.com/KhronosGroup/OpenXR-SDK-Source).
- **Team Cherry**, for Hollow Knight: Silksong.

## Licences

See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) (the release zip carries `install/THIRD-PARTY-NOTICES.txt` and the full licences). Unofficial fan mod, not made or approved by Team Cherry; it contains no game files. The screenshots are of the game with the mod and belong to their owners.
