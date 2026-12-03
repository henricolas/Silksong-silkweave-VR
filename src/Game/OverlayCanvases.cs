using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Los canvas en modo ScreenSpaceOverlay (LoadingCanvas, AchievementCanvas) se dibujan directamente en la pantalla del
    // PC, sin pasar por ninguna cámara, así que no llegan a los ojos. Mientras la VR está activa se pasan a
    // ScreenSpaceCamera sobre HudCamera (se dibujan en cada ojo como el resto de la UI) y al parar se devuelven.
    internal static class OverlayCanvases
    {
        struct Saved { public Canvas c; public float plane; public Camera cam; }
        static readonly List<Saved> changed = new List<Saved>();
        static float nextScan;

        public static void Tick()
        {
            if (Time.unscaledTime < nextScan) return;
            nextScan = Time.unscaledTime + 1f;
            var gc = GameRefs.Cameras;
            var hud = gc != null ? gc.hudCamera : null;
            if (hud == null) return;
            // Los que ya se pasaron pero cuya HudCamera se destruyó (al volver al título) se apuntan a la nueva.
            foreach (var s in changed)
                if (s.c != null && s.c.renderMode == RenderMode.ScreenSpaceCamera && s.c.worldCamera == null)
                    s.c.worldCamera = hud;
            foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (c == null || !c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                changed.Add(new Saved { c = c, plane = c.planeDistance, cam = c.worldCamera });
                c.renderMode = RenderMode.ScreenSpaceCamera;
                c.worldCamera = hud;
                c.planeDistance = 1f;  // delante de todo lo demás de HudCamera (near 0,3)
                Plugin.Log.LogInfo("Canvas " + c.name + " pasa de ScreenSpaceOverlay a HudCamera mientras la VR esté activa");
            }
        }

        public static void RestoreAll()
        {
            foreach (var s in changed)
            {
                if (s.c == null) continue;
                s.c.renderMode = RenderMode.ScreenSpaceOverlay;
                s.c.worldCamera = s.cam;
                s.c.planeDistance = s.plane;
            }
            changed.Clear();
        }
    }
}
