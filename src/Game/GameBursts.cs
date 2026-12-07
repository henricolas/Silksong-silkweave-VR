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
        static readonly string[] kinds = { "golpe", "daño", "curación", "objeto", "banco" };
        static readonly bool[] seen = new bool[5];
        static readonly HashSet<string> told = new HashSet<string>();

        static void Once(string why) { if (told.Add(why)) Plugin.Log.LogInfo("Ráfagas: " + why); }

        // Prueba desde el menú: una ráfaga de chispas en el centro y otra de curación a un lado.
        public static void Test()
        {
            if (NativeBridge.Burst == null) { Once("el DLL nativo no tiene SVR_Burst (¿está actualizado?)"); return; }
            NativeBridge.Burst(0.5f, 0.5f, 0, 1f);
            NativeBridge.Burst(0.3f, 0.6f, 2, 1f);
            MenuUI.Toast(Loc.T("Ráfaga de prueba"));
        }

        public static void At(Vector3 world, int kind, float strength = 1f)
        {
            try
            {
                if (!seen[kind]) { seen[kind] = true; Plugin.Log.LogInfo("Ráfagas: primer evento de " + kinds[kind] + " en " + world); }
                if (!Wanted) { Once("desactivadas en el menú"); return; }
                if (Plugin.Rig == null || !Plugin.Rig.Active) return;
                if (NativeBridge.Burst == null) { Once("el DLL nativo no tiene SVR_Burst (¿está actualizado?)"); return; }
                // Golpes muy seguidos (varios enemigos o golpes múltiples): no más de uno cada 50 ms.
                if (kind == 0) { if (Time.unscaledTime - lastHitAt < 0.05f) return; lastHitAt = Time.unscaledTime; }
                var gc = GameRefs.Cameras;
                var cam = gc != null ? gc.mainCamera : null;
                if (cam == null) return;
                var vp = cam.WorldToViewportPoint(world);
                if (vp.z <= 0f) { Once("punto detrás de la cámara " + world); return; }
                // Con «Alejar la cámara», los ojos ven más que la cámara del juego: su encuadre ocupa el centro de la imagen.
                float zoom = Mathf.Max(1f, EyeRenderer.Zoom);
                float u = 0.5f + (vp.x - 0.5f) / zoom, v = 1f - (0.5f + (vp.y - 0.5f) / zoom);
                if (u < -0.05f || u > 1.05f || v < -0.05f || v > 1.05f) { Once("punto fuera de la imagen u=" + u + " v=" + v); return; }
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
            static void Postfix(HealthManager __instance) { if (__instance != null) { EyeRenderer.Kick(0.7f); At(__instance.transform.position, 0); } }
        }

        // Daño a Hornet. HeroController.TakeHealth no se llama en el juego (el log nunca registró un daño): el daño entra por
        // varios caminos (enemigos, pinchos, peligros, veneno...) y todos acaban restando de PlayerData.health. Así que se
        // vigila la vida cada frame: si baja, es daño, venga de donde venga.
        static int lastHealth = -1;
        static float watchFrom;
        public static void Tick()
        {
            try
            {
                var pd = PlayerData.instance;
                var hero = HeroController.instance;
                if (pd == null || hero == null) { lastHealth = -1; return; }
                int h = pd.health;
                // Al cargar una sala o una partida la vida puede cambiar de golpe: se espera un momento antes de vigilar.
                if (lastHealth < 0 || Time.timeSinceLevelLoad < 1f) { lastHealth = h; watchFrom = Time.unscaledTime + 0.5f; return; }
                int lost = lastHealth - h;
                lastHealth = h;
                if (lost <= 0 || lost > 10 || Time.unscaledTime < watchFrom) return;
                EyeRenderer.Kick(1f);
                Mood.Damaged();
                // Las chispas rojas al recibir daño quedan desactivadas: no convencieron en el casco y necesitan más pruebas.
                // At(HeroPos(hero), 1, Mathf.Min(1.5f, 0.8f + 0.2f * lost));
            }
            catch (Exception) { }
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
