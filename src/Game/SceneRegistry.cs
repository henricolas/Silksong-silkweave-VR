using System.Collections.Generic;
using HarmonyLib;

namespace SilksongVR
{
    // Objetos del juego que el mod necesita conocer, apuntados cuando aparecen en lugar de buscarlos por toda la escena:
    // FindObjectsByType tardaba unos 7 ms con los carteles (cada segundo) y 10 ms con las pantallas congeladas (también las
    // inactivas), y eran los tirones que quedaban en partida.
    [HarmonyPatch]
    internal static class SceneRegistry
    {
        // Carteles del mundo activos («ASCEND», «LISTEN»...), lo mismo que daba FindObjectsByType sin inactivos.
        public static readonly HashSet<PromptMarker> Prompts = new HashSet<PromptMarker>();
        // Pantallas congeladas (las del inventario): se apuntan al crearse y al congelar.
        public static readonly List<DisplayFrozenCamera> Frozen = new List<DisplayFrozenCamera>();

        [HarmonyPostfix, HarmonyPatch(typeof(PromptMarker), "OnEnable")]
        static void PromptOn(PromptMarker __instance) { Prompts.Add(__instance); }

        [HarmonyPostfix, HarmonyPatch(typeof(PromptMarker), "OnDisable")]
        static void PromptOff(PromptMarker __instance) { Prompts.Remove(__instance); }

        [HarmonyPostfix, HarmonyPatch(typeof(PromptMarker), "OnDestroy")]
        static void PromptGone(PromptMarker __instance) { Prompts.Remove(__instance); }

        [HarmonyPostfix, HarmonyPatch(typeof(DisplayFrozenCamera), "Awake")]
        static void FrozenAwake(DisplayFrozenCamera __instance) { AddFrozen(__instance); }

        [HarmonyPostfix, HarmonyPatch(typeof(DisplayFrozenCamera), nameof(DisplayFrozenCamera.Freeze))]
        static void FrozenFreeze(DisplayFrozenCamera __instance) { AddFrozen(__instance); }

        static void AddFrozen(DisplayFrozenCamera d)
        {
            Frozen.RemoveAll(x => x == null);
            if (!Frozen.Contains(d)) Frozen.Add(d);
        }

        // Los destruidos salen de las listas (las de Unity siguen siendo != null en C# hasta que se comparan con Unity).
        public static void Prune() { Prompts.RemoveWhere(p => p == null); Frozen.RemoveAll(x => x == null); }
    }
}
