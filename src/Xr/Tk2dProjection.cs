using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    // tk2dCamera (la cámara principal del mundo) rehace su matriz de proyección en cada render (OnPreCull →
    // UpdateCameraMatrix): lee la de la cámara y, si no es la suya, pone la centrada del juego (FOV 24). Así la proyección
    // de cada ojo (EyeProjection: descentrada hacia el rectángulo de la pantalla, con la perspectiva y la convergencia)
    // se perdía en la cámara principal; solo quedaba el desplazamiento del ojo. Resultado, medido en capturas F11: el plano
    // jugable y el primer plano salían con una separación cruzada enorme (suelo −101 px, cuenta sin descentrar −100) en
    // vez de cerca de la pantalla (+2 px que daba la cuenta del mod), y todo lo que se coloca con esa cuenta (textos, HUD,
    // límite de divergencia, convergencia automática) quedaba detrás de la escena. BlurCamera no tiene tk2dCamera y sí
    // usaba la proyección de cada ojo. Con Enabled, mientras se dibujan los ojos tk2dCamera no toca la cámara principal.
    [HarmonyPatch]
    internal static class Tk2dProjectionPatch
    {
        public static bool Enabled = true;
        public static int Skipped;
        static bool logged;

        static MethodBase TargetMethod() => AccessTools.Method(typeof(tk2dCamera), "UpdateCameraMatrix");
        static bool Prepare() => TargetMethod() != null;

        static bool Prefix(tk2dCamera __instance)
        {
            if (!Enabled || !EyeRenderer.InEyeRender) return true;
            var gc = GameRefs.Cameras;
            if (gc == null || gc.mainCamera == null || __instance.gameObject != gc.mainCamera.gameObject) return true;
            Skipped++;
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo("tk2dCamera quería rehacer la proyección de la cámara principal al dibujar un ojo: se mantiene la de cada ojo");
            }
            return false;
        }
    }
}
