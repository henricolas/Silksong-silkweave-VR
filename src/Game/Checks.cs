using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    // Comprobaciones de la guía que faltaban: conflictos con otros mods, prueba de velocidad del juego y foco de la ventana.
    internal static class Checks
    {
        // Mods que también tocan la cámara (guía, riesgos): con ellos el estéreo puede salir mal.
        static readonly string[] conflicting = { "sterallax", "debugmod" };
        static string conflicts;

        public static string Conflicts
        {
            get
            {
                if (conflicts != null) return conflicts;
                var found = new List<string>();
                try
                {
                    foreach (var p in BepInEx.Bootstrap.Chainloader.PluginInfos.Values)
                    {
                        string id = (p.Metadata.GUID + " " + p.Metadata.Name).ToLowerInvariant();
                        foreach (var c in conflicting) if (id.Contains(c)) found.Add(p.Metadata.Name);
                    }
                }
                catch (Exception) { return "?"; }
                // La lista de BepInEx se completa cuando han cargado todos los plugins; hasta entonces no se guarda.
                if (BepInEx.Bootstrap.Chainloader.PluginInfos.Count == 0) return "?";
                conflicts = found.Count == 0 ? "" : string.Join(", ", found.ToArray());
                if (found.Count > 0)
                    Plugin.Log.LogWarning("Hay mods que también tocan la cámara y pueden chocar con SilksongVR: " + conflicts + ". Desactívalos para jugar en VR.");
                return conflicts;
            }
        }

        public static void WarnConflictsOnce()
        {
            if (Conflicts != "" && Conflicts != "?")
                MenuUI.Toast(Loc.T("Mods en conflicto") + ": " + Conflicts, 8f);
        }

        // Prueba de velocidad (guía, Fase 8): compara durante 10 s el tiempo del juego con el reloj real. Con el ritmo del
        // casco deben avanzar igual (100 %); menos es cámara lenta, más es que el juego va acelerado.
        static double startReal = -1, startGame;
        public static void StartSpeedTest()
        {
            if (Time.timeScale <= 0f) { MenuUI.Toast(Loc.T("Prueba de velocidad: el juego está en pausa")); return; }
            startReal = Time.realtimeSinceStartupAsDouble;
            startGame = Time.timeAsDouble;
            MenuUI.Toast(Loc.T("Prueba de velocidad: 10 s… (cierra el menú)"), 3f);
        }

        public static void Tick()
        {
            if (startReal < 0) return;
            double real = Time.realtimeSinceStartupAsDouble - startReal;
            if (real < 10.0) return;
            double game = Time.timeAsDouble - startGame;
            startReal = -1;
            float pct = (float)(game / real * 100.0 / Mathf.Max(0.0001f, Time.timeScale));
            string msg = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                Loc.T("Velocidad del juego") + ": {0:F1} %  ({1:F2} s / {2:F2} s)", pct, game, real);
            Plugin.Log.LogInfo(msg + (Mathf.Abs(pct - 100f) < 1.5f ? ": correcta" : ": el juego no va a velocidad real (¿pausa o menú durante la prueba?)"));
            MenuUI.Toast(msg, 6f);
        }
    }

    // SteamVR (o el visor) puede quitar el foco a la ventana del juego; el juego entonces pausaría o dejaría de leer el
    // mando. Con la VR activa se le dice que sigue teniendo el foco (como hace OriVR).
    [HarmonyPatch]
    internal static class FocusPatch
    {
        static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var t in new[] { typeof(UIManager), typeof(InControl.InputManager), typeof(InControl.InControlManager) })
            {
                var m = AccessTools.Method(t, "OnApplicationFocus");
                if (m != null && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(bool)) yield return m;
            }
        }

        static void Prefix(ref bool __0)
        {
            if (!__0 && Plugin.Rig != null && Plugin.Rig.Active) __0 = true;
        }
    }
}
