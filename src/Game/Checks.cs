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
            foreach (var t in new[] { typeof(InControl.InputManager), typeof(InControl.InControlManager) })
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

    // UIManager, al perder el foco, guarda el botón seleccionado del menú y lo quita; al recuperarlo, lo vuelve a poner.
    // Antes se le decía «recupera el foco» también cuando lo perdía: restauraba una selección que nunca había guardado
    // (vacía) y el menú se quedaba sin botón marcado, así que el mando no movía nada hasta elegir uno con el ratón (pasaba
    // en la pantalla de título, porque SteamVR quita el foco a la ventana al arrancar). Con la VR activa no se le pasa
    // ningún cambio de foco: la selección del menú no cambia.
    [HarmonyPatch]
    internal static class UiFocusPatch
    {
        static bool logged;

        static MethodBase TargetMethod()
        {
            var m = AccessTools.Method(typeof(UIManager), "OnApplicationFocus");
            return m != null && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(bool) ? m : null;
        }

        static bool Prepare() => TargetMethod() != null;

        static bool Prefix(bool __0)
        {
            if (Plugin.Rig == null || !Plugin.Rig.Active) return true;
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo("La ventana " + (__0 ? "recupera" : "pierde") + " el foco con la VR activa: el menú del juego conserva su selección");
            }
            return false;
        }
    }

    // Red de seguridad: si un menú del juego se queda sin botón seleccionado (por ejemplo, porque la ventana perdió el
    // foco antes de arrancar la VR), al pulsar el mando se marca el botón por defecto del menú que está a la vista.
    internal static class MenuSelectionGuard
    {
        static bool wasDirection;
        static float nextLog;

        public static void Tick(bool modMenuOpen)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return;
            var sel = es.currentSelectedGameObject;
            var pad = InputBridge.Pad;
            bool dir = pad != null && pad.Direction.Vector.sqrMagnitude > 0.25f;
            bool pressed = pad != null && ((dir && !wasDirection) || pad.Action1.WasPressed);
            wasDirection = dir;
            if (!pressed || (sel != null && sel.activeInHierarchy)) return;
            if (modMenuOpen) return;  // el menú del mod tiene el mando
            foreach (var ms in UnityEngine.Object.FindObjectsOfType<MenuScreen>())
            {
                if (ms == null || !ms.isActiveAndEnabled) continue;
                var cg = ms.GetComponent<CanvasGroup>();
                if (cg != null && (cg.alpha < 0.5f || !cg.interactable)) continue;
                ms.HighlightDefault();
                if (es.currentSelectedGameObject == null) continue;
                if (Time.unscaledTime >= nextLog)
                {
                    nextLog = Time.unscaledTime + 10f;
                    Plugin.Log.LogInfo("Menú del juego sin botón seleccionado: se marca el de por defecto de " + ms.name);
                }
                return;
            }
        }
    }
}
