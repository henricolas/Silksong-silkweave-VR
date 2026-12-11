using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilksongVR
{
    // Ideas 3, tanda B: mide cuánta profundidad tiene la sala actual. Al cargar una escena (y otra vez a los 2 s, porque
    // hay partes que se cargan después) recorre los renderers del mundo y guarda la Z del fondo más lejano y del primer
    // plano más cercano (percentiles, para que un objeto suelto no lo decida). El plano jugable es z = 0.
    internal static class RoomDepth
    {
        public static float Far = -1f, Near = 1f;   // -1 / 1: sin medir
        public static string Scene = "";
        static float measureAt = -1f;
        static int measuresLeft;
        static bool hooked;
        static readonly List<float> far = new List<float>(), near = new List<float>();
        // Los renderers del mundo que dibujan las cámaras del juego (sin partículas ni líneas), para saber qué hay debajo de
        // cada texto (HudLayers). Se rellena en cada medida; lo que aparece después (enemigos, efectos) no está.
        public static readonly List<Renderer> Scenery = new List<Renderer>();

        // Sube con cada carga o cambio de escena: los recorridos de la escena se rehacen entonces y no cada segundo.
        public static int SceneEpoch;

        public static void Hook()
        {
            if (hooked) return;
            hooked = true;
            SceneManager.activeSceneChanged += (a, b) => { Schedule(); SceneEpoch++; };
            SceneManager.sceneLoaded += (s, m) => { Schedule(); SceneEpoch++; };
        }

        static void Schedule()
        {
            measureAt = Time.unscaledTime + 0.5f;
            measuresLeft = 2;
        }

        public static void Tick()
        {
            if (measuresLeft <= 0 || Time.unscaledTime < measureAt) return;
            measuresLeft--;
            measureAt = Time.unscaledTime + 2f;
            double t0 = PerfProbe.Start();
            Measure();
            PerfProbe.Part("medida de la sala", t0);
        }

        public static void Measure()
        {
            var gc = GameRefs.Cameras;
            if (gc == null || gc.mainCamera == null) return;
            var main = gc.mainCamera;
            int mask = main.cullingMask;
            foreach (var c in main.GetComponentsInChildren<Camera>(true)) mask |= c.cullingMask;
            far.Clear(); near.Clear(); Scenery.Clear();
            try
            {
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!r.enabled || (mask & (1 << r.gameObject.layer)) == 0) continue;
                    string tn = r.GetType().Name;
                    if (tn != "ParticleSystemRenderer" && tn != "TrailRenderer" && tn != "LineRenderer") Scenery.Add(r);
                    float z = r.bounds.center.z;
                    if (z > 0.5f && z < 1000f) far.Add(z);
                    else if (z < -0.5f && z > main.transform.position.z * 0.9f) near.Add(z);  // sin lo pegado a la cámara
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Profundidad de la sala: " + e.Message); return; }
            far.Sort(); near.Sort();
            Far = far.Count > 10 ? far[(int)(far.Count * 0.99f)] : -1f;
            Near = near.Count > 10 ? near[(int)(near.Count * 0.02f)] : 1f;
            Scene = SceneManager.GetActiveScene().name;
            Plugin.Log.LogInfo(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Profundidad de la sala {0}: fondo z={1:F1} ({2} renderers detrás), primer plano z={3:F1} ({4} delante)", Scene, Far, far.Count, Near, near.Count));
        }
    }
}
