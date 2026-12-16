# Silkweave VR

*Español: [README.md](README.md).*

VR mod for Hollow Knight: Silksong (Steam). Real stereo from a single game tick through OpenXR, with 6DOF head tracking: the game floats in front of you as a screen with depth, and the HUD, text, inventory and map have depth of their own. Played with a gamepad. Its internal name (project, plugin, folder and settings files) is still SilksongVR.

## Status

Version 1.0.0. Tested on a Steam Frame at 120 Hz through SteamVR (115–120 frames/s with an RTX 3070), on the game's big update (Unity 6000.0.61f1). Other headsets should work through OpenXR but have not been tried yet ([docs/pruebas.md](docs/pruebas.md) is the test matrix).

## Play

1. Unzip the release package and double click "Instalar Silkweave VR.bat": a window shows the game folder, what is installed, and Install (or Update) and Uninstall buttons, with a box to also delete your settings. It finds the game in your Steam libraries, adds BepInEx 5 if it is missing and copies the mod to `BepInEx\plugins\SilksongVR`. No game file is changed.
2. Start SteamVR (or your headset's OpenXR runtime), then the game. VR starts by itself.
3. The first time you enter a game with the headset on, a setup wizard places the screen and sets the 3D, the HUD and comfort.

The player's readme is [install/README.txt](install/README.txt).

## Controls

| Action | Keyboard | Gamepad |
|---|---|---|
| Open / close the mod menu | Insert (configurable) | Hold L3+R3 |
| Choose / change | ↑↓ / ←→ | D-pad or left stick |
| Switch tab (or wizard step) | Page Up / Page Down | LB / RB |
| Accept / close | Enter / Esc | A / B |
| Chosen option to its default (again undoes it) | Delete | Y |
| Recenter | Home or Num0 | Hold LB+RB 1 s (paused or on the title screen, RT) |
| Follow / Lock | Num5 | Paused or on the title screen, LT |
| 2D mode | F6 | |

The menu has three levels (Easy, Medium, Advanced), three profiles of your own, and is in English unless Windows is in Spanish. Settings are saved in `BepInEx\config\silksongvr.mod.cfg`.

## Build

Needs the .NET 8 SDK, Visual Studio 2022 Build Tools with C++ (CMake), the [OpenXR loader](https://github.com/KhronosGroup/OpenXR-SDK-Source/releases) 1.1.65 unpacked in `external/openxr_loader_1.1.65`, and BepInEx 5 x64 in the game folder (its DLLs are referenced).

```powershell
cmake -S native -B native/build -G "Visual Studio 17 2022" -A x64
```

```powershell
cmake --build native/build --config Release
```

```powershell
dotnet build SilksongVR.csproj -c Release
```

The plugin is copied to the game's `BepInEx\plugins\SilksongVR` after building (`-p:Deploy=false` to skip, `-p:SilksongDir="..."` for another game folder). To build the release zip in `build/package`:

```powershell
python install/make_package.py
```

The design notes ([GUIA.md](GUIA.md)) and game notes ([docs/game-notes.md](docs/game-notes.md)) are in Spanish.

## Licences

See [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt): based in part on OriVR (MIT), with the OpenXR loader (Apache-2.0) and BepInEx (LGPL-2.1). Sterallax6DOF was the inspiration; this mod contains none of its code. Unofficial fan mod, not made or approved by Team Cherry; it contains no game files.
