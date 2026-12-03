using System;
using UnityEngine;

namespace SilksongVR
{
    // Mide lo regular que es el movimiento de la cámara del juego y del personaje frame a frame, para buscar tirones que
    // no son frames perdidos (el ritmo de VR es estable a 120 Hz). Sospecha: el personaje se mueve con físicas a 50 Hz
    // (fixedDeltaTime 0.02) y, si su Rigidbody2D no interpola, avanza a saltos: unos frames se mueve y otros no.
    // Resultado en el Steam Frame: el personaje ya interpola (Interpolate) y el ritmo era regular; los tirones venían del
    // modo de imagen Panel.
    internal static class MotionProbe
    {
        static Vector3 lastCam, lastHero;
        static bool haveLast;
        static Stat cam, hero;

        struct Stat
        {
            public int frames, moving, stalls;  // stalls: frames sin avance en mitad de un movimiento
            public double sum, sumSq;
            bool prevMoving;
            public void Add(float step, bool movingNow)
            {
                frames++;
                if (movingNow) { moving++; sum += step; sumSq += step * step; }
                else if (prevMoving) stalls++;
                prevMoving = movingNow;
            }
            public string Text()
            {
                if (moving < 10) return "quieta";
                double mean = sum / moving;
                double sd = Math.Sqrt(Math.Max(0, sumSq / moving - mean * mean));
                return string.Format("se mueve {0}/{1} frames, parones {2}, irregularidad {3:P0}", moving, frames, stalls, mean > 0 ? sd / mean : 0);
            }
        }

        // Una vez por frame de VR.
        public static void Sample()
        {
            var gc = GameCameras.SilentInstance;
            var hc = HeroController.SilentInstance;
            if (gc == null || gc.mainCamera == null) { haveLast = false; return; }
            var c = gc.mainCamera.transform.position;
            var h = hc != null ? hc.transform.position : Vector3.zero;
            if (haveLast)
            {
                float cs = Vector2.Distance(c, lastCam), hs = Vector2.Distance(h, lastHero);
                // Un frame sin avance justo después de uno que avanzó cuenta como parón. Umbral pequeño, en unidades del juego.
                cam.Add(cs, cs > 0.0005f);
                if (hc != null) hero.Add(hs, hs > 0.0005f);
            }
            lastCam = c;
            lastHero = h;
            haveLast = true;
        }

        public static string Report()
        {
            var hc = HeroController.SilentInstance;
            string interp = "-";
            try { if (hc != null && hc.Body != null) interp = hc.Body.interpolation.ToString(); } catch (Exception) { }
            string s = string.Format("Movimiento: cámara {0}; personaje {1}; físicas cada {2:F1} ms, interpolación del personaje {3}",
                cam.Text(), hero.Text(), Time.fixedDeltaTime * 1000f, interp);
            cam = default;
            hero = default;
            return s;
        }
    }
}
