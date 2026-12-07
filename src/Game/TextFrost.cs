using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Cristal esmerilado detrás de los textos sueltos (nombres de zona, carteles del mundo, mensajes, avisos), como el
    // difuminado del inventario: en la imagen de cada ojo, antes de dibujar HudCamera, la zona de cada texto se cambia por
    // la misma imagen difuminada y algo oscurecida, con el borde suave. Va desplazado igual que su texto en cada ojo, así
    // que el panel queda a la profundidad del texto, y el texto se lee como una pieza aparte del escenario.
    //
    // Sin shaders propios: el difuminado es el de FrozenView (reducir y ampliar) y el panel se pinta con el shader de
    // texturas de IMGUI (color × 2 · textura, mezcla por alfa, sin prueba de profundidad), en capas encogiéndose para que el
    // borde se funda.
    internal static class TextFrost
    {
        public static float Amount = 0.8f;  // opción: 0 apagado, 1 panel opaco del todo

        // rect y altura de una línea en fracción de la vista (0 abajo a la izquierda)
        public struct Panel { public Rect rect; public float alpha, lineHeight; }
        public static readonly List<Panel> Panels = new List<Panel>();

        static Material texMat, solidMat;
        static bool failed;
        public static int LastPanels, Candidates;
        public static float LastAlpha;

        static bool Ensure()
        {
            if (texMat != null && solidMat != null) return true;
            if (failed) return false;
            var tex = Shader.Find("Hidden/Internal-GUITexture");
            var col = Shader.Find("Hidden/Internal-Colored");
            if (tex == null || col == null)
            {
                failed = true;
                Plugin.Log.LogWarning("Esmerilado de los textos: faltan los shaders internos de Unity; no se dibuja");
                return false;
            }
            texMat = new Material(tex) { hideFlags = HideFlags.HideAndDontSave };
            // Negro con alfa 1 mezclado como (1 − alfa destino)·fuente + destino: el color no cambia y el alfa queda en 1
            // exacto, traiga el que traiga la imagen del ojo.
            solidMat = new Material(col) { hideFlags = HideFlags.HideAndDontSave };
            solidMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusDstAlpha);
            solidMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            solidMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            solidMat.SetInt("_ZWrite", 0);
            solidMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            return true;
        }

        // Pinta los paneles de Panels sobre target (la copia del ojo donde va a dibujar HudCamera).
        public static void Draw(RenderTexture target)
        {
            LastPanels = Panels.Count;
            LastAlpha = 0f;
            if (Panels.Count == 0 || Amount <= 0.01f || !Ensure()) return;
            var blurred = FrozenView.Blur(target, 0.8f);
            var old = RenderTexture.active;
            float w = target.width, h = target.height;

            RenderTexture.active = blurred;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, w, 0, h);
            solidMat.SetPass(0);
            GL.Begin(GL.QUADS);
            GL.Color(new Color(0f, 0f, 0f, 1f));
            GL.Vertex3(0, 0, 0); GL.Vertex3(w, 0, 0); GL.Vertex3(w, h, 0); GL.Vertex3(0, h, 0);
            GL.End();
            GL.PopMatrix();

            RenderTexture.active = target;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, w, 0, h);
            texMat.mainTexture = blurred;
            texMat.SetPass(0);
            const int Layers = 6;
            float dark = 1f - 0.35f * Mathf.Clamp01(Amount);
            GL.Begin(GL.QUADS);
            foreach (var p in Panels)
            {
                float a = Mathf.Clamp01(p.alpha * Amount);
                if (a <= 0.01f) continue;
                LastAlpha = Mathf.Max(LastAlpha, a);
                // Cada capa deja pasar (1 − α): con las 6 superpuestas en el centro queda a; en el borde, menos capas.
                float layerA = 1f - Mathf.Pow(1f - Mathf.Min(a, 0.98f), 1f / Layers);
                var c = new Color(0.5f * dark, 0.5f * dark, 0.5f * dark, 0.5f * layerA);  // el shader multiplica por 2
                // Margen alrededor del texto: media línea (las de varias líneas no se hinchan), al menos un poco.
                float pad = Mathf.Max(0.6f * (p.lineHeight > 0f ? p.lineHeight : p.rect.height) * h, 0.012f * h);
                float x0 = p.rect.xMin * w - pad, x1 = p.rect.xMax * w + pad, y0 = p.rect.yMin * h - pad, y1 = p.rect.yMax * h + pad;
                for (int k = 0; k < Layers; k++)
                {
                    float inset = pad * k / Layers;
                    float ax = x0 + inset, bx = x1 - inset, ay = y0 + inset, by = y1 - inset;
                    if (bx <= ax || by <= ay) break;
                    GL.Color(c);
                    GL.TexCoord2(ax / w, ay / h); GL.Vertex3(ax, ay, 0);
                    GL.TexCoord2(bx / w, ay / h); GL.Vertex3(bx, ay, 0);
                    GL.TexCoord2(bx / w, by / h); GL.Vertex3(bx, by, 0);
                    GL.TexCoord2(ax / w, by / h); GL.Vertex3(ax, by, 0);
                }
            }
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(blurred);
        }

        public static string Status() => Amount <= 0.01f ? "esmerilado apagado"
            : string.Format(System.Globalization.CultureInfo.InvariantCulture, "esmerilado: {0} paneles de {2} textos, alfa máx {1:F2}", LastPanels, LastAlpha, Candidates);
    }
}
