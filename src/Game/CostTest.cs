using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace SilksongVR
{
    // Fase 10 (Steam Frame sin PC): mide cuánto cuesta cada opción cara. Durante una partida, con el menú cerrado, prueba
    // unos segundos cada variante (sin sombra, sin profundidad de lo cercano, sin HUD, el fondo por ojo o compartido, en 2D...)
    // y apunta en el registro los frames por segundo y la CPU de los ojos de cada una. Cambia solo los valores en memoria, no
    // los ajustes guardados: al terminar (o si se interrumpe) vuelve todo a como estaba.
    internal static class CostTest
    {
        const float Settle = 1.5f, Measure = 4f;

        class Phase
        {
            public string Name;
            public Action Apply;
            public int Frames;
            public double Real, World, Hud;
            public bool Interrupted;
        }

        static readonly List<Phase> phases = new List<Phase>();
        static int current = -1;
        static float phaseStart;
        static string scene;

        public static bool Running => current >= 0;

        public static void Start()
        {
            if (Running) { MenuUI.Toast(Loc.T("La medición ya está en marcha")); return; }
            if (Plugin.Rig == null || !Plugin.Rig.Active || GameRefs.Hero == null)
            {
                MenuUI.Toast(Loc.T("Medición: entra en una partida con la VR activa"), 4f);
                return;
            }
            phases.Clear();
            float shadow = EyeRenderer.Shadow, near = EyeRenderer.NearBoost, relief = HudLayers.Relief;
            bool share = EyeRenderer.ShareFarLayers, flat = EyeRenderer.Flat;
            Add("como lo tienes", () => { });
            if (shadow > 0.01f) Add("sin sombra de profundidad", () => EyeRenderer.Shadow = 0f);
            if (near > 0.01f) Add("sin profundidad de lo cercano", () => EyeRenderer.NearBoost = 0f);
            if (relief > 0.01f) Add("sin relieve del HUD", () => HudLayers.Relief = 0f);
            bool sharedHud = EyeRenderer.SharedHud;
            Add(sharedHud ? "HUD por ojo" : "HUD compartido entre ojos", () => EyeRenderer.SharedHud = !sharedHud);
            Add("sin HUD (solo para medir)", () => EyeRenderer.SkipHud = true);
            Add(share ? "fondo dibujado por ojo" : "fondo compartido entre ojos", () => EyeRenderer.ShareFarLayers = !share);
            if (!flat) Add("en 2D (un solo ojo)", () => EyeRenderer.Flat = true);
            if (shadow > 0.01f || near > 0.01f || relief > 0.01f)
                Add("sin sombra, profundidad de lo cercano ni relieve", () => { EyeRenderer.Shadow = 0f; EyeRenderer.NearBoost = 0f; HudLayers.Relief = 0f; });
            Add("como lo tienes (otra vez)", () => { });
            scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            Plugin.Log.LogInfo("Medición de costes: " + phases.Count + " pruebas de " + (Settle + Measure).ToString("0.#", CultureInfo.InvariantCulture)
                + " s en " + scene + ". " + Platform.Short);
            MenuUI.Toast(Loc.T("Medición: cierra el menú y quédate quieto en la sala"), 4f);
            Begin(0);
        }

        static void Add(string name, Action apply) => phases.Add(new Phase { Name = name, Apply = apply });

        static void Begin(int i)
        {
            Restore();
            current = i;
            phaseStart = Time.realtimeSinceStartup;
            phases[i].Apply();
            MenuUI.Toast(Loc.T("Midiendo") + " " + (i + 1) + "/" + phases.Count + ": " + Loc.T(phases[i].Name), Settle + Measure);
        }

        // Vuelve a los valores de los ajustes (los que se cambian aquí se ponen al cambiar el ajuste o en ApplyStage).
        static void Restore()
        {
            EyeRenderer.SkipHud = false;
            var s = Settings.Get<FloatSetting>("Profundidad.Shadow");
            if (s != null) EyeRenderer.Shadow = s.Value;
            var n = Settings.Get<FloatSetting>("Profundidad.NearBoost");
            if (n != null) EyeRenderer.NearBoost = n.Value;
            var r = Settings.Get<FloatSetting>("Profundidad.HudRelief");
            if (r != null) HudLayers.Relief = r.Value;
            Plugin.Rig?.ApplyStage();
        }

        // Una vez por frame, desde el Update del plugin.
        public static void Tick()
        {
            if (!Running) return;
            var p = phases[current];
            float t = Time.realtimeSinceStartup - phaseStart;
            if (t < Settle) { TakeCosts(); return; }
            bool paused = Plugin.Rig == null || !Plugin.Rig.Active || GameRefs.Hero == null || Time.timeScale <= 0f
                || (Plugin.Rig.Menu != null && Plugin.Rig.Menu.IsOpen)
                || UnityEngine.SceneManagement.SceneManager.GetActiveScene().name != scene;
            if (paused) p.Interrupted = true;
            TakeCosts(out float world, out float hud);
            p.Frames++;
            p.Real += Time.unscaledDeltaTime;
            p.World += world;
            p.Hud += hud;
            if (t < Settle + Measure) return;
            if (current + 1 < phases.Count) { Begin(current + 1); return; }
            Finish();
        }

        static void TakeCosts() => TakeCosts(out _, out _);
        static void TakeCosts(out float world, out float hud)
        {
            world = EyeRenderer.CostWorld;
            hud = EyeRenderer.CostHud;
            EyeRenderer.CostWorld = EyeRenderer.CostHud = 0f;
        }

        static void Finish()
        {
            current = -1;
            Restore();
            var ci = CultureInfo.InvariantCulture;
            var b = phases[0];
            float baseFps = b.Real > 0 ? (float)(b.Frames / b.Real) : 0f;
            var lines = new List<string>();
            foreach (var p in phases)
            {
                float fps = p.Real > 0 ? (float)(p.Frames / p.Real) : 0f;
                float w = p.Frames > 0 ? (float)(p.World / p.Frames) : 0f, h = p.Frames > 0 ? (float)(p.Hud / p.Frames) : 0f;
                float frameMs = fps > 0 ? 1000f / fps : 0f;
                lines.Add(string.Format(ci, "  {0}: {1:F1} frames/s ({2:F1} ms por frame, {3:+0.0;-0.0;0.0} frames/s), ojos: mundo {4:F2} ms, HUD {5:F2} ms{6}",
                    p.Name, fps, frameMs, fps - baseFps, w, h, p.Interrupted ? " (con pausa, menú o cambio de sala: no vale)" : ""));
            }
            Plugin.Log.LogInfo("Medición de costes terminada:\n" + string.Join("\n", lines));
            MenuUI.Toast(Loc.T("Medición terminada: resultados en el registro"), 5f);
        }
    }
}
