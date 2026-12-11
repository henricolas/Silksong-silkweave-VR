using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    // Inventario (y otras pantallas que congelan el juego): DisplayFrozenCamera renderiza una vez la cámara principal en
    // plano, pausa el juego, apaga la cámara principal y muestra esa foto en un plano de la UI ("Inventory ScreenPlane",
    // dibujado por HudCamera), difuminándola poco a poco (BlurT). En VR esa foto es la misma para los dos ojos: el
    // paralaje desaparece de golpe y vuelve al cerrar (visto con la ráfaga F9).
    //
    // Mientras la foto se ve, EyeRenderer sigue renderizando el mundo por ojo (con el juego pausado está igual de quieto
    // que la foto) y aquí se pone en el plano la imagen de cada ojo, con un difuminado parecido, en lugar de la foto.
    internal static class FrozenView
    {
        static readonly List<DisplayFrozenCamera> found = new List<DisplayFrozenCamera>();
        static float nextSearch;
        static int searchedEpoch = -1;
        static readonly AccessTools.FieldRef<DisplayFrozenCamera, MeshRenderer> rendererRef =
            AccessTools.FieldRefAccess<DisplayFrozenCamera, MeshRenderer>("renderer");
        static readonly AccessTools.FieldRef<DisplayFrozenCamera, Camera> frozenCameraRef =
            AccessTools.FieldRefAccess<DisplayFrozenCamera, Camera>("frozenCamera");
        static readonly int mainTexId = Shader.PropertyToID("_MainTex");
        static MaterialPropertyBlock block;
        static bool logged;

        // La pantalla congelada que se ve ahora, si hay alguna (y su plano y la cámara que congeló).
        public static bool Active(out MeshRenderer plane, out Camera frozen, out float blurT)
        {
            plane = null;
            frozen = null;
            blurT = 0f;
            // Buscar también los inactivos recorre toda la escena (un tirón): se hace al cambiar de escena, si alguno se destruyó
            // y cada 5 s (cada 2 s si no hay ninguno). Antes, dos veces por segundo.
            bool gone = false;
            foreach (var d in found) if (d == null) { gone = true; break; }
            if (Time.unscaledTime >= nextSearch || searchedEpoch != RoomDepth.SceneEpoch || gone)
            {
                double t0 = PerfProbe.Start();
                searchedEpoch = RoomDepth.SceneEpoch;
                found.Clear();
                found.AddRange(UnityEngine.Object.FindObjectsByType<DisplayFrozenCamera>(FindObjectsInactive.Include, FindObjectsSortMode.None));
                nextSearch = Time.unscaledTime + (found.Count > 0 ? 5f : 2f);
                PerfProbe.Part("búsqueda de pantallas congeladas", t0);
            }
            foreach (var d in found)
            {
                if (d == null) continue;
                var r = rendererRef(d);
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                plane = r;
                frozen = frozenCameraRef(d);
                try { blurT = d.BlurT; } catch (Exception) { blurT = 0f; }
                if (!logged)
                {
                    logged = true;
                    Plugin.Log.LogInfo("Pantalla congelada (" + d.name + ", cámara " + (frozen != null ? frozen.name : "-")
                        + "): el mundo se sigue dibujando por ojo detrás de " + r.name);
                }
                return true;
            }
            logged = false;
            return false;
        }

        // Pone en el plano la imagen del ojo (difuminada según blurT) mientras HudCamera dibuja ese ojo.
        public static RenderTexture Apply(MeshRenderer plane, RenderTexture eyeWorld, float blurT)
        {
            var tex = Blur(eyeWorld, blurT);
            if (block == null) block = new MaterialPropertyBlock();
            plane.GetPropertyBlock(block);
            block.SetTexture(mainTexId, tex);
            plane.SetPropertyBlock(block);
            return tex;
        }

        public static void Restore(MeshRenderer plane, RenderTexture tex)
        {
            if (plane != null) plane.SetPropertyBlock(null);
            if (tex != null) RenderTexture.ReleaseTemporary(tex);
        }

        // Difuminado barato: reducir y volver a ampliar con filtrado bilineal. blurT 0 = nítido, 1 = muy difuminado,
        // como el del juego al terminar de abrir el inventario.
        static RenderTexture Blur(RenderTexture src, float blurT)
        {
            int steps = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(blurT) * 5f), 0, 5);
            var outTex = RenderTexture.GetTemporary(src.width, src.height, 0, src.format);
            outTex.filterMode = FilterMode.Bilinear;
            if (steps == 0) { Graphics.Blit(src, outTex); return outTex; }
            var cur = src;
            var temps = new List<RenderTexture>();
            int w = src.width, h = src.height;
            for (int i = 0; i < steps; i++)
            {
                w = Mathf.Max(8, w / 2);
                h = Mathf.Max(8, h / 2);
                var t = RenderTexture.GetTemporary(w, h, 0, src.format);
                t.filterMode = FilterMode.Bilinear;
                Graphics.Blit(cur, t);
                temps.Add(t);
                cur = t;
            }
            for (int i = temps.Count - 2; i >= 0; i--) { Graphics.Blit(cur, temps[i]); cur = temps[i]; }
            Graphics.Blit(cur, outTex);
            foreach (var t in temps) RenderTexture.ReleaseTemporary(t);
            return outTex;
        }
    }
}
