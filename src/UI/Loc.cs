using System.Collections.Generic;

namespace SilksongVR
{
    // Fase 9: idioma del menú. Los textos se escriben en español en el registro de ajustes (Plugin.RegisterSettings); aquí
    // está su versión en inglés, por «Pestaña.Clave». Lo que no tenga traducción se muestra en español.
    internal static class Loc
    {
        public static bool English;

        static readonly Dictionary<string, string> tabs = new Dictionary<string, string>
        {
            { "Stage", "Stage" }, { "Profundidad", "Depth" }, { "Head tracking", "Head tracking" }, { "Imagen", "Picture" },
            { "Sala", "Room" }, { "Desarrollo", "Developer" }, { "Menú", "Menu" },
            { "Pantalla", "Screen" }, { "Vista", "View" }, { "3D", "3D" }, { "HUD", "HUD" }, { "Luz", "Light" }, { "Confort", "Comfort" },
            { "Rendimiento", "Performance" }, { "Atajos", "Shortcuts" }, { "VR", "VR" }, { "Diagnóstico", "Diagnostics" }, { "Partículas", "Particles" },
            { "General", "General" }, { "HUD y textos", "HUD and text" }, { "Cabeza y confort", "Head and comfort" }, { "Entorno", "Surroundings" },
            { "Menú y atajos", "Menu and shortcuts" },
        };

        // Clave → (nombre, descripción, texto del botón)
        static readonly Dictionary<string, string[]> rows = new Dictionary<string, string[]>
        {
            { "Stage.Preset", new[] { "Preset", "Sets distance, width, depth and pop-out in one go. Diorama: small and close, lots of depth. Big screen: like a large TV. Cinema: a distant cinema screen. Portal: fills almost all your view, with soft edges, like looking through a window (costs more performance since it is bigger). Immersive: a large screen at 2.5 m, fully curved, with slightly soft edges. Changing any of those values by hand goes back to Custom." } },
            { "Menú.ResetTab", new[] { "Reset this tab", "Returns every option in this tab to its default, including those the menu level hides (not the menu level or the language). Asks you to press again to confirm. For a single option: Y on the pad or Del on the keyboard over it (again undoes it)." } },
            { "Menú.Wizard", new[] { "Setup wizard", "A few guided steps to place the screen and set the 3D, the HUD and comfort. It opens by itself the first time you are in a game with the headset on. Outside a game it only has the screen steps; the rest continues once you are in one.", "Start" } },
            { "Menú.ProfileSlot", new[] { "My profile", "Slot that Load and Save work with: three profiles of your own (for example seated, lying down and cinema), besides the fixed presets. They store screen, depth, HUD, head, picture, surroundings, particles and performance; not the menu, shortcuts or developer options." } },
            { "Menú.ProfileInfo", new[] { "Profile contents", "Whether the chosen slot has something saved and when. The files are next to the .cfg (silksongvr.perfil1.txt...)." } },
            { "Menú.ProfileLoad", new[] { "Load my profile", "Applies every option saved in the chosen slot.", "Load" } },
            { "Menú.ProfileSave", new[] { "Save to my profile", "Saves your current values into the chosen slot (replacing what was there).", "Save" } },
            { "Asistente.Next", new[] { "Next", "", "→" } }, { "Asistente.Back", new[] { "Back", "", "←" } }, { "Asistente.Finish", new[] { "Finish", "", "OK" } },
            { "Menú.Level", new[] { "Menu level", "How many options this menu shows. Easy: the basics to place the screen and set the 3D. Medium: also the most used settings of each tab. Advanced: all of them, including the experimental and test ones. Hidden options keep working with whatever value they have." } },
            { "Stage.Distance", new[] { "Screen distance", "Distance in metres between your head and the game screen." } },
            { "Stage.Width", new[] { "Screen width", "Width of the screen in metres. Bigger and further feels like a cinema; smaller and closer, like a diorama." } },
            { "Stage.Depth", new[] { "3D depth", "Strength of the 3D effect. 1 is natural; higher makes the world smaller and deeper. Above about 1.3 the far background can make your eyes look outwards (it looks flat or double): F11 measures it." } },
            { "Stage.PopOut", new[] { "Pop-out", "0 keeps the gameplay plane on the screen. Higher brings the scene towards you and softens far backgrounds." } },
            { "Stage.ScreenMode", new[] { "Screen mode", "Lock: the screen stays fixed in the room. Follow: the screen slowly moves back in front of you (see Follow time)." } },
            { "Stage.CameraZoom", new[] { "Pull camera back (experimental)", "Moves the game camera back to show more of the level around you, everything smaller, on the same screen. 100% is the game as it is. At the edges of rooms you may see what lies outside them, and some objects may pop in when they enter the original framing." } },
            { "Stage.Height", new[] { "Screen height", "Raises or lowers the screen relative to your eyes (metres). 0 keeps it at head height when recentring." } },
            { "Stage.Tilt", new[] { "Tilt", "Raises the screen and tilts it towards you, to play reclined (about 30°) or lying down (about 70°). It turns around your head, so the distance stays the same. Negative lowers it." } },
            { "Stage.SoftEdge", new[] { "Soft edges", "Fades the edges of the screen into the surroundings and rounds the corners, so the picture does not end so abruptly. Steady picture mode only." } },
            { "Stage.Curve", new[] { "Curvature", "Curves the screen towards you, like a curved monitor. 100% curves it around your head. The 3D is computed for a flat screen, so with a lot of curve the sides may look slightly distorted. Steady picture mode only." } },
            { "Stage.Glow", new[] { "Ambient light", "Lights up the area around the screen with the colours of its edges, heavily blurred (like Ambilight). Steady only." } },
            { "Stage.GlowSize", new[] { "Ambient light size", "How far the ambient light reaches from the edge, relative to the screen width." } },
            { "Stage.GlowBlur", new[] { "Ambient light blur", "How much the ambient light colours are blurred: low follows what is at the edge more closely, high is a soft, even light." } },
            { "Stage.CinemaScale", new[] { "Screen during cutscenes", "During cutscenes the screen grows to this size (and moves back a little, like a cinema) and returns by itself when they end. 100% changes nothing." } },
            { "Stage.InventoryCloser", new[] { "Closer or farther in the inventory", "With the inventory or the map (also the quick map) open, the screen comes this share of the distance closer (it looks bigger) and goes back when they close. Negative values move it away so it looks smaller: −50% puts it at 1.5 times the distance, −100% at twice the distance (half the size). 0% changes nothing." } },
            { "Stage.AutoRecenter", new[] { "Automatic recentre", "On load: recentres when you enter a game from the menu. When away: in Lock mode, if you spend 3 s more than 0.6 m from where you recentred or turned more than 50°, it recentres by itself." } },
            { "Stage.Recenter", new[] { "Recentre", "Puts the screen in front of you again and resets head tracking. Shortcuts: Home or keypad 0, LB+RB held for 1 s.", "Recentre" } },

            { "Profundidad.Intensity", new[] { "Overall intensity", "Multiplies every depth at once (world, HUD, UI and menus)." } },
            { "Profundidad.LimitDivergence", new[] { "Limit far background", "Trims the 3D depth so the farthest background sits at infinity and never makes your eyes look outwards (with too much depth the background looks flat or double). It leaves a margin, so it trims some background even when it would not be needed." } },
            { "Profundidad.Hud", new[] { "HUD depth", "Where the HUD floats (masks, silk, rosaries, tools): 1 halfway towards you, 0 on the screen, −1 at infinity." } },
            { "Profundidad.Ui", new[] { "UI depth", "Depth of on-screen notices and texts (items picked up, messages): 1 halfway towards you, 0 on the screen, −1 at infinity." } },
            { "Profundidad.Menus", new[] { "Menu depth", "Depth of the inventory, map, shop, pause and title menu: 1 halfway towards you, 0 on the screen, −1 at infinity." } },
            { "Profundidad.HudSize", new[] { "HUD size", "Makes the corner HUD (masks, silk, rosaries, tools) bigger or smaller, towards the inside of the screen." } },
            { "Profundidad.Text", new[] { "Text depth", "Dialogue, in-world signs (\"ASCEND\") and area and character names. With \"Texts follow the scene\": how much closer to you than what is under them. Otherwise they follow the play plane (where Hornet is): 0 at Hornet's distance, positive a bit closer to you, negative further away." } },
            { "Profundidad.DialogSize", new[] { "Dialogue size", "Makes dialogue boxes (also yes/no boxes and memory messages) bigger or smaller, from the top centre of the screen." } },
            { "Profundidad.DialogLower", new[] { "Lower dialogue", "Moves dialogue boxes down the screen, as a fraction of its height, so you can read them without looking up." } },
            { "Profundidad.HudInset", new[] { "Move HUD inwards", "Moves the corner HUD towards the centre of the screen so it stays in view and is easier to read." } },
            { "Profundidad.EyeProjection", new[] { "Per-eye projection", "The game's main camera (tk2d) rebuilt its projection on every draw and removed each eye's one: the play plane and everything in front came out far in front of the screen, perspective had no effect, and texts and the HUD, placed with the correct maths, ended up behind the scene. On keeps each eye's projection. Off, as before (to compare): the depth of everything changes a lot." } },
            { "Profundidad.TextScene", new[] { "Texts follow the scene", "Every text (in-world signs like \"SPEAK\" or \"ASCEND\", area names, messages, notices and dialogue) is seen a little in front of the nearest thing under it, and the signs of a character or object at its same distance. Texts are drawn on top of everything: if their depth leaves them behind what they cover, the eyes cannot fuse them and they are very hard to focus. Takes priority over \"Texts without depth\"." } },
            { "Profundidad.TextMinDistance", new[] { "Texts: minimum distance", "With \"Texts follow the scene\", the closest to you a text can be seen, in metres, even if what is under it comes out further (for example foreground plants with a lot of near depth). It never goes beyond 60% of the screen distance." } },
            { "Profundidad.TextFlat", new[] { "Texts without depth", "Removes all depth from texts: dialogues, in-world signs (\"ASCEND\"), area names, memory and needle messages and notices are seen on the screen plane, the same in both eyes, without the text depth adjustment and without the HUD relief. Only with \"Texts follow the scene\" off." } },
            { "Profundidad.HudRelief", new[] { "HUD and inventory relief", "Experimental. Gives volume inside the HUD and above all the inventory: each piece comes towards you as far as the game itself places it in front (backgrounds behind; icons, cursor and texts in front). The graphics card does it while drawing each eye, like near depth, without moving anything in the game. Groups not in view and full-screen backgrounds do not change. The first time it is turned on, restart the game." } },
            { "Profundidad.Flat", new[] { "2D mode (F6)", "Turns off 3D and head tracking: the picture looks flat on the screen. F6 switches it on and off at any time." } },
            { "Profundidad.AutoConvergence", new[] { "Automatic convergence", "With automatic depth: besides the 3D strength, places the screen in each room so the nearest things are seen at the distance below and the farthest background at 90% of the limit. Each room then uses the whole comfortable range, in front and behind. While it is on, \"Pop-out\" is not used." } },
            { "Profundidad.NearTarget", new[] { "Nearest at", "With automatic convergence: how far from your eyes the nearest things of each room are seen (the plants and rocks in front). Less is more 3D and more effort for the eyes." } },
            { "Profundidad.Perspective", new[] { "Perspective", "Brings your eyes closer to the gameplay plane and widens the field of view so the framing doesn't change: near things come out more and get bigger, and the background moves away. 100% as before. With \"Pull camera back\" at 130%, 130% here is the game's own perspective; higher is stronger than the game's. A bit more far background is visible at the sides." } },
            { "Profundidad.NearBoost", new[] { "Near depth", "Experimental. Gives more separation between the eyes to what is in front of the gameplay plane (plants and rocks in the foreground), more the closer it is, without changing anything in the game or the draw order: the graphics card does it while drawing each eye. 0% off; 100% doubles the separation of the nearest things (up to 500%, which multiplies it by 6). The first time it is turned on, restart the game so it reaches everything." } },
            { "Profundidad.Shadow", new[] { "Depth shadow", "Experimental. Hornet, enemies, the ground of the gameplay plane and the foreground cast a dark, slightly soft shadow on what is behind them, a little down and to the right and deeper than them, so it is easier to tell what is in front. The graphics card draws it just before each object, without moving anything in the game or changing the draw order. Only objects with normal transparency cast it (not glows or light effects). 0% off. The first time it is turned on, restart the game." } },
            { "Profundidad.ShadowOffset", new[] { "Shadow: offset", "How far the shadow is from what casts it, downwards (and a bit less to the right), in game units (Hornet is about 2 tall). More shows more shadow and makes the object look further from the background." } },
            { "Profundidad.ShadowGap", new[] { "Shadow: distance behind", "How deep behind what casts it the shadow is seen, in game units. 0 keeps it on the object; more pushes it towards the background." } },
            { "Profundidad.ShadowFollow", new[] { "Shadow: follows the light", "The shadow points away from where the light of the picture comes from (the area brighter than the average), instead of always down and to the right. It changes slowly so flashes don't move it. If the picture has no clear bright area, it goes back to the fixed direction. 0% always down and to the right." } },
            { "Profundidad.MapRelief", new[] { "Map relief", "Experimental. On the map (the quick map and the inventory one) rooms stay at the back, area names a bit in front and icons (markers, benches, where Hornet is) further in front. The map is drawn again for each eye with its pieces shifted, then left as it was. 0% flat, as the game draws it." } },
            { "Profundidad.BackgroundDepth", new[] { "Background depth", "Depth of the far (blurred) background relative to the gameplay plane: 100% is the same, higher pushes it away, lower brings it closer to the screen. With automatic depth the background stays as far and the rest changes: lower (e.g. 80%) gives more 3D to the play area and the foreground." } },
            { "Profundidad.MonoCinematics", new[] { "2D cutscenes", "Shows cutscene videos flat, without 3D, centred on the screen." } },

            { "Head tracking.Scale", new[] { "Head tracking scale", "How many game units the camera moves for each metre you move your head (about 7 is natural with the default screen). 0 leaves only the 3D of the two eyes, without your head moving the scene." } },
            { "Head tracking.Smoothing", new[] { "Smoothing", "Smooths the head movements that reach the camera. 0 is immediate; high values add delay." } },
            { "Head tracking.FollowTime", new[] { "Follow time", "In Follow mode, how long the screen takes to move back in front of you (seconds). Lower sticks it to your head and removes parallax." } },
            { "Head tracking.ClampToRoom", new[] { "Keep inside the room", "Stops head tracking from showing what lies beyond the edges of the game room." } },

            { "Imagen.Resolution", new[] { "Resolution", "1 matches the headset pixel density on the screen. Higher costs performance." } },
            { "Imagen.Sharpen", new[] { "Sharpening", "Sharpening filter (CAS-like). Too high looks harsh." } },
            { "Imagen.Picture", new[] { "Picture mode", "Auto: Steady. Steady is more stable when turning your head; Panel may look slightly sharper but stutters on SteamVR." } },
            { "Imagen.Surround", new[] { "Surroundings", "What you see around the screen: black, green (passthrough via Virtual Desktop chroma key) or transparent." } },
            { "Imagen.Brightness", new[] { "Brightness", "Brightness of the picture in the headset (the monitor does not change). Steady picture mode only." } },
            { "Imagen.Contrast", new[] { "Contrast", "Contrast of the picture in the headset. Useful if black looks grey (LCD) or the picture looks dull. Steady only." } },
            { "Imagen.Saturation", new[] { "Saturation", "Colour intensity in the headset: 0 black and white, 100% as the game. Steady only." } },
            { "Imagen.RefreshRate", new[] { "Headset refresh rate", "Hz the headset, and with it the game, runs at. Auto keeps SteamVR's. If your PC cannot keep up (missed frames in Performance), lower it to 90 or 72. If the headset does not offer that rate, the closest one is used." } },
            { "Imagen.MonitorMirror", new[] { "Monitor: copy of the headset", "While you play in VR, the game is not drawn separately for the monitor: the monitor shows the left eye picture. Saves about 1 ms of CPU and another of GPU every frame. Off, the monitor shows the game as always." } },
            { "Imagen.CatchUp", new[] { "Headset pacing", "Game time advances exactly as much as the headset picture: smoother motion. If the PC misses a frame, the game catches up on the next one and never goes into slow motion." } },
            { "Imagen.Perf", new[] { "Performance", "Frames per second sent to the headset, headset frames missed in the last 5 s and how long the PC takes to draw the eyes. Rates the headset offers at the end." } },

            { "Sala.Room", new[] { "Environment", "None: the screen floats in the Surroundings colour. Dark room: a dark glossy floor under the screen that reflects the picture, heavily blurred, and catches the ambient light. Room with walls: also a wall behind the screen and one on each side, dark, lit by the game's colours like a cinema. Steady picture mode only." } },
            { "Sala.WallGap", new[] { "Wall distance", "With «Room with walls»: distance from the screen edges to the side walls. Further away, the room feels roomier." } },
            { "Partículas.Count", new[] { "Amount", "How many motes there are at once." } },
            { "Partículas.Size", new[] { "Size", "Size of the motes: 100% is 1 to 3 cm." } },
            { "Partículas.Speed", new[] { "Speed", "How fast they float and rise. 0% keeps them still." } },
            { "Partículas.Spread", new[] { "Reach", "0%: only between you and the screen. 100%: all over the room, up to 4 m to the sides, above and behind you, dimmer the further from the screen. With a lot of reach, raise the amount." } },
            { "Partículas.Sparks", new[] { "Hit sparks", "When you hit an enemy, or get hit, sparks fly from that point of the screen towards you (red if it is your damage). They work even with «Floating particles» at 0%. Steady picture mode only." } },
            { "Partículas.Bursts", new[] { "Game bursts", "A slow burst of light rising when you heal (white), pick up an item (golden) and rest on a bench (warm). Steady picture mode only." } },
            { "Partículas.BurstTest", new[] { "Test bursts", "With VR active, fires some sparks from the centre of the screen and a healing burst to one side, to see how they look without finding an enemy.", "Test" } },
            { "Partículas.HeadReact", new[] { "Head reaction", "When you move your head quickly, nearby motes move aside and get dragged along, as if you moved the air, and slowly come back." } },
            { "Partículas.Themed", new[] { "By area", "The motes change with the colours of the scene: embers rising in warm or red areas, ash or snow falling in cold or pale areas, slow spores in green areas, and dust elsewhere. They change gradually." } },
            { "Partículas.Bokeh", new[] { "Close blur", "Motes closer than 60 cm to your eyes look bigger, softer and dimmer, as if out of focus in a camera." } },
            { "Partículas.Flash", new[] { "Flashes", "When the picture suddenly brightens (hits, explosions, flashes), the motes glow for a moment." } },
            { "Sala.Haze", new[] { "Mist", "A low mist slowly moving along the floor, lit by the screen's colours. Goes well with the dark room or the room with walls. 0% off. Steady picture mode only." } },
            { "Sala.Particles", new[] { "Floating particles", "Dust motes floating between you and the screen, lit by the game's colours. They give a depth reference in the space. 0% off. Steady picture mode only." } },
            { "Sala.Reflection", new[] { "Floor reflection", "How much the screen is reflected on the room floor." } },
            { "Sala.Sharpness", new[] { "Reflection sharpness", "Low: a very blurred reflection, like a matte floor. High: almost a mirror." } },
            { "Sala.EyeHeight", new[] { "Eye height above the floor", "Where the virtual floor is: about 1.2 m seated, 1.6 m standing, less if you play reclined. Measured from the last recentre." } },

            { "Desarrollo.VrStatus", new[] { "VR status", "OpenXR status. If it fails, the reason shows here after pressing VR, and in BepInEx/LogOutput.log." } },
            { "Profundidad.Punch", new[] { "Hit punch", "When you hit an enemy (lightly) or take damage (strongly), the scene jumps closer for an instant and goes back, like an impact. It doesn't change anything in the game. 0 % turns it off." } },
            { "Head tracking.Vignette", new[] { "Comfort vignette", "When the game camera moves very fast (long falls, fast travel), darkens the edges of the picture and clears them when it stops. Helps if you get motion sick. 0 % turns it off." } },
            { "Sala.Mood", new[] { "Room reacts", "The room light changes with the game: during cutscenes the room darkens and the ambient light gets stronger, resting at a bench makes it warmer, and taking damage makes it flash red. Visible with \"Environment\", the mist or the ambient light. Steady picture mode only. 0 % keeps it still." } },
            { "Head tracking.ComfortTest", new[] { "Test punch and vignette", "With VR on: darkens the edges for 2.5 s, gives two punches and saves an eye capture in SilksongVR_Debug/ to check they are drawn.", "Test" } },
            { "Head tracking.Lean", new[] { "Lean in to peek", "Small movements work as usual; the more you lean towards the screen, the more the scene moves (up to three times at 100 %), so you can peek around corners without the scene moving too much the rest of the time." } },
            { "Desarrollo.AutoStart", new[] { "Start VR with the game", "Starts VR on its own when the game opens, without pressing \"VR\". Needs SteamVR (or Virtual Desktop) running." } },
            { "Desarrollo.VrTest", new[] { "VR", "Starts or stops VR: the game in 3D inside the headset. Needs SteamVR (or Virtual Desktop) running and the headset on. The game keeps showing on the monitor too.", "Start / stop" } },
            { "Desarrollo.TestPattern", new[] { "Test pattern", "Sends the Phase 4 pattern to the headset (red to the left eye, blue to the right, white mark at the top left) instead of the game." } },
            { "Desarrollo.FlipY", new[] { "Flip picture vertically", "If the picture is upside down in the headset (with the pattern: the white mark at the bottom), change this option." } },
            { "Desarrollo.MenuFlip", new[] { "Flip menu in the headset", "If this menu is upside down in the headset (and the game is not), change this option." } },
            { "Desarrollo.EyeCapture", new[] { "Eye capture (F11)", "With VR active, saves each eye's picture (and the menu, if open) to SilksongVR_Debug/ for review.", "Capture" } },
            { "Desarrollo.Burst", new[] { "Capture burst (F9)", "With VR active, saves the left eye every 3 frames for about 2 seconds (24 images). Press it just before opening or closing the inventory.", "Capture" } },
            { "Desarrollo.Dump", new[] { "Diagnostic dump (F12)", "Writes cameras, canvases, sorting layers and the Z distribution of the scene to SilksongVR_Debug/ next to the game.", "Dump" } },
            { "Desarrollo.DebugHud", new[] { "Debug HUD (F10)", "Shows FPS, scene, main camera data and timeScale in a corner; with VR active also the VR status and performance, and it shows inside the headset." } },
            { "Desarrollo.ParallaxTest", new[] { "Parallax test", "Moves the main camera along X only while drawing. If background and foreground move differently, real stereo will work. Leave it at 0 to play." } },
            { "Desarrollo.ParallaxWobble", new[] { "Alternate test side", "With the parallax test on, switches sides every half second (like one eye and the other) to see the depth better." } },
            { "Desarrollo.VerboseLog", new[] { "Detailed log", "Writes more information to BepInEx/LogOutput.log. Useful to report bugs." } },

            { "Menú.Size", new[] { "Menu size", "Makes the menu bigger or smaller." } },
            { "Menú.Height", new[] { "Menu height", "Moves the menu up or down." } },
            { "Menú.PauseGame", new[] { "Pause while open", "Stops the game while the mod menu is open." } },
            { "Menú.OpenKey", new[] { "Menu key", "Key that opens and closes this menu. On a controller, hold L3+R3." } },
            { "Menú.Sounds", new[] { "Sounds", "Sounds of this menu when moving, changing values, opening and closing: 0 off, 1 low, 2 medium, 3 high. A low tone warns that a value is already at its limit." } },
            { "Menú.Language", new[] { "Language", "Language of this menu. By default, Windows' language." } },
            { "Menú.Reset", new[] { "Reset values", "Puts every option in every tab back to its default value.", "Reset" } },

            { "Profundidad.Comfort", new[] { "Background comfort", "How much the farthest background is separated compared with the comfortable limit, live: 100% is the point where your eyes would have to look outwards. Raise the depth until it nears «at the limit» for the most comfortable 3D." } },
            { "Head tracking.TurnParallax", new[] { "Turn parallax", "When you turn your head, the scene also shifts a little, as if you moved it to that side: you look «around» what is in front of you. 0% only gives the natural parallax of moving your head." } },
            { "Profundidad.AutoDepth", new[] { "Automatic depth per room", "Experimental. When entering each room it measures how far its background goes and sets the 3D so it reaches 90% of the comfortable limit: shallow rooms gain volume and very deep ones do not tire your eyes. While on, «3D depth» is not used («Background depth» is)." } },
            { "Profundidad.FloatingWindow", new[] { "Floating window", "Experimental. As in 3D cinema: masks a strip of the left edge in the left eye and of the right edge in the right eye, as wide as the separation of the nearest foreground. Things that pop out of the screen and are cut by the edge no longer clash with the frame, and the edge looks as close. 100% is the exact width; the HUD is not masked." } },
            { "Stage.FollowStyle", new[] { "Follow style", "In Follow mode. Smooth: the screen always drifts back in front of you. In steps: it stays still until you turn more than 25° or move more than 35 cm, and then it moves back in front of you." } },
            { "Imagen.SpeedTest", new[] { "Speed test", "Compares 10 s of game time with the real clock: with headset pacing it should read 100%. Close the menu and play normally meanwhile (without pausing).", "Test" } },
            { "Desarrollo.Platform", new[] { "System", "Where the game runs: Windows, or Proton/Wine on Linux (Steam Deck, Steam Frame without a PC). The CPU and GPU are also in BepInEx/LogOutput.log." } },
            { "Imagen.CostTest", new[] { "Measure what costs most", "During a game, with the menu closed and standing still in a room: tries each expensive option for about 5 s (shadow, near depth, HUD relief, HUD, shared background, 2D) and writes the frames per second of each to BepInEx/LogOutput.log. It only changes values while measuring; your settings are not touched.", "Measure" } },
            { "Imagen.SharedHud", new[] { "HUD shared between eyes", "During play, the HUD (health, silk, texts) is drawn only once and the headset puts it in each eye at the HUD depth. Saves a lot of CPU (5 to 9 ms per frame on the headset without a PC). In exchange the whole HUD sits at one depth, without layers or relief, and with «Monitor: headset copy» the monitor shows it without the HUD. Menus, inventory and map stay as always. Needs the Steady picture mode (the default). On by default on the Steam Frame without a PC and off everywhere else." } },
            { "Imagen.ShareLayers", new[] { "Background shared between eyes", "Draws the far blurred background and the darkness once for both eyes instead of once per eye, and shifts it for each eye by its depth. Saves CPU (a lot on the headset without a PC); the background becomes a flat sheet at its distance instead of having its own relief, which is barely noticeable since it is blurred. On by default on the Steam Frame without a PC and off everywhere else." } },
            { "Imagen.LowPower", new[] { "Low power (headset without PC)", "For playing on the headset itself (Steam Frame without a PC) or on a modest PC: resolution at 75 %, 72 Hz, no sharpening, no surroundings, ambient light, haze or particles, and the background and HUD shared between eyes. Screen and depth stay as they are. Save your settings to a profile first if you want to go back to them.", "Apply" } },
            { "Desarrollo.Conflicts", new[] { "Conflicting mods", "Other mods that also move the camera (Sterallax6DOF, DebugMod) and can break the stereo. If any shows up, disable it to play in VR." } },
            { "Desarrollo.EyeEquality", new[] { "Eye equality test", "With VR active, draws one frame with both eyes at the same point and compares the pictures. They should match; if not, something in the game changes between one eye's render and the other's.", "Test" } },
            { "Atajos.Keyboard", new[] { "Keyboard shortcuts", "Quick keys to change options without opening the menu (Sterallax style). Each press is one step and shows the new value. Keys are changed in the .cfg, Atajos section." } },
            { "Atajos.Pad", new[] { "Controller shortcuts while paused", "With the game paused or on the main menu: LT switches between Follow and Lock, RT recentres." } },
            { "Atajos.KeyDistance", new[] { "Screen distance", "Lower / raise «Screen distance»." } },
            { "Atajos.KeyWidth", new[] { "Screen width", "Lower / raise «Screen width»." } },
            { "Atajos.KeyScale", new[] { "Head tracking scale", "Lower / raise «Head tracking scale»." } },
            { "Atajos.KeyDepth", new[] { "3D depth", "Lower / raise «3D depth»." } },
            { "Atajos.KeyHud", new[] { "HUD depth", "Lower / raise «HUD depth»." } },
            { "Atajos.KeyMenus", new[] { "Menu depth", "Lower / raise «Menu depth»." } },
            { "Atajos.KeyOthers", new[] { "Others", "F6 toggles 2D mode, Num5 switches between Follow and Lock, Num0 or Home recentre (on the controller, LB+RB for 1 s). L3+R3 or the menu key open this menu." } },
        };

        static readonly Dictionary<string, string> values = new Dictionary<string, string>
        {
            { "Sí", "Yes" }, { "No", "No" }, { "Personalizado", "Custom" }, { "Pantalla grande", "Big screen" }, { "Cine", "Cinema" }, { "Inmersivo", "Immersive" },
            { "Ninguno", "None" }, { "Sala oscura", "Dark room" }, { "Sala con paredes", "Room with walls" }, { "Al cargar", "On load" }, { "Al alejarte", "When away" },
            { "Fácil", "Easy" }, { "Medio", "Medium" }, { "Avanzado", "Advanced" },
            { "Ambos", "Both" }, { "Suave", "Smooth" }, { "Por pasos", "In steps" }, { "Black", "Black" }, { "Green", "Green" }, { "Transparent", "Transparent" },
        };

        // Textos sueltos del menú y del estado.
        static readonly Dictionary<string, string> texts = new Dictionary<string, string>
        {
            { "Fase", "Phase" },
            { "vacío", "empty" }, { "guardado el", "saved on" }, { "guardado", "saved" }, { "cargado", "loaded" }, { "Perfil propio", "My profile" },
            { "No se pudo guardar el perfil", "Could not save the profile" }, { "No se pudo cargar el perfil", "Could not load the profile" },
            { "Asistente", "Wizard" }, { "Bienvenida", "Welcome" }, { "Pantalla", "Screen" }, { "Profundidad", "Depth" }, { "HUD y textos", "HUD and text" },
            { "Confort", "Comfort" }, { "Listo", "Done" },
            { "El asistente seguirá al entrar en una partida", "The wizard will continue once you are in a game" },
            { "Los demás pasos (profundidad, HUD y confort) se ajustan viendo el juego: se abren solos al llevar 3 s en una partida.",
              "The other steps (depth, HUD and comfort) are set while watching the game: they open by themselves after 3 s in a game." },
            { "↑↓ elegir   ←→ cambiar   Enter/A aceptar   LB/RB o RePág/AvPág paso anterior o siguiente   Esc/B cerrar el asistente",
              "↑↓ select   ←→ change   Enter/A accept   LB/RB or PgUp/PgDn previous or next step   Esc/B close the wizard" },
            { "Este asistente te ayuda a colocar la pantalla y ajustar el 3D en unos pasos. ←→ cambia cada valor, LB/RB pasan de paso y B lo cierra. Siéntate cómodo, mira al frente y pulsa «Recentrar».",
              "This wizard helps you place the screen and set the 3D in a few steps. ←→ changes each value, LB/RB move between steps and B closes it. Sit comfortably, look straight ahead and press Recentre." },
            { "Elige un perfil o ajusta distancia y ancho hasta ver la imagen entera sin girar la cabeza. Más lejos y más grande se parece a un cine; más cerca y pequeña, a un diorama.",
              "Pick a preset or adjust distance and width until you see the whole picture without turning your head. Further and bigger feels like a cinema; closer and smaller, like a diorama." },
            { "Con un fondo lejano a la vista, sube «Profundidad 3D» hasta que «Comodidad del fondo» diga «al límite» y baja un paso. Si algo se ve doble o te cansa la vista, baja más.",
              "With a distant background in view, raise 3D depth until Background comfort says \"at the limit\" and go back one step. If anything looks double or tires your eyes, go lower." },
            { "Ajusta el HUD de las esquinas para leerlo sin esfuerzo: su tamaño y su profundidad (0 sobre la pantalla, más alto más cerca de ti). Los diálogos también se pueden encoger.",
              "Set the corner HUD so you can read it without effort: its size and its depth (0 on the screen, higher closer to you). Dialogues can be made smaller too." },
            { "Si te mareas con los movimientos rápidos, sube la viñeta. El empujón acerca la escena un instante con los golpes; a 0 % no lo hace. «Probar» enseña los dos.",
              "If fast movement makes you dizzy, raise the vignette. The punch brings the scene closer for an instant on hits; at 0% it doesn't. Test shows both." },
            { "Ya está. Con el nivel del menú en Medio o Avanzado ves más opciones en cada pestaña. Este asistente se puede volver a abrir en General → Asistente.",
              "All set. With the menu level on Medium or Advanced you see more options in each tab. You can open this wizard again in General → Wizard." },
            { "pendiente", "Not active yet: it will apply in Phase {0}." },
            { "pie", "↑↓ select   ←→ change   Enter/A accept   Del/Y default   PgUp/PgDn or LB/RB tabs   Esc/B close   {0} or L3+R3 open/close" },
            { "Restablecer", "Reset" }, { "¿Seguro? Otra vez", "Sure? Press again" }, { "deshecho", "undone" },
            { "ya tiene su valor por defecto", "already at its default" }, { "por defecto", "by default" },
            { "Y o Supr otra vez lo deshace.", "Y or Del again undoes it." }, { "opciones a su valor por defecto", "options back to default" }, { "opción a su valor por defecto", "option back to default" },
            { "Apagado", "Off" }, { "Falló (ver descripción)", "Failed (see description)" }, { "Arrancando…", "Starting…" }, { "Estado", "State" },
            { "perdidos", "missed" }, { "ojos", "eyes" }, { "casco", "headset" },
            { "Recentrado", "Recentred" }, { "Ráfaga de prueba", "Test burst" }, { "Prueba de empujón y viñeta", "Punch and vignette test" }, { "cómodo", "comfortable" }, { "al límite", "at the limit" }, { "los ojos divergen", "eyes diverge" }, { "recentrar", "recentre" }, { "Ninguno", "None" }, { "La VR no está activa", "VR is not active" },
            { "Igualdad de ojos: no se dibujó el juego", "Eye equality: the game was not drawn" }, { "Igualdad de ojos", "Eye equality" },
            { "de píxeles distintos", "of pixels differ" }, { "Mods en conflicto", "Conflicting mods" }, { "Proton: sin PC, prueba Rendimiento → Bajo consumo", "Proton: without a PC, try Performance → Low power" }, { "Bajo consumo aplicado", "Low power applied" },
            { "Prueba de velocidad: el juego está en pausa", "Speed test: the game is paused" },
            { "La medición ya está en marcha", "The measurement is already running" },
            { "Medición: entra en una partida con la VR activa", "Measurement: start a game with VR on" },
            { "Medición: cierra el menú y quédate quieto en la sala", "Measurement: close the menu and stand still in the room" },
            { "Midiendo", "Measuring" }, { "Medición terminada: resultados en el registro", "Measurement finished: results in the log" },
            { "como lo tienes", "as you have it" }, { "como lo tienes (otra vez)", "as you have it (again)" },
            { "sin sombra de profundidad", "without depth shadow" }, { "sin profundidad de lo cercano", "without near depth" },
            { "sin relieve del HUD", "without HUD relief" }, { "sin HUD (solo para medir)", "without HUD (only to measure)" },
            { "fondo dibujado por ojo", "background drawn per eye" }, { "fondo compartido entre ojos", "background shared between eyes" },
            { "en 2D (un solo ojo)", "in 2D (one eye)" }, { "HUD por ojo", "HUD per eye" }, { "HUD compartido entre ojos", "HUD shared between eyes" },
            { "sin sombra, profundidad de lo cercano ni relieve", "without shadow, near depth or relief" },
            { "Prueba de velocidad: 10 s… (cierra el menú)", "Speed test: 10 s… (close the menu)" }, { "Velocidad del juego", "Game speed" },
        };

        static string Row(Setting s, int i)
        {
            if (!English) return null;
            return rows.TryGetValue(s.Tab + "." + s.Key, out var t) && t.Length > i ? t[i] : null;
        }

        public static string Tab(string tab) => English && tabs.TryGetValue(tab, out var t) ? t : tab;
        public static string Label(Setting s) => Row(s, 0) ?? s.Label;
        public static string Desc(Setting s) => Row(s, 1) ?? s.Description;

        public static string Value(Setting s)
        {
            if (!English) return s.Display;
            if (s is ActionSetting) return Row(s, 2) ?? T(s.Display);
            return values.TryGetValue(s.Display, out var v) ? v : s.Display;
        }

        // Texto suelto: la clave es el texto en español.
        public static string T(string spanish) => English && texts.TryGetValue(spanish, out var t) ? t : spanish;
        public static string Pending(int phase) => English ? string.Format(texts["pendiente"], phase) : "Todavía no tiene efecto: se aplicará en la Fase " + phase + ".";
        public static string Footer(string key) => English ? string.Format(texts["pie"], key)
            : "↑↓ elegir   ←→ cambiar   Enter/A aceptar   Supr/Y por defecto   RePág/AvPág o LB/RB pestañas   Esc/B cerrar   " + key + " o L3+R3 abrir/cerrar";
    }
}
