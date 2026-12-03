using UnityEngine;

namespace SilksongVR
{
    // GameCameras.SilentInstance puede seguir apuntando a la copia destruida tras volver al menú de título (el juego
    // reconstruye _GameCameras): en el casco salía el patrón de prueba en el título. Si la referencia no vale, se busca la
    // copia nueva en la escena (como mucho dos veces por segundo).
    internal static class GameRefs
    {
        static GameCameras found;
        static float nextSearch;

        public static GameCameras Cameras
        {
            get
            {
                var gc = GameCameras.SilentInstance;
                if (gc != null && gc.mainCamera != null) return gc;
                if (found != null && found.mainCamera != null) return found;
                if (Time.unscaledTime < nextSearch) return null;
                nextSearch = Time.unscaledTime + 0.5f;
                foreach (var c in Object.FindObjectsByType<GameCameras>(FindObjectsSortMode.None))
                    if (c != null && c.mainCamera != null) { found = c; return c; }
                return null;
            }
        }
    }
}
