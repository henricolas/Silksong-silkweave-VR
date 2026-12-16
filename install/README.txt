Silkweave VR {VERSION}
VR mod for Hollow Knight: Silksong (Steam).
Real stereo with 6DOF head tracking: the game floats in front of you as a screen with depth, and the HUD, text, inventory and map have depth of their own. Played with a gamepad.
(Español: LEEME.txt)

You need
- The game on Steam, up to date.
- A PC VR headset with OpenXR. Tested with SteamVR (Steam Frame at 120 Hz). Other headsets through SteamVR or their own OpenXR runtime should work, but have not been tried.
- A gamepad. With Steam Input, any pad that Steam presents as an Xbox controller.

Install
1. Unzip this folder anywhere.
2. Double click "Instalar Silkweave VR.bat". The installer opens (in English when Windows is not in Spanish): it looks for the game in your Steam libraries (if it cannot find it, press "Change…" and choose Hollow Knight Silksong.exe) and shows what is installed.
3. Press "Install". It adds BepInEx 5 if it is missing and copies the mod. No game file is changed.
   To update to a new version, do the same with the new one ("Update").
   Without the window: "Instalar Silkweave VR.bat" menu opens a text menu in the console.

Install by hand
1. If the game has no BepInEx 5 x64, copy everything inside files (except the BepInEx\plugins folder) into the game folder, the one holding Hollow Knight Silksong.exe.
2. Copy files\BepInEx\plugins\SilksongVR into BepInEx\plugins inside the game folder.

Play
1. Start SteamVR (or your headset's OpenXR runtime).
2. Start Silksong from Steam. VR starts by itself.
3. The first time you enter a game with the headset on, a setup wizard opens: recenter, place the screen, depth, HUD and comfort. Run it again from the mod menu, General, Setup wizard.

Mod menu
Hold L3+R3 (click both sticks) or press Insert. While the menu is open the game gets no buttons. The menu is in English unless Windows is in Spanish; change it in General, Language.
- Up and down choose, left and right change. A accepts, B closes.
- LB and RB (or Page Up and Page Down) switch tabs.
- Y (or Delete) puts the chosen option back to its default; again undoes it.
- In General, "Menu level" (Easy, Medium, Advanced) sets how many options show.
- In General there are three profiles of your own to save and load your settings.

In game
- Recenter: hold LB+RB for 1 s (paused or on the title screen, RT), or Home on the keyboard.
- Instant 2D mode: F6.

Uninstall
Double click "Instalar Silkweave VR.bat" and press "Uninstall". Your settings are kept unless you tick "When uninstalling, also delete my settings". BepInEx is removed only if this installer added it and no other mod is left.

Steam Frame without a PC (experimental, not tested yet)
With Silksong installed on the headset itself and forced to Proton (Properties → Compatibility): run bash instalar-steamos.sh in a terminal, and set Silksong's launch options to: WINEDLLOVERRIDES="winhttp=n,b" %command%. Then, in the mod menu, Performance → "Low power". If it fails, bash instalar-steamos.sh logs packs the logs. It works the same on Steam Deck and on Linux with Proton.

If something goes wrong
- The game runs flat: open the mod menu (L3+R3); in General, "VR status" says whether VR is on or why it did not start. Check that SteamVR (or another) is your OpenXR runtime: SteamVR settings, OpenXR. Then look at BepInEx\LogOutput.log in the game folder.
- The game starts with no mods at all: if Windows Smart App Control is on, it can block unsigned mod DLLs, and this mod is not signed. Windows does not make it easy to turn back on, so decide for yourself. The mod cannot work around it.
- Windows warns about the .bat file: the mod is not signed. It is plain text; read it first if you like.
- Far backgrounds strain your eyes: lower "3D depth" in the wizard or in the Depth tab.
- Do not use Sterallax6DOF at the same time: both mods move the camera. The installer warns you if it finds it.

Notes
- Settings are saved in BepInEx\config\silksongvr.mod.cfg, and profiles in silksongvr.perfil1.txt, 2 and 3, in the same folder.
- The Development tab's tools save captures and dumps in SilksongVR_Debug, next to the game.

Credits and licences are in THIRD-PARTY-NOTICES.txt and the licences folder.
Unofficial fan mod, not made or approved by Team Cherry. It contains no game files.
