using UnityEngine;

namespace SilksongVR
{
    // Ronda 5, idea 6: HUD flotante fuera de la imagen. El HUD de la esquina (Anchor TL: máscaras, seda, rosarios,
    // herramientas) deja de dibujarse en los ojos y se dibuja una vez por frame en una textura propia, recortada a la zona
    // de arriba a la izquierda donde vive. El nativo la enseña como un panel aparte (capa quad de OpenXR con transparencia)
    // junto a la pantalla y algo más cerca: profundidad real, sin tapar el juego.
    //
    // La textura es del tamaño de la pantalla del juego, como la que usa el HUD en los ojos: si HudCamera cambia de tamaño
    // de imagen, los canvas se reconstruyen enteros (muy caro). El recorte va en la proyección de la cámara.
    internal static class HudPanel
    {
        public static bool On;               // opción «HUD flotante»
        public static int Place;             // 0 debajo, 1 a la izquierda, 2 encima
        public static float Size = 1f;       // 1: el mismo tamaño que tenía en la pantalla
        public static float Closer = 0.4f;   // metros hacia ti

        // Zona de la vista del HUD que va al panel, en fracción de la vista, desde la esquina de arriba a la izquierda.
        const float CropW = 0.42f, CropH = 0.5f;

        static RenderTexture rt;
        static System.IntPtr rtPtr;
        static bool drawn;
        static Vector3 pos;
        static Quaternion rot = Quaternion.identity;
        static float width, height;

        // Lo usa EyeRenderer para quitar el HUD de la esquina de los ojos.
        public static bool Active => On && NativeBridge.SetHudPanel != null;

        // Coloca el panel respecto al stage (coordenadas de OpenXR, como las del stage): centro c, giro r, tamaño w x h en
        // metros, y el punto de vista desde el que se mira, al que el panel queda de cara.
        public static void Layout(Vector3 c, Quaternion r, float w, float h, Vector3 viewPoint)
        {
            var right = r * Vector3.right;
            var up = r * Vector3.up;
            var toViewer = r * Vector3.forward;  // el stage mira hacia +z, donde está quien lo mira
            width = CropW * w * Size;
            height = CropH * h * Size;
            float gap = 0.03f * w;
            Vector3 p;
            if (Place == 1) p = c - right * (w * 0.5f + gap + width * 0.5f) + up * (h * 0.5f - height * 0.5f);
            else if (Place == 2) p = c + up * (h * 0.5f + gap + height * 0.5f);
            else p = c - up * (h * 0.5f + gap + height * 0.5f);
            p += toViewer * Mathf.Max(0f, Closer);
            var dir = viewPoint - p;
            rot = dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir.normalized, up) : r;
            pos = p;
        }

        public static void BeginFrame() { drawn = false; }

        // Una vez por frame, después de los dos ojos: dibuja solo el HUD de la esquina en la textura del panel.
        public static void Render(Camera hud)
        {
            if (!Active || hud == null || !hud.isActiveAndEnabled || !hud.orthographic) return;
            int w = Screen.width, h = Screen.height;
            if (rt == null || rt.width != w || rt.height != h)
            {
                if (rt != null) { rt.Release(); Object.Destroy(rt); }
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                    { name = "SilksongVR floating HUD", hideFlags = HideFlags.HideAndDontSave };
                rt.Create();
                rtPtr = rt.GetNativeTexturePtr();
            }
            var savedActive = RenderTexture.active;
            RenderTexture.active = rt;
            GL.Clear(true, true, Color.clear);
            RenderTexture.active = savedActive;

            var savedTarget = hud.targetTexture;
            hud.targetTexture = rt;
            float halfH = hud.orthographicSize, halfW = halfH * hud.aspect;
            hud.projectionMatrix = Matrix4x4.Ortho(-halfW, -halfW + 2f * halfW * CropW, halfH - 2f * halfH * CropH, halfH,
                hud.nearClipPlane, hud.farClipPlane);
            HudLayers.ShiftForPanel(hud);
            try { hud.Render(); }
            finally
            {
                HudLayers.Restore();
                hud.ResetProjectionMatrix();
                hud.targetTexture = savedTarget;
            }
            drawn = true;
        }

        // Antes del envío del frame: el panel se enseña si se dibujó en este frame.
        public static void EndFrame()
        {
            if (NativeBridge.SetHudPanel == null) return;
            bool show = drawn && Active && rt != null;
            NativeBridge.SetHudPanel(show ? rtPtr : System.IntPtr.Zero, show ? 1 : 0, pos.x, pos.y, pos.z, rot.x, rot.y, rot.z, rot.w, width, height);
        }

        public static string Status() => !On ? "HUD flotante: apagado"
            : NativeBridge.SetHudPanel == null ? "HUD flotante: el DLL nativo no lo tiene"
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, "HUD flotante: {0}, {1:F2} x {2:F2} m, {3}",
                drawn ? "dibujado" : "sin HUD este frame", width, height, Place == 1 ? "a la izquierda" : Place == 2 ? "encima" : "debajo");
    }
}
