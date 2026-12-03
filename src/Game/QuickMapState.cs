using HarmonyLib;

namespace SilksongVR
{
    // Fase 9: si el mapa rápido está abierto (para acercar la pantalla como con el inventario). El juego lo abre y lo
    // cierra con GameMap.TryOpenQuickMap / CloseQuickMap.
    [HarmonyPatch]
    internal static class QuickMapState
    {
        public static bool Open { get; private set; }

        [HarmonyPostfix, HarmonyPatch(typeof(GameMap), nameof(GameMap.TryOpenQuickMap))]
        static void Opened(bool __result) { if (__result) { Open = true; Plugin.Log.LogInfo("Mapa rápido abierto"); } }

        [HarmonyPostfix, HarmonyPatch(typeof(GameMap), nameof(GameMap.CloseQuickMap))]
        static void Closed() { if (Open) Plugin.Log.LogInfo("Mapa rápido cerrado"); Open = false; }

        // Al cambiar de escena o volver al título el mapa no sigue abierto.
        public static void Reset() { Open = false; }
    }
}
