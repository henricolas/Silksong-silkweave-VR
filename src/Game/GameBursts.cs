using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    // Ideas 3, tanda D: ráfagas de partículas ligadas a momentos del juego. Solo escucha (postfix) cuándo pasan las cosas
    // y dónde, y pide al nativo una ráfaga en ese punto de la imagen. No cambia nada del juego.
    //   0 golpe a un enemigo, 1 daño a Hornet, 2 curación, 3 objeto recogido, 4 banco.
    internal static class GameBursts
    {
        public static bool Wanted;   // alguna de las dos opciones por encima de 0
        static float lastHitAt;

        public static void At(Vector3 world, int kind, float strength = 1f)
        {
            try
            {
                if (!Wanted || Plugin.Rig == null || !Plugin.Rig.Active || NativeBridge.Burst == null) return;
                // Golpes muy seguidos (varios enemigos o golpes múltiples): no más de uno cada 50 ms.
                if (kind == 0) { if (Time.unscaledTime - lastHitAt < 0.05f) return; lastHitAt = Time.unscaledTime; }
                var gc = GameRefs.Cameras;
                var cam = gc != null ? gc.mainCamera : null;
                if (cam == null) return;
                var vp = cam.WorldToViewportPoint(world);
                if (vp.z <= 0f) return;
                // Con «Alejar la cámara», los ojos ven más que la cámara del juego: su encuadre ocupa el centro de la imagen.
                float zoom = Mathf.Max(1f, EyeRenderer.Zoom);
                float u = 0.5f + (vp.x - 0.5f) / zoom, v = 1f - (0.5f + (vp.y - 0.5f) / zoom);
                if (u < -0.05f || u > 1.05f || v < -0.05f || v > 1.05f) return;
                NativeBridge.Burst(Mathf.Clamp01(u), Mathf.Clamp01(v), kind, strength);
            }
            catch (Exception e) { Plugin.Log.LogWarning("Ráfaga: " + e.Message); }
        }

        static Vector3 HeroPos(HeroController h) => h != null ? h.transform.position + Vector3.up * 0.6f : Vector3.zero;

        [HarmonyPatch]
        static class EnemyHit
        {
            // Si una versión del juego no tuviera el método, el parche se salta en vez de romper los demás.
            static bool Prepare() { foreach (var _ in TargetMethods()) return true; Plugin.Log.LogWarning("Ráfagas: no se encontró HealthManager.Hit"); return false; }
            static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var m in AccessTools.GetDeclaredMethods(typeof(HealthManager)))
                    if (m.Name == "Hit" && m.GetParameters().Length >= 1) yield return m;
            }
            static void Postfix(HealthManager __instance) { if (__instance != null) At(__instance.transform.position, 0); }
        }

        [HarmonyPatch(typeof(HeroController), nameof(HeroController.TakeHealth))]
        static class HeroDamaged
        {
            static void Postfix(HeroController __instance, int amount) { if (amount > 0) At(HeroPos(__instance), 1, Mathf.Min(1.5f, 0.8f + 0.2f * amount)); }
        }

        [HarmonyPatch(typeof(HeroController), nameof(HeroController.AddHealth))]
        static class HeroHealed
        {
            static void Postfix(HeroController __instance, int amount) { if (amount > 0) At(HeroPos(__instance), 2); }
        }

        [HarmonyPatch(typeof(CollectableItemPickup), "DoPickupAction")]
        static class ItemPicked
        {
            static void Postfix(CollectableItemPickup __instance) { if (__instance != null) At(__instance.transform.position, 3); }
        }

        [HarmonyPatch]
        static class BenchRest
        {
            static bool Prepare() { foreach (var _ in TargetMethods()) return true; return false; }
            static IEnumerable<MethodBase> TargetMethods()
            {
                foreach (var m in AccessTools.GetDeclaredMethods(typeof(HeroController)))
                    if (m.Name == "SetBenchRespawn") yield return m;
            }
            static float lastAt;
            static void Postfix(HeroController __instance)
            {
                // Solo jugando (al cargar partida también se fija el banco) y una vez aunque se llame a las dos versiones.
                if (Time.unscaledTime - lastAt < 1f || Time.timeSinceLevelLoad < 2f) return;
                lastAt = Time.unscaledTime;
                At(HeroPos(__instance), 4);
            }
        }
    }
}
