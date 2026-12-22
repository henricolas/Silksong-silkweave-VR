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
2. Open instalar-linux.sh, inside the SilkweaveVR folder:
   - GNOME (Ubuntu, Fedora...): right click → "Run as a Program". KDE (SteamOS, Kubuntu...): double click → "Execute". Cinnamon and XFCE: double click → "Run".
   - Or in a terminal inside the folder:  bash instalar-linux.sh
   The installer window opens, showing the game folder and what is installed. Press "Install".
   It finds the game in your Steam libraries (Flatpak and Snap Steam too), adds BepInEx 5 if it is missing and copies the mod. No game file is changed. If it cannot find the game, press "Change" or paste the path.
   The window runs on 64-bit PCs (x86_64) with the usual distributions: Ubuntu, Mint, Debian, Fedora, Arch, Manjaro, openSUSE, Pop!_OS, desktop SteamOS... Nothing else has to be installed. If it cannot open, you get a text menu that does the same.
3. First time only, in Steam: Silksong → Properties → General → Launch options, paste:
       WINEDLLOVERRIDES="winhttp=n,b" %command%
   The window has a button to copy that line and another to open the game's properties in Steam. Paste it before closing the window. Without it, Proton does not load BepInEx and the game starts without the mod.

Play
1. Start SteamVR.
2. Start Silksong from Steam. VR starts by itself.
3. The first time you enter a game with the headset on, a setup wizard opens: recenter, screen, depth, HUD and comfort.

Mod menu
Hold L3+R3 (press both sticks) or press Insert. LB and RB switch tab, A accepts, B closes, Y puts an option back to its default. Recenter: hold LB+RB for 1 s. 2D mode: F6.

Uninstall
Open the installer and press "Uninstall"; tick the box to delete your settings too. In a terminal:
bash instalar-linux.sh uninstall   (keeps your settings)
bash instalar-linux.sh purge       (also deletes your settings)
BepInEx is removed only if this installer added it and no other mod is left. Then you can remove the launch options.

If something goes wrong
- The game starts without the mod: check the launch options above.
- The game runs flat: mod menu (L3+R3) → General → "VR status" says why. Make sure SteamVR is running before the game.
- To ask for help: set  PROTON_LOG=1 WINEDLLOVERRIDES="winhttp=n,b" %command%  as launch options, start the game once, then press "Pack the logs into a file" in the installer (or run  bash instalar-linux.sh logs). It makes a .tar.gz with the logs next to the installer.
- Do not use Sterallax6DOF at the same time: both mods move the camera. The installer warns you if it finds it.

Settings are saved in BepInEx/config/silksongvr.mod.cfg inside the game folder.

Credits and licences in THIRD-PARTY-NOTICES.txt and in the licences folder.
Unofficial fan mod, not made or approved by Team Cherry. It contains no game files.
