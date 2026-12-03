using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Cuando no hay cámaras del juego (cargas entre escenas, salir al menú), los ojos se pintan de negro y encima se
    // dibujan los canvas que estén a la vista sin cámara (ScreenSpaceOverlay, o ScreenSpaceCamera con su cámara destruida,
    // como LoadingCanvas): así se ve la pantalla de carga en lugar del patrón de prueba. Es plano, igual en los dos ojos.
    internal static class FallbackUi
    {
        static Camera cam;
        struct Saved { public Canvas c; public RenderMode mode; public Camera cam; public float plane; }
        static readonly List<Saved> saved = new List<Saved>();

        static Camera Cam()
        {
            if (cam != null) return cam;
            var go = new GameObject("SilksongVR fallback UI camera") { hideFlags = HideFlags.HideAndDontSave };
            Object.DontDestroyOnLoad(go);
            go.transform.position = new Vector3(0f, -100000f, 0f);  // lejos de cualquier cosa del mundo
            cam = go.AddComponent<Camera>();
            cam.enabled = false;
            cam.orthographic = true;
            cam.orthographicSize = 5f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 10f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = ~0;
            return cam;
        }

        public static void Render(RenderTexture rt0, RenderTexture rt1)
        {
            var c = Cam();
            saved.Clear();
            foreach (var cv in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
            {
                if (cv == null || !cv.isRootCanvas || !cv.isActiveAndEnabled) continue;
                bool noCamera = cv.renderMode == RenderMode.ScreenSpaceOverlay
                    || (cv.renderMode == RenderMode.ScreenSpaceCamera && (cv.worldCamera == null || !cv.worldCamera.isActiveAndEnabled));
                if (!noCamera) continue;
                saved.Add(new Saved { c = cv, mode = cv.renderMode, cam = cv.worldCamera, plane = cv.planeDistance });
                cv.renderMode = RenderMode.ScreenSpaceCamera;
                cv.worldCamera = c;
                cv.planeDistance = 1f;
            }
            // Al tamaño de la pantalla, como el resto de la UI (si no, los canvas se reconstruyen enteros).
            var big = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, rt0.format);
            c.targetTexture = big;
            c.Render();
            c.targetTexture = null;
            Graphics.Blit(big, rt0);
            Graphics.Blit(big, rt1);
            RenderTexture.ReleaseTemporary(big);
            foreach (var s in saved)
            {
                if (s.c == null) continue;
                s.c.renderMode = s.mode;
                s.c.worldCamera = s.cam;
                s.c.planeDistance = s.plane;
            }
            saved.Clear();
        }
    }
}
