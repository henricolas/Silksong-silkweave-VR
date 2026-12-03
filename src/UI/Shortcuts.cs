using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace SilksongVR
{
    // Atajos rápidos al estilo Sterallax (idea de comportamiento, código propio), generados desde el registro de ajustes:
    // cada atajo da un paso a una opción del menú, así que respeta sus límites, se guarda y se ve en el menú. Las teclas
    // se cambian en el .cfg (sección Atajos). En el mando, solo con el juego en pausa o en el título: LT Follow/Lock,
    // RT recentrar. Cada atajo muestra un aviso breve con el valor nuevo.
    internal static class Shortcuts
    {
        sealed class Binding
        {
            public string Setting;             // «Pestaña.Clave» de la opción
            public ConfigEntry<string> Less, More;
            public KeyCode LessKey, MoreKey;
        }

        static readonly List<Binding> bindings = new List<Binding>();
        public static BoolSetting Keyboard, Pad;
        static KeyCode held = KeyCode.None;
        static float nextRepeat;

        static KeyCode Parse(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Equals("None", StringComparison.OrdinalIgnoreCase)) return KeyCode.None;
            try { return (KeyCode)Enum.Parse(typeof(KeyCode), s.Trim(), true); }
            catch (Exception) { Plugin.Log.LogWarning("Atajos: tecla desconocida «" + s + "»"); return KeyCode.None; }
        }

        // Una pareja de teclas (bajar / subir) para una opción. setting: «Pestaña.Clave».
        public static void Add(string name, string setting, string less, string more)
        {
            var b = new Binding { Setting = setting };
            b.Less = Settings.BindRaw("Atajos", name + "Menos", less, "Tecla que baja «" + setting + "» (nombres de KeyCode de Unity; None la desactiva).");
            b.More = Settings.BindRaw("Atajos", name + "Mas", more, "Tecla que sube «" + setting + "».");
            b.LessKey = Parse(b.Less.Value);
            b.MoreKey = Parse(b.More.Value);
            bindings.Add(b);
        }

        // Texto para la fila del menú: «Num6 / Num9».
        public static string KeysOf(string setting)
        {
            foreach (var b in bindings)
                if (b.Setting == setting) return Short(b.LessKey) + " / " + Short(b.MoreKey);
            return "-";
        }

        static string Short(KeyCode k) => k == KeyCode.None ? "—" : k.ToString().Replace("Keypad", "Num").Replace("LeftBracket", "[").Replace("RightBracket", "]");

        static void Show(Setting s)
        {
            if (s == null) return;
            string extra = s.Key == "Depth" || s.Key == "Intensity" || s.Key == "PopOut" || s.Key == "BackgroundDepth"
                ? "   (" + EyeRenderer.ComfortText() + ")" : "";
            MenuUI.Toast(Loc.Label(s) + ":  " + Loc.Value(s) + extra);
        }

        static void Step(string key, int dir)
        {
            var s = Settings.Get<Setting>(key);
            if (s == null) return;
            s.Step(dir, false);
            Show(s);
        }

        public static void Tick(bool menuOpen)
        {
            if (menuOpen) { held = KeyCode.None; return; }
            if (Keyboard == null || Keyboard.Value)
            {
                foreach (var b in bindings)
                {
                    for (int d = -1; d <= 1; d += 2)
                    {
                        var k = d < 0 ? b.LessKey : b.MoreKey;
                        if (k == KeyCode.None) continue;
                        if (InputBridge.KeyDown(k)) { Step(b.Setting, d); held = k; nextRepeat = Time.unscaledTime + 0.4f; }
                        else if (held == k && InputBridge.Key(k) && Time.unscaledTime >= nextRepeat) { Step(b.Setting, d); nextRepeat = Time.unscaledTime + 0.08f; }
                    }
                }
                if (held != KeyCode.None && !InputBridge.Key(held)) held = KeyCode.None;
                if (InputBridge.KeyDown(KeyCode.Keypad5)) ToggleFollow();
            }
            if ((Pad == null || Pad.Value) && GamePausedOrTitle())
            {
                var pad = InputBridge.Pad;
                if (pad != null)
                {
                    if (pad.LeftTrigger.WasPressed) ToggleFollow();
                    if (pad.RightTrigger.WasPressed && Plugin.Rig != null && Plugin.Rig.Active) Plugin.Rig.Recenter();
                }
            }
        }

        static void ToggleFollow()
        {
            var mode = Settings.Get<ChoiceSetting>("Stage.ScreenMode");
            if (mode == null) return;
            mode.Step(1, false);
            Show(mode);
        }

        static bool GamePausedOrTitle()
        {
            try
            {
                var gm = GameManager.SilentInstance;
                if (gm == null) return false;
                return gm.IsGamePaused() || gm.GameState.ToString() == "MAIN_MENU";
            }
            catch (Exception) { return false; }
        }
    }
}
