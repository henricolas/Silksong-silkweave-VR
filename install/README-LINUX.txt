Silkweave VR {VERSION} for Linux (experimental)
Virtual reality mod for Hollow Knight: Silksong (Steam), with the game running through Proton on a Linux PC.
(Español: LEEME-LINUX.txt)

It has not been tested on a Linux PC yet: it is tested on Windows and with Proton on a Steam Frame. If you try it, tell us how it goes and send the logs (see "If something goes wrong").

You need
- Silksong on Steam running with Proton (the Windows version): Properties → Compatibility → "Force the use of a specific Steam Play compatibility tool" → Proton.
- A PC VR headset with SteamVR for Linux (or another OpenXR runtime Proton can use).
- A gamepad.

Install
1. Extract this archive anywhere.
2. In a terminal, inside the SilkweaveVR folder:  bash instalar-linux.sh
   A menu appears: choose 1, "Install or update". Double-clicking instalar-linux.sh also works if your file manager lets you run it (with zenity or kdialog you get a window).
   The installer finds the game in your Steam libraries (Flatpak and Snap Steam too), adds BepInEx 5 if it is missing and copies the mod. No game file is changed. If it cannot find the game:  bash instalar-linux.sh install "/path/to/Hollow Knight Silksong"
3. First time only, in Steam: Silksong → Properties → General → Launch options, paste:
       WINEDLLOVERRIDES="winhttp=n,b" %command%
   The installer puts it in the clipboard if you have wl-copy, xclip or xsel. Without it, Proton does not load BepInEx and the game starts without the mod.

Play
1. Start SteamVR.
2. Start Silksong from Steam. VR starts by itself.
3. The first time you enter a game with the headset on, a setup wizard opens: recenter, screen, depth, HUD and comfort.

Mod menu
Hold L3+R3 (press both sticks) or press Insert. LB and RB switch tab, A accepts, B closes, Y puts an option back to its default. Recenter: hold LB+RB for 1 s. 2D mode: F6.

Uninstall
bash instalar-linux.sh uninstall   (keeps your settings)
bash instalar-linux.sh purge       (also deletes your settings)
BepInEx is removed only if this installer added it and no other mod is left. Then you can remove the launch options.

If something goes wrong
- The game starts without the mod: check the launch options above.
- The game runs flat: mod menu (L3+R3) → General → "VR status" says why. Make sure SteamVR is running before the game.
- To ask for help: set  PROTON_LOG=1 WINEDLLOVERRIDES="winhttp=n,b" %command%  as launch options, start the game once, then run  bash instalar-linux.sh logs. It makes a .tar.gz with the logs next to the installer.
- Do not use Sterallax6DOF at the same time: both mods move the camera. The installer warns you if it finds it.

Settings are saved in BepInEx/config/silksongvr.mod.cfg inside the game folder.

Credits and licences in THIRD-PARTY-NOTICES.txt and in the licences folder.
Unofficial fan mod, not made or approved by Team Cherry. It contains no game files.
