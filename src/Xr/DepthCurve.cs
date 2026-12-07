using UnityEngine;

namespace SilksongVR
{
    // Ideas 6: curva de profundidad en la GPU (ver SVR_CurveInstall en el nativo). Lo que está delante del plano jugable
    // recibe más separación entre ojos, más cuanto más cerca, desplazando sus vértices en la tarjeta gráfica mientras se
    // dibuja cada ojo. No se mueve nada del juego ni cambia el orden de dibujo (los intentos de primer plano que partían el
    // render cambiaban el color o parpadeaban). El enganche tiene que ponerse al arrancar: los shaders que el juego crea
    // antes no se pueden reconocer y se dibujan sin curva.
    internal static class DepthCurve
    {
        public static bool Ready { get; private set; }
        static bool tried;
        static int slot;

        public static void Install(string pluginDir, bool late)
        {
            if (Ready || tried) return;
            tried = true;
            if (!NativeBridge.Load(pluginDir) || NativeBridge.CurveInstall == null)
            {
                Plugin.Log.LogWarning("Curva de profundidad: el DLL nativo no la tiene (" + (NativeBridge.LoadProblem ?? "versión antigua") + ")");
                return;
            }
            var rt = new RenderTexture(4, 4, 0);
            try
            {
                rt.Create();
                Ready = NativeBridge.CurveInstall(rt.GetNativeTexturePtr()) != 0;
            }
            finally
            {
                rt.Release();
                Object.Destroy(rt);
            }
            NativeBridge.DrainLog();
            if (!Ready) Plugin.Log.LogWarning("Curva de profundidad: no se pudo enganchar a D3D11");
            else Plugin.Log.LogInfo("Curva de profundidad: enganchada a D3D11" + (late
                ? " con el juego ya en marcha: los shaders creados antes se dibujan sin curva hasta reiniciar el juego" : ""));
        }

        // Antes de dibujar una cámara del mundo en un ojo: desplazamiento por unidad en x e y (ojo respecto a la cabeza entre la
        // media ventana en el plano de la pantalla), distancias del ojo al plano de la pantalla y al plano jugable, tramo en el
        // que la separación extra crece de 0 al máximo, y separación extra (1 = el doble).
        public static void Begin(float ax, float ay, float wc, float w0, float ramp, float extra)
        {
            slot = (slot + 1) & 15;
            NativeBridge.CurveSet(slot, ax, ay, wc, w0, ramp, extra);
            GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventCurveOn + slot);
        }

        public static void End() => GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventCurveOff);

        static readonly System.Text.StringBuilder stats = new System.Text.StringBuilder(1024);
        public static string Stats()
        {
            if (!Ready || NativeBridge.CurveStats == null) return "Curva de profundidad: sin enganchar";
            NativeBridge.CurveStats(stats, stats.Capacity);
            return "Curva de profundidad: " + stats;
        }
    }
}
