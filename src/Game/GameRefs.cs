using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    // Acceso a los objetos únicos del juego sin búsquedas por la escena.
    //
    // Tras la actualización grande (Unity 6000.0.61), HeroController.SilentInstance, GameManager.SilentInstance,
    // GameCameras.SilentInstance y UIManager.instance hacen FindObjectOfType cada vez que el objeto no existe: en el título
    // no hay personaje y en la intro no hay cámaras, y cada llamada del mod recorría la escena entera (medido: unos 7 ms por
    // frame entre el Update del mod y el bucle de la VR; el título bajó de 120 a 72-82 frames/s). Aquí se lee directamente
    // el campo _instance que esos accesos devuelven; si el juego lo quitara en otra versión, se busca como mucho una vez
    // por segundo.
    internal static class GameRefs
    {
        sealed class Single<T> where T : Object
        {
            readonly FieldInfo field = AccessTools.Field(typeof(T), "_instance");
            T found;
            float nextSearch;
            bool logged;

            public T Get(bool searchIfMissing)
            {
                if (field != null)
                {
                    var v = field.GetValue(null) as T;
                    if (v != null) return v;  // el != de Unity descarta los destruidos
                    if (!searchIfMissing) return null;
                }
                else if (!logged)
                {
                    logged = true;
                    Plugin.Log.LogWarning(typeof(T).Name + "._instance no existe en esta versión del juego: se busca en la escena una vez por segundo");
                }
                if (found != null) return found;
                if (Time.unscaledTime < nextSearch) return null;
                nextSearch = Time.unscaledTime + 1f;
                double t0 = PerfProbe.Start();
                found = Object.FindAnyObjectByType<T>();
                PerfProbe.Part("búsqueda de " + typeof(T).Name, t0);
                return found != null ? found : null;
            }
        }

        static readonly Single<HeroController> hero = new Single<HeroController>();
        static readonly Single<GameManager> game = new Single<GameManager>();
        static readonly Single<UIManager> ui = new Single<UIManager>();
        static readonly Single<GameCameras> cams = new Single<GameCameras>();

        public static HeroController Hero => hero.Get(false);
        public static GameManager Game => game.Get(false);
        public static UIManager UI => ui.Get(false);

        // El campo puede seguir apuntando a la copia destruida tras volver al menú de título (el juego reconstruye
        // _GameCameras): en el casco salía el patrón de prueba en el título. Si no vale, se busca la copia nueva en la escena
        // (como mucho una vez por segundo).
        public static GameCameras Cameras
        {
            get
            {
                var gc = cams.Get(true);
                return gc != null && gc.mainCamera != null ? gc : null;
            }
        }
    }
}
