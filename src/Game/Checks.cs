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
                    Plugin.Log.LogWarning("Hay mods que también tocan la cámara y pueden chocar con " + Plugin.DisplayName + ": " + conflicts + ". Desactívalos para jugar en VR.");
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

    // Red de seguridad: si al pulsar el mando el menú del juego no tiene un botón válido marcado, se marca el de por
    // defecto del menú que está a la vista. «Válido»: activo, interactuable y a la vista. La primera versión solo miraba
    // si no había ninguno, y no saltó nunca aunque el mando seguía sin mover nada: lo marcado puede ser un botón de un menú
    // escondido (transparente o no interactuable) que sigue activo, y entonces el mando navega por un menú que no se ve.
    // Cada vez que actúa (o no encuentra qué marcar) lo apunta en el log con lo que había marcado.
    internal static class MenuSelectionGuard
    {
        static bool wasDirection;
        static float nextLog;
        static readonly FieldInfo hasFocusField = AccessTools.Field(typeof(UnityEngine.EventSystems.EventSystem), "m_HasFocus");
        static bool focusLogged;
        static readonly List<CanvasGroup> groups = new List<CanvasGroup>();

        // A la vista y se puede pulsar: ningún CanvasGroup de los padres transparente o bloqueado.
        static bool Shown(GameObject go, out string why)
        {
            why = "";
            if (go == null) { why = "nada"; return false; }
            if (!go.activeInHierarchy) { why = "inactivo"; return false; }
            var sel = go.GetComponent<UnityEngine.UI.Selectable>();
            if (sel != null && !sel.IsInteractable()) { why = "no interactuable"; return false; }
            var t = go.transform;
            while (t != null)
            {
                t.GetComponents(groups);
                foreach (var g in groups)
                {
                    if (!g.enabled) continue;
                    if (g.alpha < 0.05f) { why = "transparente (" + g.name + ")"; return false; }
                    if (!g.interactable) { why = "bloqueado (" + g.name + ")"; return false; }
                    if (g.ignoreParentGroups) return true;
                }
                t = t.parent;
            }
            return true;
        }

        static readonly List<MonoBehaviour> candidates = new List<MonoBehaviour>();

        // CanvasGroups de lo marcado y sus padres (alfa, bloqueado), para el log.
        static string Groups(GameObject go)
        {
            if (go == null) return "-";
            var sb = new System.Text.StringBuilder();
            var sel = go.GetComponent<UnityEngine.UI.Selectable>();
            if (sel != null) sb.Append("botón ").Append(sel.interactable ? "activo" : "desactivado").Append("; ");
            for (var t = go.transform; t != null; t = t.parent)
            {
                t.GetComponents(groups);
                foreach (var g in groups)
                    sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} alfa {1:F2}{2}{3}; ", g.name, g.alpha, g.interactable ? "" : " bloqueado", g.enabled ? "" : " (apagado)");
            }
            return sb.ToString();
        }

        static string PathOf(GameObject go)
        {
            if (go == null) return "ninguno";
            string p = go.name;
            var t = go.transform.parent;
            for (int i = 0; t != null && i < 4; i++, t = t.parent) p = t.name + "/" + p;
            return p;
        }

        public static void Tick(bool modMenuOpen)
        {
            var es = UnityEngine.EventSystems.EventSystem.current;
            if (es == null) return;
            // Por si el módulo de entrada mira el foco de la ventana (SteamVR se lo quita): con la VR activa, siempre con foco.
            if (!es.isFocused && hasFocusField != null)
            {
                hasFocusField.SetValue(es, true);
                if (!focusLogged) { focusLogged = true; Plugin.Log.LogInfo("EventSystem sin foco de ventana con la VR activa: se le devuelve"); }
            }
            var pad = InputBridge.Pad;
            bool dir = pad != null && pad.Direction.Vector.sqrMagnitude > 0.25f;
            bool pressed = pad != null && ((dir && !wasDirection) || pad.Action1.WasPressed);
            wasDirection = dir;
            if (!pressed || modMenuOpen) return;  // el menú del mod tiene el mando
            // Solo en los menús del juego (título, pausa, opciones): jugando, no hay nada marcado y es lo normal.
            var ui = GameRefs.UI;
            if (ui == null) return;
            var state = ui.uiState;
            if (state != GlobalEnums.UIState.MAIN_MENU_HOME && state != GlobalEnums.UIState.PAUSED && state != GlobalEnums.UIState.OPTIONS) return;
            var cur = es.currentSelectedGameObject;
            if (Shown(cur, out string why)) return;
            var sb = new System.Text.StringBuilder();
            // Menús del juego: MenuScreen (pausa, opciones...), PreselectOption (el del título es MainMenuOptions, que no es
            // un MenuScreen: por eso la versión anterior decía «ningún menú») y MenuButtonList.
            candidates.Clear();
            candidates.AddRange(UnityEngine.Object.FindObjectsByType<MenuScreen>(FindObjectsSortMode.None));
            candidates.AddRange(UnityEngine.Object.FindObjectsByType<PreselectOption>(FindObjectsSortMode.None));
            candidates.AddRange(UnityEngine.Object.FindObjectsByType<MenuButtonList>(FindObjectsSortMode.None));
            foreach (var m in candidates)
            {
                if (m == null || !m.isActiveAndEnabled) continue;
                bool shown = Shown(m.gameObject, out string mWhy);
                sb.Append(m.GetType().Name).Append(' ').Append(m.name).Append(shown ? "" : " (" + mWhy + ")").Append("; ");
                if (!shown) continue;
                // HighlightDefault no hace nada si ya hay algo marcado: se quita antes lo que no vale.
                if (es.currentSelectedGameObject != null) es.SetSelectedGameObject(null);
                try
                {
                    if (m is MenuScreen ms) ms.HighlightDefault();
                    else if (m is PreselectOption po) po.HighlightDefault();
                }
                catch (Exception ex) { Plugin.Log.LogWarning("HighlightDefault de " + m.name + ": " + ex.Message); }
                var now = es.currentSelectedGameObject;
                if (!Shown(now, out _))
                {
                    // Sin botón por defecto: el primero que se pueda pulsar.
                    foreach (var sl in m.GetComponentsInChildren<UnityEngine.UI.Selectable>())
                        if (Shown(sl.gameObject, out _)) { es.SetSelectedGameObject(sl.gameObject); now = sl.gameObject; break; }
                }
                if (!Shown(now, out _)) continue;
                Plugin.Log.LogInfo("Menú del juego con el mando sin botón válido (" + PathOf(cur) + ": " + why + ", estado " + state + "): se marca " + PathOf(now) + " de " + m.GetType().Name + " " + m.name);
                return;
            }
            if (cur != null && es.currentSelectedGameObject == null) es.SetSelectedGameObject(cur);  // nada mejor: se deja como estaba
            if (Time.unscaledTime >= nextLog)
            {
                nextLog = Time.unscaledTime + 5f;
                Plugin.Log.LogInfo("Mando pulsado sin botón válido en el menú (" + PathOf(cur) + ": " + why + ", estado " + state + ", menú en transición " + ui.IsFadingMenu
                    + ") y ningún menú del juego a la vista para marcar; menús activos: " + (sb.Length > 0 ? sb.ToString() : "ninguno") + "; grupos de lo marcado: " + Groups(cur));
            }
        }
    }
}
