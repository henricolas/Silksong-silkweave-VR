using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Cuando no hay cámaras del juego (cargas, salir al menú, logos del arranque), se dibujan en plano las cámaras activas
    // de la escena y encima los canvas que estén a la vista sin cámara (ScreenSpaceOverlay, o ScreenSpaceCamera con su cámara destruida,
    // como LoadingCanvas): así se ve la pantalla de carga en lugar del patrón de prueba. Es plano, igual en los dos ojos.
    internal static class FallbackUi
    {
        static Camera cam;
        struct Saved { public Canvas c; public RenderMode mode; public Camera cam; public float plane; }
        static readonly List<Saved> saved = new List<Saved>();
        static Camera[] cams = new Camera[16];
        static readonly System.Text.StringBuilder names = new System.Text.StringBuilder();
        static string lastLog;
        static readonly System.Comparison<Camera> byDepthCmp = (a, b) => (a == null ? 0f : a.depth).CompareTo(b == null ? 0f : b.depth);
        static readonly IComparer<Camera> byDepth = Comparer<Camera>.Create(byDepthCmp);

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
            var prev = RenderTexture.active;
            RenderTexture.active = big;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prev;
            // Las escenas sin GameCameras (logos y avisos del arranque, Pre_Menu_Intro) tienen sus propias cámaras, que
            // dibujan en la pantalla del PC: se dibujan aquí también, en plano, por orden de profundidad.
            int n = Camera.allCamerasCount;
            if (cams.Length < n) cams = new Camera[n];
            Camera.GetAllCameras(cams);
            System.Array.Sort(cams, 0, n, byDepth);
            names.Length = 0;
            for (int i = 0; i < n; i++)
            {
                var sc = cams[i];
                if (sc == null || sc == c || sc.targetTexture != null) continue;
                names.Append(sc.name).Append('(').Append(sc.depth).Append(") ");
                var clear = sc.clearFlags;
                sc.targetTexture = big;
                try { sc.Render(); } finally { sc.targetTexture = null; sc.clearFlags = clear; }
            }
            c.clearFlags = CameraClearFlags.Depth;
            c.targetTexture = big;
            c.Render();
            c.targetTexture = null;
            string list = names.ToString();
            if (list != lastLog) { lastLog = list; Plugin.Log.LogInfo("Sin GameCameras se dibujan en plano: " + (list.Length > 0 ? list : "(ninguna cámara)") + "+ canvas sin cámara: " + saved.Count); }
            foreach (var rt in new[] { rt0, rt1 })
            {
                var o = RenderTexture.active;
                RenderTexture.active = rt;
                GL.Clear(true, true, Color.black);
                RenderTexture.active = o;
                EyeRenderer.DrawCenter(big, rt);
            }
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
