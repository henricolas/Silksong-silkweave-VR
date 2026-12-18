using System;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    [BepInPlugin(Guid, "SilksongVR", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "silksongvr.mod";
        public const string Version = "1.0.0";
        // Nombre que ve el jugador. El interno (Guid, carpeta del plugin, archivos de ajustes) sigue siendo SilksongVR.
        public const string DisplayName = "Silkweave VR";

        internal static BepInEx.Logging.ManualLogSource Log;

        MenuUI menu;
        Diagnostics diagnostics;
        internal static XrRig Rig;

        void Awake()
        {
            Log = Logger;
            Settings.Init(Config);
            RegisterSettings();

            diagnostics = gameObject.AddComponent<Diagnostics>();
            diagnostics.ShowHud = Settings.Get<BoolSetting>("Desarrollo.DebugHud");
            diagnostics.ParallaxTest = Settings.Get<FloatSetting>("Desarrollo.ParallaxTest");
            diagnostics.ParallaxWobble = Settings.Get<BoolSetting>("Desarrollo.ParallaxWobble");

            menu = gameObject.AddComponent<MenuUI>();
            menu.Version = Version;
            menu.Size = Settings.Get<FloatSetting>("Menú.Size");
            menu.Height = Settings.Get<FloatSetting>("Menú.Height");
            menu.PauseGame = Settings.Get<BoolSetting>("Menú.PauseGame");
            menu.Sounds = Settings.Get<IntSetting>("Menú.Sounds");
            menu.Level = Settings.Get<ChoiceSetting>("Menú.Level");
            menu.WizardDone = Settings.BindRaw("Menú", "WizardDone", false, "El asistente de primera vez ya se abrió (false lo vuelve a abrir al ponerte el casco).");

            RoomDepth.Hook();
            Rig = gameObject.AddComponent<XrRig>();
            Rig.PluginDir = System.IO.Path.GetDirectoryName(Info.Location);
            Rig.Distance = Settings.Get<FloatSetting>("Stage.Distance");
            Rig.Width = Settings.Get<FloatSetting>("Stage.Width");
            Rig.Sharpen = Settings.Get<FloatSetting>("Imagen.Sharpen");
            Rig.Picture = Settings.Get<ChoiceSetting>("Imagen.Picture");
            Rig.Surround = Settings.Get<ChoiceSetting>("Imagen.Surround");
            Rig.FlipY = Settings.Get<BoolSetting>("Desarrollo.FlipY");
            Rig.Depth = Settings.Get<FloatSetting>("Stage.Depth");
            Rig.PopOut = Settings.Get<FloatSetting>("Stage.PopOut");
            Rig.Intensity = Settings.Get<FloatSetting>("Profundidad.Intensity");
            Rig.Resolution = Settings.Get<FloatSetting>("Imagen.Resolution");
            Rig.TestPattern = Settings.Get<BoolSetting>("Desarrollo.TestPattern");
            Rig.FlipMenu = Settings.Get<BoolSetting>("Desarrollo.MenuFlip");
            Rig.HeadScale = Settings.Get<FloatSetting>("Head tracking.Scale");
            Rig.LimitDivergence = Settings.Get<BoolSetting>("Profundidad.LimitDivergence");
            Rig.Smoothing = Settings.Get<FloatSetting>("Head tracking.Smoothing");
            Rig.FollowTime = Settings.Get<FloatSetting>("Head tracking.FollowTime");
            Rig.ScreenMode = Settings.Get<ChoiceSetting>("Stage.ScreenMode");
            Rig.FollowStyle = Settings.Get<ChoiceSetting>("Stage.FollowStyle");
            Shortcuts.Keyboard = Settings.Get<BoolSetting>("Atajos.Keyboard");
            Shortcuts.Pad = Settings.Get<BoolSetting>("Atajos.Pad");
            Rig.ClampToRoom = Settings.Get<BoolSetting>("Head tracking.ClampToRoom");
            Rig.HudDepth = Settings.Get<FloatSetting>("Profundidad.Hud");
            Rig.UiDepth = Settings.Get<FloatSetting>("Profundidad.Ui");
            Rig.MenuDepth = Settings.Get<FloatSetting>("Profundidad.Menus");
            Rig.MonoCinematics = Settings.Get<BoolSetting>("Profundidad.MonoCinematics");
            Rig.RefreshRate = Settings.Get<ChoiceSetting>("Imagen.RefreshRate");
            Rig.CatchUp = Settings.Get<BoolSetting>("Imagen.CatchUp");
            Rig.Tilt = Settings.Get<FloatSetting>("Stage.Tilt");
            Rig.SoftEdge = Settings.Get<FloatSetting>("Stage.SoftEdge");
            Rig.Brightness = Settings.Get<FloatSetting>("Imagen.Brightness");
            Rig.Contrast = Settings.Get<FloatSetting>("Imagen.Contrast");
            Rig.Saturation = Settings.Get<FloatSetting>("Imagen.Saturation");
            Rig.HudSize = Settings.Get<FloatSetting>("Profundidad.HudSize");
            Rig.HudInset = Settings.Get<FloatSetting>("Profundidad.HudInset");
            Rig.TextDepth = Settings.Get<FloatSetting>("Profundidad.Text");
            Rig.DialogSize = Settings.Get<FloatSetting>("Profundidad.DialogSize");
            Rig.DialogLower = Settings.Get<FloatSetting>("Profundidad.DialogLower");
            Rig.Curve = Settings.Get<FloatSetting>("Stage.Curve");
            Rig.Glow = Settings.Get<FloatSetting>("Stage.Glow");
            Rig.GlowSize = Settings.Get<FloatSetting>("Stage.GlowSize");
            Rig.CinemaScale = Settings.Get<FloatSetting>("Stage.CinemaScale");
            Rig.Height = Settings.Get<FloatSetting>("Stage.Height");
            Rig.Room = Settings.Get<ChoiceSetting>("Sala.Room");
            Rig.RoomReflection = Settings.Get<FloatSetting>("Sala.Reflection");
            Rig.RoomSharpness = Settings.Get<FloatSetting>("Sala.Sharpness");
            Rig.FloorEyeHeight = Settings.Get<FloatSetting>("Sala.EyeHeight");
            Rig.CameraZoom = Settings.Get<FloatSetting>("Stage.CameraZoom");
            Rig.AutoRecenter = Settings.Get<ChoiceSetting>("Stage.AutoRecenter");
            Rig.Flat = Settings.Get<BoolSetting>("Profundidad.Flat");
            Rig.ShareLayers = Settings.Get<BoolSetting>("Imagen.ShareLayers");
            Rig.SharedHud = Settings.Get<BoolSetting>("Imagen.SharedHud");
            Rig.BackgroundDepth = Settings.Get<FloatSetting>("Profundidad.BackgroundDepth");
            Rig.GlowBlur = Settings.Get<FloatSetting>("Stage.GlowBlur");
            Rig.InventoryCloser = Settings.Get<FloatSetting>("Stage.InventoryCloser");
            Rig.Menu = menu;
            Rig.Diag = diagnostics;
            foreach (var s in new Setting[] { Rig.Distance, Rig.Width, Rig.Sharpen, Rig.Picture, Rig.Surround, Rig.Depth, Rig.PopOut, Rig.Intensity, Rig.Resolution, Rig.HeadScale, Rig.LimitDivergence, Rig.ClampToRoom, Rig.HudDepth, Rig.UiDepth, Rig.MenuDepth, Rig.MonoCinematics, Rig.RefreshRate,
                Rig.Tilt, Rig.SoftEdge, Rig.Brightness, Rig.Contrast, Rig.Saturation, Rig.HudSize, Rig.HudInset, Rig.TextDepth, Rig.DialogSize, Rig.DialogLower, Rig.Curve, Rig.Glow, Rig.GlowSize, Rig.GlowBlur,
                Rig.Height, Rig.Flat, Rig.BackgroundDepth, Rig.CameraZoom, Rig.Room, Rig.RoomReflection, Rig.FloorEyeHeight, Rig.RoomSharpness, Rig.ShareLayers, Rig.SharedHud })
                s.Changed += Rig.ApplyStage;

            SetUpPresets();

            var key = Settings.Get<ChoiceSetting>("Menú.OpenKey");
            ApplyMenuKey(key);
            key.Changed += () => ApplyMenuKey(key);

            // Sin parches todavía; la instancia queda lista para las fases siguientes.
            var harmony = new Harmony(Guid);
            harmony.PatchAll(typeof(Plugin).Assembly);
            var patched = new List<string>();
            foreach (var m in harmony.GetPatchedMethods()) patched.Add(m.DeclaringType?.Name + "." + m.Name);
            Log.LogInfo("Parches de Harmony: " + string.Join(", ", patched.ToArray()));

            // Que el componente sobreviva a los cambios de escena.
            gameObject.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(gameObject);

            Settings.SaveNow(force: true);
            Log.LogInfo(DisplayName + " " + Version + " cargado. Unity " + Application.unityVersion + ", " + IntPtr.Size * 8 + " bits. "
                + "Insert o L3+R3 abre el menú, F10 HUD de depuración, F12 volcado.");
            Log.LogInfo("Sistema: " + Platform.Describe());
        }

        // Fase 10: lo que más cuesta dibujar, apagado o al mínimo, para el Steam Frame sin PC (Proton y FEX en un chip de móvil).
        static void ApplyLowPower()
        {
            void F(string k, float v) { var s = Settings.Get<FloatSetting>(k); if (s != null) s.Value = v; }
            void C(string k, string v) { var s = Settings.Get<ChoiceSetting>(k); int i = s == null ? -1 : Array.IndexOf(s.Options, v); if (i >= 0) s.Index = i; }
            F("Imagen.Resolution", 0.75f);
            C("Imagen.RefreshRate", "72");
            F("Imagen.Sharpen", 0f);
            C("Sala.Room", "Ninguno");
            F("Stage.Glow", 0f);
            F("Sala.Haze", 0f);
            F("Sala.Mood", 0f);
            F("Sala.Particles", 0f);
            F("Partículas.Sparks", 0f);
            F("Partículas.Bursts", 0f);
            var mirror = Settings.Get<BoolSetting>("Imagen.MonitorMirror");
            if (mirror != null) mirror.Value = true;
            var share = Settings.Get<BoolSetting>("Imagen.ShareLayers");
            if (share != null) share.Value = true;
            var sharedHud = Settings.Get<BoolSetting>("Imagen.SharedHud");
            if (sharedHud != null) sharedHud.Value = true;
            Log.LogInfo("Bajo consumo aplicado.");
            MenuUI.Toast(Loc.T("Bajo consumo aplicado"), 3f);
        }

        static void ApplyMenuKey(ChoiceSetting key)
        {
            try { InputBridge.MenuKey = (KeyCode)Enum.Parse(typeof(KeyCode), key.Value, true); }
            catch (Exception) { InputBridge.MenuKey = KeyCode.Insert; }
        }

        System.Collections.IEnumerator Start()
        {
            Checks.WarnConflictsOnce();
            // En el Steam Frame sin PC recuerda el bajo consumo mientras no se haya bajado la resolución.
            var res = Settings.Get<FloatSetting>("Imagen.Resolution");
            if (Platform.IsSteamFrame && (res == null || res.Value > 0.76f))
                MenuUI.Toast(Loc.T("Proton: sin PC, prueba Rendimiento → Bajo consumo"), 8f);
            var auto = Settings.Get<BoolSetting>("Desarrollo.AutoStart");
            if (auto == null || !auto.Value) yield break;
            // Un momento para que el juego termine de arrancar (dispositivo gráfico y primeras escenas).
            yield return new WaitForSecondsRealtime(1f);
            if (Rig != null && !Rig.Active)
            {
                Log.LogInfo("Iniciando la VR automáticamente al arrancar el juego.");
                Rig.Begin();
            }
        }

        void Update()
        {
            double t = PerfProbe.Start();
            try { UpdateInner(); }
            finally { PerfProbe.Part("Update del mod", t); }
        }

        void UpdateInner()
        {
            InputBridge.Tick();
            Settings.Tick();
            Shortcuts.Tick(menu != null && menu.IsOpen);
            RoomDepth.Tick();
            GameBursts.Tick();
            Mood.Tick();
            Checks.Tick();
            CostTest.Tick();
        }

        void OnApplicationQuit() { Settings.SaveNow(); }

        // Fase 9: perfiles rápidos de pantalla. Elegir uno pone distancia, ancho, profundidad y salida de la pantalla; tocar
        // cualquiera de esos cuatro a mano lo devuelve a «Personalizado».
        static readonly Dictionary<string, float[]> presets = new Dictionary<string, float[]>
        {
            // distancia, ancho, profundidad 3D, salir de la pantalla
            { "Diorama", new[] { 1.0f, 1.4f, 1.4f, 0.4f } },
            { "Pantalla grande", new[] { 1.8f, 2.9f, 1.15f, 0.3f } },
            { "Cine", new[] { 5.0f, 8.3f, 1.0f, 0.2f } },
            // Ideas 3: una ventana que llena casi toda la vista, con el plano de juego sobre ella y bordes suaves al máximo.
            { "Portal", new[] { 1.0f, 2.4f, 1.1f, 0.0f } },
            // Los ajustes de pantalla que eligió el usuario probando en el casco (diciembre de 2026).
            { "Inmersivo", new[] { 2.5f, 4.5f, 1.2f, 0.0f } },
        };
        // Otras opciones de la pestaña Pantalla que pone el perfil (cambiarlas luego no lo devuelve a «Personalizado»).
        static readonly Dictionary<string, Dictionary<string, float>> presetExtras = new Dictionary<string, Dictionary<string, float>>
        {
            { "Portal", new Dictionary<string, float> { { "Stage.SoftEdge", 1.0f } } },
            { "Inmersivo", new Dictionary<string, float> { { "Stage.Height", -0.05f }, { "Stage.Tilt", 0f }, { "Stage.Curve", 1.0f }, { "Stage.SoftEdge", 0.2f } } },
        };
        static bool applyingPreset;

        static void SetUpPresets()
        {
            var preset = Settings.Get<ChoiceSetting>("Stage.Preset");
            var fields = new[] { Settings.Get<FloatSetting>("Stage.Distance"), Settings.Get<FloatSetting>("Stage.Width"),
                Settings.Get<FloatSetting>("Stage.Depth"), Settings.Get<FloatSetting>("Stage.PopOut") };
            preset.Changed += () =>
            {
                if (applyingPreset || !presets.TryGetValue(preset.Value, out var v)) return;
                applyingPreset = true;
                try
                {
                    for (int i = 0; i < fields.Length; i++) fields[i].Value = v[i];
                    if (presetExtras.TryGetValue(preset.Value, out var extra))
                        foreach (var kv in extra) Settings.Get<FloatSetting>(kv.Key).Value = kv.Value;
                }
                finally { applyingPreset = false; }
                Log.LogInfo("Perfil de pantalla: " + preset.Value);
            };
            foreach (var f in fields)
                f.Changed += () =>
                {
                    if (applyingPreset || preset.Value == "Personalizado") return;
                    applyingPreset = true;
                    try { preset.Index = 0; }
                    finally { applyingPreset = false; }
                };
        }

        // Todas las opciones del mod. Las de fases posteriores ya se guardan en el .cfg y se ven en el menú,
        // marcadas como pendientes hasta que su fase las implemente.
        static void RegisterSettings()
        {
            const string Stage = "Stage", Depth = "Profundidad", Head = "Head tracking", Img = "Imagen", Room = "Sala", Dev = "Desarrollo", Menu = "Menú";

            Settings.AddChoice(Stage, "Preset", "Perfil", "Personalizado", new[] { "Personalizado", "Diorama", "Pantalla grande", "Cine", "Portal", "Inmersivo" },
                "Ajusta de golpe distancia, ancho, profundidad y salida de la pantalla. Diorama: pequeña y cerca, mucha profundidad. "
                + "Pantalla grande: como una tele grande. Cine: una pantalla de cine lejana. Portal: llena casi toda la vista, con "
                + "bordes suaves, como mirar por una ventana (cuesta más rendimiento por ser más grande). Inmersivo: pantalla grande a 2,5 m, "
                + "curvada del todo y con bordes algo suaves. Cambiar cualquiera de esos valores a mano "
                + "vuelve a «Personalizado».", phase: 9);
            Settings.AddFloat(Stage, "Distance", "Distancia de la pantalla", 2.3f, 0.5f, 6f, 0.1f,
                "Distancia en metros entre tu cabeza y el escenario del juego.", phase: 4, format: "0.0", unit: " m");
            Settings.AddFloat(Stage, "Width", "Ancho de la pantalla", 5f, 0.5f, 10f, 0.1f,
                "Ancho del escenario en metros. Más grande y más lejos se parece a un cine; más pequeño y cerca, a un diorama.", phase: 4, format: "0.0", unit: " m");
            Settings.AddFloat(Stage, "Depth", "Profundidad 3D", 1.3f, 0f, 4f, 0.05f,
                "Fuerza del efecto 3D. 1 es natural; más alto hace el mundo más pequeño y profundo. Por encima de ~1,3 el fondo lejano puede obligar a los ojos a mirar hacia fuera (se ve plano o doble): F11 lo mide.", phase: 5);
            Settings.AddFloat(Stage, "PopOut", "Salir de la pantalla", 0.3f, 0f, 1f, 0.05f,
                "0 deja el plano de juego sobre la pantalla. Más alto acerca la escena hacia ti y suaviza los fondos lejanos.", phase: 5);
            Settings.AddChoice(Stage, "ScreenMode", "Modo de pantalla", "Lock", new[] { "Lock", "Follow" },
                "Lock: la pantalla queda fija en la sala. Follow: la pantalla se recoloca poco a poco delante de ti (ver «Tiempo de Follow»).", phase: 6);
            Settings.AddFloat(Stage, "CameraZoom", "Alejar la cámara (experimental)", 1.25f, 1f, 2f, 0.05f,
                "Aleja la cámara del juego para ver más escenario alrededor, con todo más pequeño, en la misma pantalla. 100 % es "
                + "el juego tal cual. En los bordes de las salas puede verse lo que hay fuera de ellas, y algunos objetos pueden "
                + "aparecer de golpe al entrar en el encuadre original.", phase: 9, format: "0%");
            Settings.AddFloat(Stage, "Height", "Altura de la pantalla", -0.05f, -0.8f, 0.8f, 0.05f,
                "Sube o baja la pantalla respecto a tus ojos (en metros). 0 la deja a la altura de la cabeza al recentrar.",
                phase: 9, format: "+0.00;-0.00;0", unit: " m");
            Settings.AddFloat(Stage, "Tilt", "Inclinación", 0f, -30f, 80f, 5f,
                "Sube la pantalla y la inclina hacia ti, para jugar recostado (unos 30°) o tumbado (unos 70°). Gira alrededor de tu "
                + "cabeza, así que la distancia no cambia. Negativo la baja.", phase: 9, format: "0", unit: "°");
            Settings.AddFloat(Stage, "SoftEdge", "Bordes suaves", 0.15f, 0f, 1f, 0.05f,
                "Funde los bordes de la pantalla con lo que hay alrededor y redondea las esquinas, para que el final de la imagen no "
                + "sea tan brusco. Solo con el modo de imagen Steady.", phase: 9, format: "0%");
            Settings.AddFloat(Stage, "Curve", "Curvatura", 0.8f, 0f, 1f, 0.05f,
                "Curva la pantalla hacia ti, como un monitor curvo. 100 % la curva alrededor de tu cabeza. El 3D se calcula para "
                + "una pantalla plana, así que con mucha curva los lados pueden verse algo deformados. Solo con el modo de imagen Steady.",
                phase: 9, format: "0%");
            Settings.AddFloat(Stage, "Glow", "Luz ambiental", 0.5f, 0f, 1f, 0.05f,
                "Ilumina alrededor de la pantalla con los colores de sus bordes, muy difuminados (como Ambilight). Solo con Steady.",
                phase: 9, format: "0%");
            Settings.AddFloat(Stage, "GlowSize", "Tamaño de la luz ambiental", 0.2f, 0.05f, 0.8f, 0.05f,
                "Hasta dónde llega la luz ambiental desde el borde, en proporción al ancho de la pantalla.", phase: 9, format: "0%");
            Settings.AddFloat(Stage, "GlowBlur", "Desenfoque de la luz ambiental", 0.1f, 0f, 1f, 0.05f,
                "Cuánto se difuminan los colores de la luz ambiental: bajo sigue más de cerca lo que hay en el borde, alto es una luz "
                + "suave y uniforme. 50 % es el valor que ya tenías.", phase: 9, format: "0%");
            Settings.AddFloat(Stage, "CinemaScale", "Pantalla en cinemáticas", 1f, 1f, 2f, 0.05f,
                "Durante las cinemáticas la pantalla crece hasta este tamaño (y se aleja un poco, como en un cine) y vuelve sola al "
                + "terminar. 100 % no cambia nada.", phase: 9, format: "0%");
            Settings.AddFloat(Stage, "InventoryCloser", "Acercar o alejar en el inventario", -0.15f, -1f, 0.5f, 0.05f,
                "Con el inventario o el mapa (también el rápido) abiertos, la pantalla se acerca esta proporción de la distancia "
                + "(se ve más grande) y vuelve al cerrarlos. En negativo se aleja y se ve más pequeña: −50 % la pone a 1,5 veces la "
                + "distancia, −100 % al doble (la mitad de tamaño). 0 % no cambia nada.", phase: 9, format: "0%");
            Settings.AddChoice(Stage, "AutoRecenter", "Recentrado automático", "Al alejarte", new[] { "No", "Al cargar", "Al alejarte", "Ambos" },
                "Al cargar: recentra al entrar en una partida desde el menú. Al alejarte: si en modo Lock pasas 3 s a más de 0,6 m "
                + "del sitio donde recentraste o girado más de 50°, recentra solo.", phase: 9);
            Settings.AddAction(Stage, "Recenter", "Recentrar", "Recentrar", () => Rig?.Recenter(),
                "Vuelve a colocar la pantalla delante de ti y pone a cero el head tracking. Atajos: Inicio o 0 del teclado numérico, LB+RB mantenidos 1 s.", phase: 4);

            Settings.AddFloat(Depth, "Intensity", "Intensidad general", 1.2f, 0f, 2f, 0.05f,
                "Multiplica todas las profundidades a la vez (mundo, HUD, UI y menús).", phase: 5);
            Settings.AddBool(Depth, "LimitDivergence", "Limitar el fondo lejano", true,
                "Recorta la profundidad 3D para que el fondo más lejano quede en el infinito y no obligue a los ojos a mirar hacia fuera "
                + "(con demasiada profundidad el fondo se ve plano o doble). Deja margen, así que recorta algo de fondo incluso cuando no haría falta.", phase: 5);
            Settings.AddFloat(Depth, "Hud", "Profundidad del HUD", 1f, -1f, 1f, 0.05f,
                "Dónde flota el HUD (máscaras, seda, rosarios, herramientas): 1 a medio camino hacia ti, 0 sobre la pantalla, −1 en el infinito.", phase: 7);
            Settings.AddFloat(Depth, "Ui", "Profundidad de la UI", 1f, -1f, 1f, 0.05f,
                "Profundidad de avisos y textos en pantalla (objetos recogidos, mensajes): 1 a medio camino hacia ti, 0 sobre la pantalla, −1 en el infinito.", phase: 7);
            Settings.AddFloat(Depth, "Menus", "Profundidad de los menús", 1f, -1f, 1f, 0.05f,
                "Profundidad de inventario, mapa, tienda, pausa y menú de título: 1 a medio camino hacia ti, 0 sobre la pantalla, −1 en el infinito.", phase: 7);
            Settings.AddFloat(Depth, "HudSize", "Tamaño del HUD", 0.5f, 0.3f, 1.8f, 0.05f,
                "Agranda o encoge el HUD de la esquina (máscaras, seda, rosarios, herramientas), hacia dentro de la pantalla.", phase: 9, format: "0%");
            Settings.AddFloat(Depth, "HudInset", "Acercar el HUD al centro", 0.46f, 0f, 0.6f, 0.02f,
                "Mueve el HUD de la esquina hacia el centro de la pantalla para que quede dentro de la vista y se lea mejor.", phase: 9, format: "0%");
            Settings.AddFloat(Depth, "Text", "Profundidad de los textos", 0.5f, -0.5f, 0.5f, 0.05f,
                "Diálogos, carteles del mundo («ASCEND») y nombres de zona y personaje. Con «Textos según la escena»: cuánto más "
                + "cerca de ti que lo que tienen debajo. Si no, siguen al plano jugable (donde está Hornet): 0 a la misma distancia "
                + "que Hornet, positivo un poco más cerca de ti, negativo más lejos.", phase: 9);
            Settings.AddFloat(Depth, "DialogSize", "Tamaño de los diálogos", 0.8f, 0.4f, 1.2f, 0.05f,
                "Agranda o encoge los cuadros de diálogo (también los de sí/no y los mensajes de recuerdos), desde el centro de arriba de la pantalla.", phase: 9, format: "0%");
            Settings.AddFloat(Depth, "DialogLower", "Bajar los diálogos", 0.22f, 0f, 0.6f, 0.02f,
                "Baja los cuadros de diálogo en la pantalla, en fracción de su alto, para leerlos sin levantar la vista.", phase: 9, format: "0%");
            Settings.AddBool(Depth, "Flat", "Modo 2D (F6)", false,
                "Quita el 3D y el head tracking: la imagen se ve plana en la pantalla. F6 lo activa y lo desactiva en cualquier momento.",
                phase: 9);
            Settings.AddFloat(Depth, "BackgroundDepth", "Profundidad del fondo", 1.7f, 0f, 2f, 0.05f,
                "Profundidad del fondo lejano (difuminado) respecto al plano de juego: 100 % es la misma, más alto lo aleja, "
                + "más bajo lo acerca a la pantalla. Con la profundidad automática el fondo se queda igual de lejos y lo que cambia "
                + "es el resto: más bajo (p. ej. 80 %) da más 3D a la zona de juego y al primer plano.", phase: 9, format: "0%");
            Settings.AddBool(Depth, "MonoCinematics", "Cinemáticas en 2D", false,
                "Muestra los vídeos de las cinemáticas en plano, sin 3D, centrados en la pantalla.", phase: 7);

            Settings.AddFloat(Head, "Scale", "Escala del head tracking", 8f, 0f, 30f, 0.5f,
                "Cuántas unidades del juego se mueve la cámara por cada metro que mueves la cabeza (unas 7 es lo natural con la pantalla por defecto). "
                + "0 deja solo el 3D de los dos ojos, sin que la cabeza mueva la escena.", phase: 5, format: "0.0");
            Settings.AddFloat(Head, "Smoothing", "Suavizado", 0.5f, 0f, 0.9f, 0.05f,
                "Suaviza los movimientos de la cabeza que llegan a la cámara. 0 es inmediato; valores altos añaden retraso.", phase: 6);
            Settings.AddFloat(Head, "FollowTime", "Tiempo de Follow", 5f, 0.2f, 5f, 0.1f,
                "En modo Follow, cuánto tarda la pantalla en recolocarse delante de ti (segundos). Más bajo la pega a la cabeza y quita paralaje.", phase: 6, format: "0.0", unit: " s");
            Settings.AddBool(Head, "ClampToRoom", "Limitar a la sala", false,
                "Impide que el head tracking muestre lo que hay fuera de los bordes de la sala del juego.", phase: 6);

            Settings.AddFloat(Img, "Resolution", "Resolución", 1f, 0.5f, 2f, 0.05f,
                "1 iguala la densidad de píxeles del casco en la pantalla. Más alto cuesta rendimiento.", phase: 5, format: "0%");
            Settings.AddFloat(Img, "Sharpen", "Nitidez", 0.5f, 0f, 1f, 0.05f,
                "Filtro de nitidez (tipo CAS). Demasiado alto se ve duro.", phase: 4);
            Settings.AddChoice(Img, "Picture", "Modo de imagen", "Steady", new[] { "Auto", "Steady", "Panel" },
                "Auto: Steady. Steady es más estable al girar la cabeza; Panel puede verse algo más nítido pero en SteamVR da tirones.", phase: 4);
            Settings.AddChoice(Img, "Surround", "Alrededor", "Black", new[] { "Black", "Green", "Transparent" },
                "Lo que se ve alrededor del escenario: negro, verde (passthrough por chroma de Virtual Desktop) o transparente.", phase: 4);
            Settings.AddFloat(Img, "Brightness", "Brillo", 1.3f, 0.5f, 1.5f, 0.05f,
                "Brillo de la imagen en el casco (no cambia el monitor). Solo con el modo de imagen Steady.", phase: 9, format: "0%");
            Settings.AddFloat(Img, "Contrast", "Contraste", 1f, 0.5f, 1.5f, 0.05f,
                "Contraste de la imagen en el casco. Útil si el negro se ve gris (LCD) o la imagen apagada. Solo con Steady.", phase: 9, format: "0%");
            Settings.AddFloat(Img, "Saturation", "Saturación", 1f, 0f, 2f, 0.05f,
                "Intensidad de los colores en el casco: 0 blanco y negro, 100 % como el juego. Solo con Steady.", phase: 9, format: "0%");
            Settings.AddChoice(Img, "RefreshRate", "Frecuencia del casco", "Auto", new[] { "Auto", "72", "90", "120", "144" },
                "Hz a los que va el casco y, con él, el juego. Auto deja la de SteamVR. Si el PC no llega (frames perdidos en «Rendimiento»), "
                + "baja a 90 o 72. Si el casco no ofrece esa frecuencia se usa la más cercana.", phase: 8);
            Settings.AddBool(Img, "CatchUp", "Ritmo del casco", false,
                "El tiempo del juego avanza exactamente lo que avanza la imagen del casco: movimiento más regular. Si el PC pierde un frame, "
                + "el juego recupera el tiempo en el siguiente y nunca va a cámara lenta.", phase: 8);
            var mirror = Settings.AddBool(Img, "MonitorMirror", "Monitor: copia del casco", true,
                "Mientras juegas en VR, el juego no se dibuja aparte para el monitor: el monitor enseña la imagen del ojo izquierdo. "
                + "Ahorra alrededor de 1 ms de CPU y otro de GPU en cada frame. Apagado, el monitor muestra el juego como siempre.", phase: 8);
            mirror.Changed += () => XrRig.MonitorMirror = mirror.Value;
            XrRig.MonitorMirror = mirror.Value;
            Settings.AddInfo(Img, "Perf", "Rendimiento", () => Rig == null ? "-" : Rig.PerfText,
                "Frames por segundo enviados al casco, frames del casco perdidos en los últimos 5 s y lo que tarda el PC en dibujar los ojos. "
                + "Frecuencias que ofrece el casco al final.", phase: 8);

            Settings.AddChoice(Room, "Room", "Entorno", "Ninguno", new[] { "Ninguno", "Sala oscura", "Sala con paredes" },
                "Ninguno: la pantalla flota en el color de «Alrededor». Sala oscura: un suelo oscuro y brillante bajo la pantalla que "
                + "refleja la imagen, muy difuminada, y recoge la luz ambiental. Sala con paredes: además, una pared detrás de la "
                + "pantalla y otra a cada lado, oscuras, que se iluminan con los colores del juego como un cine. Solo con el modo de imagen Steady.", phase: 9);
            Settings.AddFloat(Room, "Reflection", "Reflejo en el suelo", 0.2f, 0f, 1f, 0.05f,
                "Cuánto se refleja la pantalla en el suelo de la sala.", phase: 9, format: "0%");
            Settings.AddFloat(Room, "Sharpness", "Nitidez del reflejo", 0.3f, 0f, 1f, 0.05f,
                "Bajo: un reflejo muy difuminado, como un suelo mate. Alto: casi un espejo.", phase: 9, format: "0%");
            Settings.AddFloat(Room, "EyeHeight", "Altura de tus ojos sobre el suelo", 1f, 0.6f, 1.9f, 0.05f,
                "Dónde está el suelo virtual: unos 1,2 m sentado, 1,6 m de pie, menos si juegas recostado. Se mide desde el último "
                + "recentrado.", phase: 9, format: "0.00", unit: " m");

            Settings.AddInfo(Dev, "VrStatus", "Estado de VR", () => Rig == null ? "-" : Rig.Status,
                "Estado de OpenXR. Si falla, el motivo aparece aquí al pulsar «VR» y en BepInEx/LogOutput.log.");
            Settings.AddAction(Dev, "VrTest", "VR", "Iniciar / detener", () => Rig?.Toggle(),
                "Arranca o para la VR: el juego en 3D dentro del casco. Necesita SteamVR (o Virtual Desktop) en marcha y el casco puesto. "
                + "El juego sigue también en el monitor.");
            Settings.AddBool(Dev, "AutoStart", "Iniciar VR al arrancar el juego", true,
                "Arranca la VR sola al abrir el juego, sin tener que pulsar «VR». Necesita SteamVR (o Virtual Desktop) en marcha.", phase: 9);
            Settings.AddBool(Dev, "TestPattern", "Patrón de prueba", false,
                "Envía al casco el patrón de la Fase 4 (rojo al ojo izquierdo, azul al derecho, marca blanca arriba a la izquierda) en lugar del juego.");
            Settings.AddBool(Dev, "FlipY", "Invertir imagen vertical", true,
                "Si en el casco la imagen sale boca abajo (con el patrón: la marca blanca abajo), cambia esta opción.");
            Settings.AddBool(Dev, "MenuFlip", "Invertir menú en el casco", false,
                "Si este menú se ve boca abajo dentro del casco (y el juego no), cambia esta opción.");
            Settings.AddAction(Dev, "EyeCapture", "Captura de los ojos (F11)", "Capturar", () => Rig?.RequestEyeCapture(),
                "Con la VR activa, guarda en SilksongVR_Debug/ la imagen de cada ojo (y la captura del menú si está abierto) para revisarla.");
            Settings.AddAction(Dev, "Burst", "Ráfaga de capturas (F9)", "Capturar", () => Rig?.RequestBurst(),
                "Con la VR activa, guarda el ojo izquierdo cada 3 frames durante unos 2 segundos (24 imágenes). Púlsalo justo antes de abrir o cerrar el inventario.");
            Settings.AddAction(Dev, "Dump", "Volcado de diagnóstico (F12)", "Volcar", Diagnostics.Dump,
                "Escribe cámaras, canvas, sorting layers y la distribución de Z de la escena en SilksongVR_Debug/ junto al juego.");
            Settings.AddBool(Dev, "DebugHud", "HUD de depuración (F10)", false,
                "Muestra FPS, escena, datos de la cámara principal y timeScale en una esquina; con la VR activa, también el estado de VR "
                + "y el rendimiento, y se ve dentro del casco.");
            Settings.AddFloat(Dev, "ParallaxTest", "Prueba de paralaje", 0f, -3f, 3f, 0.1f,
                "Desplaza la cámara principal en X solo al dibujar. Si el fondo y el primer plano se mueven distinto, el estéreo real funcionará. Déjalo en 0 para jugar.", format: "+0.0;-0.0;0");
            Settings.AddBool(Dev, "ParallaxWobble", "Alternar lado de la prueba", true,
                "Con la prueba de paralaje activa, cambia de lado cada medio segundo (como un ojo y otro) para ver mejor la profundidad.");
            Settings.AddBool(Dev, "VerboseLog", "Log detallado", false,
                "Escribe más información en BepInEx/LogOutput.log. Útil para informar de errores.");

            Settings.AddFloat(Menu, "Size", "Tamaño del menú", 1f, 0.5f, 2f, 0.05f, "Hace el menú más grande o más pequeño.");
            Settings.AddFloat(Menu, "Height", "Altura del menú", 0f, -0.5f, 0.5f, 0.05f, "Sube o baja el menú.");
            Settings.AddBool(Menu, "PauseGame", "Pausar con el menú abierto", true,
                "Detiene el juego mientras el menú del mod está abierto.");
            Settings.AddChoice(Menu, "OpenKey", "Tecla del menú", "Insert", new[] { "Insert", "F1", "F2", "F8", "Home", "End" },
                "Tecla que abre y cierra este menú. En el mando, mantén L3+R3.");
            Settings.AddInt(Menu, "Sounds", "Sonidos", 2, 0, 3, 1,
                "Sonidos de este menú al moverte, cambiar valores, abrir y cerrar: 0 apagado, 1 bajo, 2 medio, 3 alto. "
                + "Un tono grave avisa de que un valor ya está en su límite.", phase: 9);
            // Por defecto, el idioma del sistema: español si Windows está en español, inglés en cualquier otro caso.
            string sysLang = Application.systemLanguage == SystemLanguage.Spanish ? "Español" : "English";
            var lang = Settings.AddChoice(Menu, "Language", "Idioma", sysLang, new[] { "Español", "English" },
                "Idioma de este menú. Por defecto, el de Windows.", phase: 9);
            Loc.English = lang.Value == "English";
            lang.Changed += () => Loc.English = lang.Value == "English";
            var level = Settings.AddChoice(Menu, "Level", "Nivel del menú", "Fácil", new[] { "Fácil", "Medio", "Avanzado" },
                "Cuántas opciones enseña este menú. Fácil: lo básico para colocar la pantalla y ajustar el 3D. Medio: además los "
                + "ajustes más usados de cada pestaña. Avanzado: todas, también las experimentales y las de pruebas. Las opciones "
                + "ocultas siguen funcionando con el valor que tengan.", phase: 9);
            Settings.MenuLevel = level.Index + 1;
            level.Changed += () => Settings.MenuLevel = level.Index + 1;
            Settings.AddAction(Menu, "Wizard", "Asistente", "Empezar", () => MenuUI.Instance?.StartWizard(),
                "Unos pasos guiados para colocar la pantalla, ajustar el 3D y el HUD y el confort. Se abre solo la primera vez que "
                + "entras en una partida con el casco puesto. Fuera de una partida solo tiene los pasos de la pantalla; el resto "
                + "sigue al entrar en una.", phase: 9);
            // Perfiles propios (ver Profiles).
            var slot = Settings.AddChoice(Menu, "ProfileSlot", "Perfil propio", "1", new[] { "1", "2", "3" },
                "Hueco con el que trabajan «Cargar» y «Guardar»: tres perfiles tuyos (por ejemplo sentado, tumbado y cine), aparte "
                + "de los perfiles fijos. Guardan pantalla, profundidad, HUD, cabeza, imagen, entorno, partículas y rendimiento; "
                + "no el menú, los atajos ni las opciones de desarrollo.", phase: 9);
            Settings.AddInfo(Menu, "ProfileInfo", "Contenido del perfil", () => Profiles.Status(slot.Index + 1),
                "Si el hueco elegido tiene algo guardado y cuándo se guardó. Los archivos están junto al .cfg (silksongvr.perfil1.txt...).", phase: 9);
            Settings.AddAction(Menu, "ProfileLoad", "Cargar perfil propio", "Cargar", () => Profiles.Load(slot.Index + 1),
                "Pone todas las opciones guardadas en el hueco elegido.", phase: 9);
            Settings.AddAction(Menu, "ProfileSave", "Guardar en el perfil propio", "Guardar", () => Profiles.Save(slot.Index + 1),
                "Guarda los valores que tienes ahora en el hueco elegido (sustituye lo que hubiera).", phase: 9);
            Settings.AddAction(Menu, "Reset", "Restablecer valores", "Restablecer", Settings.ResetAll,
                "Devuelve todas las opciones de todas las pestañas a su valor por defecto.");

            // Lo que faltaba de la guía (Fases 2, 5, 6 y 8).
            Settings.AddChoice(Stage, "FollowStyle", "Forma de seguir", "Suave", new[] { "Suave", "Por pasos" },
                "En modo Follow. Suave: la pantalla va siempre poco a poco hacia delante de ti. Por pasos: se queda quieta hasta que "
                + "te giras más de 25° o te mueves más de 35 cm, y entonces vuelve delante de ti.", phase: 9);
            Settings.AddAction(Img, "SpeedTest", "Prueba de velocidad", "Probar", Checks.StartSpeedTest,
                "Compara 10 s del tiempo del juego con el reloj real: con el ritmo del casco debe dar 100 %. Cierra el menú y "
                + "juega con normalidad mientras tanto (sin pausar).", phase: 9);
            Settings.AddAction(Img, "CostTest", "Medir qué cuesta más", "Medir", CostTest.Start,
                "Durante una partida, con el menú cerrado y quieto en una sala: prueba unos 5 s cada opción cara (sombra, "
                + "profundidad de lo cercano, relieve del HUD, HUD, fondo compartido, 2D) y apunta en BepInEx/LogOutput.log los "
                + "frames por segundo de cada una. Solo cambia los valores mientras mide; tus ajustes no se tocan.", phase: 9);
            Settings.AddInfo(Dev, "Platform", "Sistema", () => Platform.Short,
                "Dónde corre el juego: Windows, o Proton/Wine en Linux (Steam Deck, Steam Frame sin PC). La CPU y la GPU van "
                + "también en BepInEx/LogOutput.log.", phase: 9);
            Settings.AddBool(Img, "ShareLayers", "Fondo compartido entre ojos", Platform.IsSteamFrame,  // activado de serie en el Steam Frame sin PC
                "Dibuja el fondo lejano difuminado y la oscuridad una sola vez para los dos ojos, en vez de una por ojo, y a cada "
                + "ojo le llega desplazado según su profundidad. Ahorra CPU (mucho en el casco sin PC); el fondo queda como una "
                + "lámina a su distancia en vez de tener relieve propio, que difuminado apenas se nota. Viene activado en el "
                + "Steam Frame sin PC y apagado en los demás equipos.", phase: 9);
            Settings.AddBool(Img, "SharedHud", "HUD compartido entre ojos", Platform.IsSteamFrame,  // activado de serie en el Steam Frame sin PC
                "En partida, el HUD (vida, seda, textos) se dibuja una sola vez y el casco lo pone en cada ojo a la profundidad del "
                + "HUD. Ahorra mucha CPU (en el casco sin PC, de 5 a 9 ms por frame). A cambio todo el HUD va a una sola profundidad, "
                + "sin capas ni relieve, y con «Monitor: copia del casco» el monitor lo enseña sin HUD. Los menús, el inventario y el "
                + "mapa siguen como siempre. Necesita el modo de imagen Steady (el de serie). Viene activado en el Steam Frame sin PC y apagado en los demás equipos.", phase: 9);
            Settings.AddAction(Img, "LowPower", "Bajo consumo (casco sin PC)", "Aplicar", ApplyLowPower,
                "Para jugar en el propio casco (Steam Frame sin PC) o en un PC justo: resolución al 75 %, 72 Hz, sin nitidez, sin "
                + "entorno, luz ambiental, neblina ni partículas, y con el fondo y el HUD compartidos entre ojos. La pantalla y la profundidad no cambian. Guarda antes tus "
                + "ajustes en un perfil propio si quieres volver a ellos.", phase: 9);
            Settings.AddInfo(Dev, "Conflicts", "Mods en conflicto", () => { var c = Checks.Conflicts; return c == "" ? Loc.T("Ninguno") : c; },
                "Otros mods que también mueven la cámara (Sterallax6DOF, DebugMod) y pueden estropear el estéreo. Si sale alguno, "
                + "desactívalo para jugar en VR.", phase: 9);
            Settings.AddAction(Dev, "EyeEquality", "Prueba de igualdad de ojos", "Probar", () => Rig?.RequestEqualityTest(),
                "Con la VR activa, dibuja un frame con los dos ojos en el mismo punto y compara las imágenes. Deben salir iguales; "
                + "si no, algo del juego cambia entre el render de un ojo y el otro.", phase: 9);

            const string Keys = "Atajos";
            Settings.AddBool(Keys, "Keyboard", "Atajos de teclado", true,
                "Teclas rápidas para cambiar opciones sin abrir el menú (al estilo Sterallax). Cada pulsación da un paso y muestra "
                + "el valor nuevo. Las teclas se cambian en el .cfg, sección Atajos.", phase: 9);
            Settings.AddBool(Keys, "Pad", "Atajos de mando en pausa", true,
                "Con el juego en pausa o en el menú principal: LT cambia entre Follow y Lock, RT recentra.", phase: 9);
            Shortcuts.Add("Distancia", "Stage.Distance", "Keypad6", "Keypad9");
            Shortcuts.Add("Ancho", "Stage.Width", "Keypad7", "Keypad8");
            Shortcuts.Add("Cabeza", "Head tracking.Scale", "Keypad1", "Keypad4");
            Shortcuts.Add("Profundidad", "Stage.Depth", "KeypadMinus", "KeypadPlus");
            Shortcuts.Add("Hud", "Profundidad.Hud", "LeftBracket", "RightBracket");
            Shortcuts.Add("Menus", "Profundidad.Menus", "O", "P");
            foreach (var k in new[] { "Stage.Distance", "Stage.Width", "Head tracking.Scale", "Stage.Depth", "Profundidad.Hud", "Profundidad.Menus" })
            {
                var target = Settings.Get<Setting>(k);
                string kk = k;
                Settings.AddInfo(Keys, "Key" + k.Substring(k.IndexOf('.') + 1), target.Label, () => Shortcuts.KeysOf(kk),
                    "Bajar / subir «" + target.Label + "».", phase: 9);
            }
            // Ideas 3, tanda A
            Settings.AddInfo(Depth, "Comfort", "Comodidad del fondo", () => EyeRenderer.ComfortText(),
                "Cuánto separa el fondo más lejano respecto al límite cómodo, en directo: 100 % es el punto en que los ojos tendrían que "
                + "mirar hacia fuera. Sube la profundidad hasta que se acerque a «al límite» para el máximo 3D cómodo.", phase: 9);
            var turn = Settings.AddFloat(Head, "TurnParallax", "Paralaje al girar", 0.5f, 0f, 1f, 0.05f,
                "Al girar la cabeza, la escena se desplaza también un poco, como si la movieras hacia ese lado: miras «alrededor» de lo "
                + "que tienes delante. 0 % solo da el paralaje natural de mover la cabeza.", phase: 9, format: "0%");
            turn.Changed += () => XrRig.TurnParallax = turn.Value;
            XrRig.TurnParallax = turn.Value;
            // Ideas 3, tanda B (experimentales)
            var autoDepth = Settings.AddBool(Depth, "AutoDepth", "Profundidad automática por sala", true,
                "Experimental. Al entrar en cada sala mide hasta dónde llega su fondo y ajusta el 3D para que llegue al 90 % del límite "
                + "cómodo: las salas poco profundas ganan volumen y las muy profundas no cansan la vista. Mientras está activa, "
                + "«Profundidad 3D» no se usa (sí «Profundidad del fondo»).", phase: 9);
            autoDepth.Changed += () => EyeRenderer.AutoDepth = autoDepth.Value;
            EyeRenderer.AutoDepth = autoDepth.Value;
            // Ideas 6: más 3D sin partir el render (perspectiva y convergencia automática).
            var autoConv = Settings.AddBool(Depth, "AutoConvergence", "Convergencia automática", true,
                "Con la profundidad automática: además de la fuerza del 3D, coloca la pantalla en cada sala para que lo más cercano "
                + "se vea a la distancia de abajo y el fondo más lejano al 90 % del límite. Así cada sala usa todo el margen cómodo, "
                + "por delante y por detrás. Mientras está activa, «Salir de la pantalla» no se usa.", phase: 9);
            autoConv.Changed += () => EyeRenderer.AutoConvergence = autoConv.Value;
            EyeRenderer.AutoConvergence = autoConv.Value;
            var nearTarget = Settings.AddFloat(Depth, "NearTarget", "Lo más cercano a", 1f, 0.5f, 2f, 0.05f,
                "Con la convergencia automática: a qué distancia de tus ojos se ve lo más cercano de cada sala (las plantas y "
                + "rocas de delante). Menos es más 3D y más esfuerzo para los ojos.", phase: 9, format: "0.00", unit: " m");
            nearTarget.Changed += () => EyeRenderer.NearTarget = nearTarget.Value;
            EyeRenderer.NearTarget = nearTarget.Value;
            var proj = Settings.AddBool(Depth, "EyeProjection", "Proyección de cada ojo", true,
                "La cámara principal del juego (tk2d) rehacía su proyección en cada dibujo y quitaba la de cada ojo: el plano de "
                + "juego y lo de delante salían muy por delante de la pantalla, con la perspectiva sin efecto, y los textos y el "
                + "HUD, colocados con la cuenta correcta, quedaban detrás de la escena. Activada se mantiene la de cada ojo. "
                + "Apagada, como antes (para comparar): cambia mucho la profundidad de todo.", phase: 9);
            proj.Changed += () => Tk2dProjectionPatch.Enabled = proj.Value;
            Tk2dProjectionPatch.Enabled = proj.Value;
            var persp = Settings.AddFloat(Depth, "Perspective", "Perspectiva", 1.6f, 1f, 2f, 0.05f,
                "Acerca tus ojos al plano de juego y abre el campo de visión para que el encuadre no cambie: lo cercano sale más y "
                + "gana tamaño, y el fondo se aleja. 100 % como ahora. Con «Alejar la cámara» a 130 %, 130 % aquí es la perspectiva "
                + "del propio juego; más alto, más marcada que la del juego. Por los lados se ve algo más de fondo lejano.",
                phase: 9, format: "0%");
            persp.Changed += () => EyeRenderer.Perspective = persp.Value;
            EyeRenderer.Perspective = persp.Value;
            var nearBoost = Settings.AddFloat(Depth, "NearBoost", "Profundidad de lo cercano", 3.5f, 0f, 5f, 0.1f,
                "Experimental. Da más separación entre ojos a lo que está delante del plano de juego (plantas y rocas del primer "
                + "plano), más cuanto más cerca, sin cambiar nada del juego ni el orden de dibujo: lo hace la tarjeta gráfica al "
                + "dibujar cada ojo. 0 % apagada; 100 % dobla la separación de lo más cercano (hasta 500 %, que la multiplica por 6). La primera vez que se activa hay "
                + "que reiniciar el juego para que llegue a todo.", phase: 9, format: "0%");
            nearBoost.Changed += () =>
            {
                EyeRenderer.NearBoost = nearBoost.Value;
                if (nearBoost.Value > 0.01f) DepthCurve.Install(System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), true);
            };
            EyeRenderer.NearBoost = nearBoost.Value;
            // El enganche tiene que ir antes de que el juego cree sus shaders: aquí, al cargar el plugin.
            if (nearBoost.Value > 0.01f) DepthCurve.Install(System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), false);
            var shadow = Settings.AddFloat(Depth, "Shadow", "Sombra de profundidad", 0.15f, 0f, 1f, 0.05f,
                "Experimental. Hornet, los enemigos, el suelo del plano de juego y el primer plano dejan una sombra oscura y algo "
                + "suave sobre lo que tienen detrás, un poco hacia abajo y a la derecha y más honda que ellos, para que se note "
                + "mejor qué está delante. La dibuja la tarjeta gráfica justo antes de cada objeto, sin mover nada del juego ni "
                + "cambiar el orden de dibujo. Solo la proyectan los objetos con transparencia normal (no los brillos ni los "
                + "efectos de luz). 0 % apagada. La primera vez que se activa hay que reiniciar el juego.", phase: 9, format: "0%");
            shadow.Changed += () =>
            {
                EyeRenderer.Shadow = shadow.Value;
                if (shadow.Value > 0.01f) DepthCurve.Install(System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), true);
            };
            EyeRenderer.Shadow = shadow.Value;
            if (shadow.Value > 0.01f) DepthCurve.Install(System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), false);
            var shadowOffset = Settings.AddFloat(Depth, "ShadowOffset", "Sombra: desplazamiento", 0.1f, 0f, 0.6f, 0.05f,
                "Cuánto se separa la sombra de lo que la proyecta, hacia abajo (y algo menos a la derecha), en unidades del juego "
                + "(Hornet mide unas 2). Más, se ve más la sombra y el objeto parece más despegado del fondo.", phase: 9);
            shadowOffset.Changed += () => EyeRenderer.ShadowOffset = shadowOffset.Value;
            EyeRenderer.ShadowOffset = shadowOffset.Value;
            var shadowGap = Settings.AddFloat(Depth, "ShadowGap", "Sombra: distancia detrás", 2f, 0f, 10f, 0.5f,
                "A qué profundidad detrás de lo que la proyecta se ve la sombra, en unidades del juego. 0 la deja pegada al "
                + "objeto; más, la lleva hacia el fondo.", phase: 9, format: "0.0");
            shadowGap.Changed += () => EyeRenderer.ShadowGap = shadowGap.Value;
            EyeRenderer.ShadowGap = shadowGap.Value;
            var shadowFollow = Settings.AddFloat(Depth, "ShadowFollow", "Sombra: según la luz", 1f, 0f, 1f, 0.1f,
                "La sombra va hacia el lado contrario de donde viene la luz de la imagen (la zona más clara que la media), en vez de "
                + "siempre abajo a la derecha. Cambia despacio, para que los destellos no la muevan. Si la imagen no tiene una "
                + "zona clara clara, vuelve a la dirección fija. 0 % siempre abajo a la derecha.", phase: 9, format: "0%");
            shadowFollow.Changed += () => EyeRenderer.ShadowFollow = shadowFollow.Value;
            EyeRenderer.ShadowFollow = shadowFollow.Value;
            var floating = Settings.AddFloat(Depth, "FloatingWindow", "Ventana flotante", 0f, 0f, 1.5f, 0.1f,
                "Experimental. Como en el cine 3D: tapa una franja del borde izquierdo en el ojo izquierdo y del derecho en el derecho, "
                + "del ancho de la separación del primer plano más cercano. Así lo que sale de la pantalla y queda cortado por el borde "
                + "no choca con el marco, y el borde se ve a la misma distancia. 100 % es el ancho exacto; el HUD no se tapa.",
                phase: 9, format: "0%");
            floating.Changed += () => EyeRenderer.FloatingWindow = floating.Value;
            EyeRenderer.FloatingWindow = floating.Value;
            // Ideas 3, tanda D
            var dust = Settings.AddFloat(Room, "Particles", "Partículas flotando", 1f, 0f, 1f, 0.1f,
                "Motas de polvo que flotan entre tú y la pantalla, iluminadas con los colores del juego. Dan una referencia de "
                + "profundidad en el espacio. 0 % apagadas. Solo con el modo de imagen Steady.", phase: 9, format: "0%");
            dust.Changed += () => { XrRig.Particles = dust.Value; Rig?.ApplyStage(); };
            XrRig.Particles = dust.Value;
            // Ideas 5, tanda A
            var punch = Settings.AddFloat(Depth, "Punch", "Empujón en los golpes", 0.5f, 0f, 1f, 0.1f,
                "Al golpear a un enemigo (suave) y al recibir daño (fuerte), la escena se acerca de golpe un instante y vuelve, como un "
                + "impacto. No cambia nada del juego. 0 % lo quita.", phase: 9, format: "0%");
            punch.Changed += () => EyeRenderer.Punch = punch.Value;
            EyeRenderer.Punch = punch.Value;
            var vignette = Settings.AddFloat(Head, "Vignette", "Viñeta de confort", 0f, 0f, 1f, 0.1f,
                "Cuando la cámara del juego se mueve muy deprisa (caídas largas, desplazamientos rápidos), oscurece los bordes de "
                + "la imagen y los aclara al pararse. Ayuda si te mareas. 0 % la quita.", phase: 9, format: "0%");
            vignette.Changed += () => EyeRenderer.Vignette = vignette.Value;
            EyeRenderer.Vignette = vignette.Value;
            var mood = Settings.AddFloat(Room, "Mood", "La sala reacciona", 0.5f, 0f, 1f, 0.1f,
                "La luz de la sala cambia con el juego: en las cinemáticas la sala se oscurece y la luz ambiental se intensifica, "
                + "descansando en un banco se vuelve más cálida y al recibir daño parpadea en rojo. Se nota con «Entorno», la "
                + "neblina o la luz ambiental. Solo con el modo de imagen Steady. 0 % la deja quieta.", phase: 9, format: "0%");
            mood.Changed += () => Mood.Amount = mood.Value;
            Mood.Amount = mood.Value;
            Settings.AddAction(Head, "ComfortTest", "Probar empujón y viñeta", "Probar", EyeRenderer.TestComfort,
                "Con la VR activa: oscurece los bordes 2,5 s, da dos empujones y guarda una captura de los ojos en SilksongVR_Debug/ "
                + "para comprobar que se dibujan.", phase: 9);
            var lean = Settings.AddFloat(Head, "Lean", "Asomarse al acercarte", 0.1f, 0f, 1f, 0.1f,
                "Con movimientos pequeños el head tracking va igual; cuanto más te inclinas hacia la pantalla, más mueve la escena "
                + "(hasta el triple al 100 %), para asomarte por las esquinas sin que el resto del tiempo se mueva de más.",
                phase: 9, format: "0%");
            lean.Changed += () => EyeRenderer.Lean = lean.Value;
            EyeRenderer.Lean = lean.Value;
            var tScene = Settings.AddBool(Depth, "TextScene", "Textos según la escena", false,
                "Cada texto (carteles del mundo como «SPEAK» o «ASCEND», nombres de zona, mensajes, avisos y diálogos) se ve un "
                + "poco por delante de lo más cercano que tiene debajo, y los carteles de un personaje u objeto a su misma "
                + "distancia. Los textos se dibujan encima de todo: si su profundidad los deja detrás de lo que tapan, la vista no "
                + "consigue juntarlos y cuesta mucho enfocarlos. Tiene prioridad sobre «Textos sin profundidad».", phase: 9);
            tScene.Changed += () => HudLayers.TextScene = tScene.Value;
            HudLayers.TextScene = tScene.Value;
            var tMin = Settings.AddFloat(Depth, "TextMinDistance", "Textos: distancia mínima", 1f, 0.5f, 2f, 0.1f,
                "Con «Textos según la escena», lo más cerca de ti que puede verse un texto, en metros, aunque lo que tenga "
                + "debajo salga más (por ejemplo las plantas del primer plano con mucha profundidad de lo cercano). Más es más "
                + "cómodo solo si lo de debajo no sale tanto; nunca pasa del 60 % de la distancia de la pantalla.",
                phase: 9, format: "0.0", unit: " m");
            tMin.Changed += () => HudLayers.TextMinDistance = tMin.Value;
            HudLayers.TextMinDistance = tMin.Value;
            var tFlat = Settings.AddBool(Depth, "TextFlat", "Textos sin profundidad", true,
                "Quita toda la profundidad a los textos: diálogos, carteles del mundo («ASCEND»), nombres de zona, mensajes de "
                + "recuerdos y de la aguja y avisos se ven en el plano de la pantalla, igual en los dos ojos, sin el ajuste de "
                + "profundidad de los textos y sin el relieve del HUD. Solo con «Textos según la escena» apagada.",
                phase: 9);
            tFlat.Changed += () => HudLayers.TextFlat = tFlat.Value;
            HudLayers.TextFlat = tFlat.Value;
            var relief = Settings.AddFloat(Depth, "HudRelief", "Relieve del HUD y el inventario", 3f, 0f, 3f, 0.1f,
                "Experimental. Da volumen dentro del HUD y sobre todo del inventario: cada pieza sale hacia ti según lo "
                + "delante que la pone el propio juego (fondos detrás; iconos, cursor y textos delante). Lo hace la tarjeta gráfica "
                + "al dibujar cada ojo, como la profundidad de lo cercano, sin mover nada del juego. Los grupos que no están a la "
                + "vista y los fondos de pantalla completa no cambian. La primera vez que se activa hay que reiniciar el juego.",
                phase: 9, format: "0%");
            relief.Changed += () =>
            {
                HudLayers.Relief = relief.Value;
                if (relief.Value > 0.01f) DepthCurve.Install(System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), true);
            };
            HudLayers.Relief = relief.Value;
            if (relief.Value > 0.01f) DepthCurve.Install(System.IO.Path.GetDirectoryName(typeof(Plugin).Assembly.Location), false);
            var mapRelief = Settings.AddFloat(Depth, "MapRelief", "Relieve del mapa", 1f, 0f, 3f, 0.1f,
                "Experimental. En el mapa (el rápido y el del inventario) las salas quedan al fondo, los nombres de zona un poco "
                + "delante y los iconos (marcadores, bancos, dónde está Hornet) más delante. El mapa se vuelve a dibujar en cada "
                + "ojo con sus piezas desplazadas y se deja como estaba. 0 % plano, como lo dibuja el juego.", phase: 9, format: "0%");
            mapRelief.Changed += () => MapRelief.Amount = mapRelief.Value;
            MapRelief.Amount = mapRelief.Value;
            // Partículas: pestaña propia
            const string Parts = "Partículas";
            void Part(Setting st, Action apply) { st.Changed += () => { apply(); Rig?.ApplyStage(); }; apply(); }
            var pCount = Settings.AddInt(Parts, "Count", "Cantidad", 400, 20, 400, 20,
                "Cuántas motas hay a la vez.", phase: 9);
            Part(pCount, () => XrRig.ParticleCount = pCount.Value);
            var pSize = Settings.AddFloat(Parts, "Size", "Tamaño", 0.7f, 0.5f, 3f, 0.1f,
                "Tamaño de las motas: 100 % es de 1 a 3 cm.", phase: 9, format: "0%");
            Part(pSize, () => XrRig.ParticleSize = pSize.Value);
            var pSpeed = Settings.AddFloat(Parts, "Speed", "Velocidad", 0.8f, 0f, 3f, 0.1f,
                "Lo deprisa que flotan y suben. 0 % las deja quietas.", phase: 9, format: "0%");
            Part(pSpeed, () => XrRig.ParticleSpeed = pSpeed.Value);
            var pSpread = Settings.AddFloat(Parts, "Spread", "Alcance", 0.3f, 0f, 1f, 0.1f,
                "0 %: solo entre tú y la pantalla. 100 %: por toda la sala, hasta 4 m a los lados, por encima y detrás de ti, "
                + "más tenues cuanto más lejos de la pantalla. Con mucho alcance, sube la cantidad.", phase: 9, format: "0%");
            Part(pSpread, () => XrRig.ParticleSpread = pSpread.Value);
            var pBokeh = Settings.AddFloat(Parts, "Bokeh", "Desenfoque cercano", 0.5f, 0f, 1f, 0.1f,
                "Las motas a menos de 60 cm de tus ojos se ven más grandes, suaves y tenues, como desenfocadas en una cámara.",
                phase: 9, format: "0%");
            Part(pBokeh, () => XrRig.ParticleBokeh = pBokeh.Value);
            var pFlash = Settings.AddFloat(Parts, "Flash", "Destellos", 0.5f, 0f, 1f, 0.1f,
                "Cuando la imagen se ilumina de golpe (golpes, explosiones, destellos), las motas brillan un instante.",
                phase: 9, format: "0%");
            Part(pFlash, () => XrRig.ParticleFlash = pFlash.Value);
            var pHead = Settings.AddFloat(Parts, "HeadReact", "Reacción a la cabeza", 0.5f, 0f, 1f, 0.1f,
                "Al mover la cabeza deprisa, las motas cercanas se apartan y se dejan arrastrar, como si movieras el aire, y vuelven "
                + "poco a poco.", phase: 9, format: "0%");
            Part(pHead, () => XrRig.ParticleHead = pHead.Value);
            var pTheme = Settings.AddFloat(Parts, "Themed", "Según la zona", 1f, 0f, 1f, 0.1f,
                "Las motas cambian según los colores de la escena: brasas que suben en zonas cálidas o rojas, ceniza o nieve que "
                + "cae en zonas frías o claras, esporas lentas en zonas verdes, y polvo en el resto. Cambian poco a poco.",
                phase: 9, format: "0%");
            Part(pTheme, () => XrRig.ParticleThemed = pTheme.Value);
            var pSparks = Settings.AddFloat(Parts, "Sparks", "Chispas de los golpes", 0f, 0f, 1f, 0.1f,
                "Cuando golpeas a un enemigo, o te golpean, salen chispas desde ese punto de la pantalla hacia ti (rojas si es "
                + "daño tuyo). Funcionan aunque «Partículas flotando» esté a 0 %. Solo con el modo de imagen Steady.", phase: 9, format: "0%");
            var pBursts = Settings.AddFloat(Parts, "Bursts", "Ráfagas del juego", 0.1f, 0f, 1f, 0.1f,
                "Una ráfaga lenta de luz que sube al curarte (blanca), al recoger un objeto (dorada) y al descansar en un banco "
                + "(cálida). Solo con el modo de imagen Steady.", phase: 9, format: "0%");
            void Bursts() { XrRig.Sparks = pSparks.Value; XrRig.Bursts = pBursts.Value; GameBursts.Wanted = pSparks.Value > 0f || pBursts.Value > 0f; }
            Part(pSparks, Bursts);
            Part(pBursts, Bursts);
            Settings.AddAction(Parts, "BurstTest", "Probar ráfagas", "Probar", GameBursts.Test,
                "Con la VR activa, lanza unas chispas desde el centro de la pantalla y una ráfaga de curación a un lado, para ver "
                + "cómo quedan sin tener que buscar un enemigo.", phase: 9);
            var gap = Settings.AddFloat(Room, "WallGap", "Separación de las paredes", 1f, 0.3f, 5f, 0.1f,
                "Con «Sala con paredes»: distancia de los bordes de la pantalla a las paredes de los lados. Más lejos, la sala se "
                + "siente más amplia.", phase: 9, unit: " m", format: "0.0");
            gap.Changed += () => { XrRig.WallGap = gap.Value; Rig?.ApplyStage(); };
            var haze = Settings.AddFloat(Room, "Haze", "Neblina", 0.2f, 0f, 1f, 0.1f,
                "Una bruma baja que se mueve despacio a ras del suelo, iluminada por los colores de la pantalla. Va bien con la sala "
                + "oscura o con paredes. 0 % apagada. Solo con el modo de imagen Steady.", phase: 9, format: "0%");
            haze.Changed += () => { XrRig.Haze = haze.Value; Rig?.ApplyStage(); };
            XrRig.Haze = haze.Value;
            XrRig.WallGap = gap.Value;
            Settings.AddInfo(Keys, "KeyOthers", "Otros", () => "F6 2D/3D · Num5 Follow/Lock · Num0 " + Loc.T("recentrar"),
                "F6 activa o quita el modo 2D, Num5 cambia entre Follow y Lock, Num0 o Inicio recentran (en el mando, LB+RB 1 s). "
                + "L3+R3 o la tecla del menú abren este menú.", phase: 9);

            // Reparto del menú en pestañas (las secciones del .cfg no cambian, así se conservan los valores guardados). Dentro de
            // cada pestaña van primero las del nivel fácil, luego las de medio y al final las de avanzado: al subir de nivel las
            // filas nuevas aparecen debajo y las de siempre no cambian de sitio.
            Settings.Layout("General", "Menú.Level", "Desarrollo.VrStatus", "Desarrollo.VrTest", "Menú.Wizard", "Stage.Preset", "Stage.Recenter",
                "Profundidad.Flat", "Profundidad.Intensity", "Imagen.Perf", "Menú.Language",
                "Menú.ProfileSlot", "Menú.ProfileInfo", "Menú.ProfileLoad", "Menú.ProfileSave");
            Settings.Layout("Pantalla", "Stage.Distance", "Stage.Width", "Stage.Height", "Stage.Curve", "Stage.ScreenMode", "Stage.AutoRecenter",
                "Stage.InventoryCloser",
                "Stage.Tilt", "Stage.SoftEdge", "Stage.FollowStyle", "Head tracking.FollowTime", "Stage.CinemaScale");
            Settings.Layout("Profundidad", "Stage.Depth", "Profundidad.MonoCinematics",
                "Stage.PopOut", "Profundidad.Perspective", "Profundidad.NearBoost", "Profundidad.BackgroundDepth", "Profundidad.AutoDepth",
                "Profundidad.LimitDivergence", "Profundidad.Comfort", "Profundidad.Shadow",
                "Profundidad.AutoConvergence", "Profundidad.NearTarget", "Stage.CameraZoom", "Profundidad.EyeProjection",
                "Profundidad.FloatingWindow", "Profundidad.ShadowOffset", "Profundidad.ShadowGap", "Profundidad.ShadowFollow");
            Settings.Layout("HUD y textos", "Profundidad.Hud", "Profundidad.HudSize", "Profundidad.DialogSize",
                "Profundidad.HudInset", "Profundidad.HudRelief", "Profundidad.MapRelief", "Profundidad.Ui", "Profundidad.Menus",
                "Profundidad.TextScene", "Profundidad.Text", "Profundidad.DialogLower",
                "Profundidad.TextMinDistance", "Profundidad.TextFlat");
            Settings.Layout("Cabeza y confort", "Profundidad.Punch", "Head tracking.Vignette",
                "Head tracking.ComfortTest", "Head tracking.Scale", "Head tracking.Smoothing", "Head tracking.Lean", "Head tracking.ClampToRoom",
                "Head tracking.TurnParallax");
            Settings.Layout("Imagen", "Imagen.Resolution", "Imagen.Brightness",
                "Imagen.Sharpen", "Imagen.Contrast", "Imagen.Saturation",
                "Imagen.Picture");
            Settings.Layout("Entorno", "Sala.Room", "Stage.Glow", "Sala.Particles",
                "Imagen.Surround", "Stage.GlowSize", "Sala.Reflection", "Sala.EyeHeight", "Sala.WallGap", "Sala.Haze", "Sala.Mood",
                "Stage.GlowBlur", "Sala.Sharpness");
            Settings.Layout("Partículas", "Partículas.Count", "Partículas.Size", "Partículas.Themed", "Partículas.Sparks", "Partículas.Bursts",
                "Partículas.BurstTest",
                "Partículas.Speed", "Partículas.Spread", "Partículas.Bokeh", "Partículas.Flash", "Partículas.HeadReact");
            Settings.Layout("Rendimiento", "Imagen.RefreshRate", "Imagen.LowPower", "Imagen.MonitorMirror", "Imagen.ShareLayers", "Imagen.SharedHud", "Imagen.SpeedTest", "Imagen.CostTest",
                "Imagen.CatchUp");
            Settings.Layout("Menú y atajos", "Menú.Size", "Menú.PauseGame",
                "Menú.Height", "Menú.OpenKey", "Menú.Sounds", "Menú.Reset", "Atajos.Keyboard", "Atajos.Pad", "Atajos.KeyOthers",
                "Atajos.KeyDistance", "Atajos.KeyWidth", "Atajos.KeyScale", "Atajos.KeyDepth", "Atajos.KeyHud", "Atajos.KeyMenus");
            Settings.Layout("Desarrollo", "Desarrollo.AutoStart", "Desarrollo.Platform", "Desarrollo.Conflicts", "Desarrollo.EyeCapture", "Desarrollo.Dump",
                "Desarrollo.Burst", "Desarrollo.DebugHud", "Desarrollo.EyeEquality", "Desarrollo.TestPattern", "Desarrollo.FlipY",
                "Desarrollo.MenuFlip", "Desarrollo.ParallaxTest", "Desarrollo.ParallaxWobble", "Desarrollo.VerboseLog");

            // Niveles: fácil (1) lo básico, medio (2) lo más usado; el resto (y lo que se añada sin nivel) en avanzado (3).
            Settings.Levels(1, "Menú.Level", "Desarrollo.VrStatus", "Desarrollo.VrTest", "Menú.Wizard", "Stage.Preset", "Stage.Recenter",
                "Profundidad.Flat", "Profundidad.Intensity", "Imagen.Perf", "Menú.Language",
                "Stage.Distance", "Stage.Width", "Stage.Height", "Stage.Curve", "Stage.ScreenMode", "Stage.AutoRecenter", "Stage.InventoryCloser",
                "Stage.Depth", "Profundidad.MonoCinematics",
                "Profundidad.Hud", "Profundidad.HudSize", "Profundidad.DialogSize",
                "Profundidad.Punch", "Head tracking.Vignette",
                "Imagen.Resolution", "Imagen.Brightness",
                "Sala.Room", "Stage.Glow", "Sala.Particles", "Imagen.LowPower",
                "Menú.Size", "Menú.PauseGame");
            Settings.Levels(2, "Menú.ProfileSlot", "Menú.ProfileInfo", "Menú.ProfileLoad", "Menú.ProfileSave", "Imagen.ShareLayers", "Imagen.SharedHud", "Imagen.CostTest", "Stage.Tilt", "Stage.SoftEdge", "Stage.FollowStyle", "Head tracking.FollowTime", "Stage.CinemaScale",
                "Stage.PopOut", "Profundidad.Perspective", "Profundidad.NearBoost", "Profundidad.BackgroundDepth", "Profundidad.AutoDepth",
                "Profundidad.LimitDivergence", "Profundidad.Comfort", "Profundidad.Shadow",
                "Profundidad.HudInset", "Profundidad.HudRelief", "Profundidad.MapRelief", "Profundidad.Ui", "Profundidad.Menus",
                "Profundidad.TextScene", "Profundidad.Text", "Profundidad.DialogLower",
                "Head tracking.ComfortTest", "Head tracking.Scale", "Head tracking.Smoothing", "Head tracking.Lean", "Head tracking.ClampToRoom",
                "Imagen.Sharpen", "Imagen.Contrast", "Imagen.Saturation",
                "Imagen.Surround", "Stage.GlowSize", "Sala.Reflection", "Sala.EyeHeight", "Sala.WallGap", "Sala.Haze", "Sala.Mood",
                "Partículas.Count", "Partículas.Size", "Partículas.Themed", "Partículas.Sparks", "Partículas.Bursts", "Partículas.BurstTest",
                "Imagen.RefreshRate", "Imagen.MonitorMirror", "Imagen.SpeedTest",
                "Menú.Height", "Menú.OpenKey", "Menú.Sounds", "Menú.Reset", "Atajos.Keyboard", "Atajos.Pad", "Atajos.KeyOthers",
                "Desarrollo.AutoStart", "Desarrollo.Platform", "Desarrollo.Conflicts", "Desarrollo.EyeCapture", "Desarrollo.Dump");
            Settings.FinishLayout();
        }
    }
}
