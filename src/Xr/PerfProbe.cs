using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SilksongVR
{
    // Desglose del tiempo de CPU para el log (cada 5 s): cada cámara que Unity dibuja por su cuenta (para el monitor) y cada
    // una de las que dibujamos en los ojos, las partes del HUD y las partes del bucle de la VR que no entran en los otros
    // tiempos. Sirve para encontrar a dónde va el frame cuando las cuentas no cuadran (menú del título tras la actualización).
    internal static class PerfProbe
    {
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static double Now => clock.Elapsed.TotalMilliseconds;

        // Cámaras dibujadas por Unity (fuera de los ojos): de OnPreCull a OnPostRender.
        static readonly Dictionary<Camera, double> started = new Dictionary<Camera, double>();
        static readonly Dictionary<string, float> monitorMs = new Dictionary<string, float>();
        static readonly Dictionary<string, int> monitorCount = new Dictionary<string, int>();
        // Cámaras y partes dibujadas por nosotros en los ojos.
        static readonly Dictionary<string, float> eyeMs = new Dictionary<string, float>();
        static readonly Dictionary<string, float> partMs = new Dictionary<string, float>();
        static bool hooked;
        static int frameAtReset = -1;

        public static void Hook()
        {
            if (hooked) return;
            hooked = true;
            Camera.onPreCull += PreCull;
            Camera.onPostRender += PostRender;
        }

        public static void Unhook()
        {
            if (!hooked) return;
            hooked = false;
            Camera.onPreCull -= PreCull;
            Camera.onPostRender -= PostRender;
            started.Clear();
        }

        static void PreCull(Camera c)
        {
            if (EyeRenderer.InEyeRender || c == null) return;
            started[c] = Now;
        }

        static void PostRender(Camera c)
        {
            if (EyeRenderer.InEyeRender || c == null) return;
            if (!started.TryGetValue(c, out double t0)) return;
            started.Remove(c);
            string n = c.name;
            monitorMs.TryGetValue(n, out float ms);
            monitorMs[n] = ms + (float)(Now - t0);
            monitorCount.TryGetValue(n, out int k);
            monitorCount[n] = k + 1;
        }

        // Tiempo entre frames enviados al casco, en tramos (para ver si alternan rápidos y lentos).
        static readonly float[] edges = { 9f, 12.5f, 17.5f, 25f };
        static readonly int[] buckets = new int[5];
        public static void Interval(float ms)
        {
            int b = 0;
            while (b < edges.Length && ms >= edges[b]) b++;
            buckets[b]++;
        }

        public static double Start() => Now;
        public static void Eye(string camName, double t0) { eyeMs.TryGetValue(camName, out float ms); eyeMs[camName] = ms + (float)(Now - t0); }
        // Lo más largo de cada parte en el intervalo, y qué partes de más de 1 ms caían en los frames largos (los tirones).
        static readonly Dictionary<string, float> partMax = new Dictionary<string, float>();
        static readonly List<string> heavyThisFrame = new List<string>();
        static readonly Dictionary<string, int> longWith = new Dictionary<string, int>();
        static int gcSeen = -1, longFrames;

        public static void Part(string name, double t0)
        {
            float d = (float)(Now - t0);
            partMs.TryGetValue(name, out float ms);
            partMs[name] = ms + d;
            if (!partMax.TryGetValue(name, out float mx) || d > mx) partMax[name] = d;
            if (d > 1f) heavyThisFrame.Add(name);
        }

        // Una vez por frame enviado al casco, con lo que tardó: si fue largo, se apunta lo pesado que llevaba.
        public static void EndFrame(float frameMs, float periodMs)
        {
            int gc = System.GC.CollectionCount(0);
            if (gcSeen >= 0 && gc != gcSeen) heavyThisFrame.Add("recogida de basura (GC)");
            gcSeen = gc;
            if (periodMs > 0f && frameMs > periodMs * 1.5f)
            {
                longFrames++;
                if (heavyThisFrame.Count == 0) heavyThisFrame.Add("nada medido");
                foreach (var n in heavyThisFrame) { longWith.TryGetValue(n, out int k); longWith[n] = k + 1; }
            }
            heavyThisFrame.Clear();
        }

        static void Top(StringBuilder sb, Dictionary<string, float> d, int frames, Dictionary<string, int> counts, int max)
        {
            if (d.Count == 0) { sb.Append("ninguna"); return; }
            var list = new List<KeyValuePair<string, float>>(d);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < list.Count && i < max; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(list[i].Key).Append(' ').Append((list[i].Value / frames).ToString("F2", System.Globalization.CultureInfo.InvariantCulture));
                if (counts != null && counts.TryGetValue(list[i].Key, out int k))
                    sb.Append(" (").Append((k / (float)frames).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)).Append("/frame)");
            }
            if (list.Count > max) sb.Append(", +").Append(list.Count - max);
        }

        // eyeFrames: pares de ojos dibujados en el intervalo.
        public static string Report(int eyeFrames)
        {
            int unityFrames = frameAtReset >= 0 ? Time.frameCount - frameAtReset : 0;
            frameAtReset = Time.frameCount;
            int uf = Mathf.Max(1, unityFrames), ef = Mathf.Max(1, eyeFrames);
            var sb = new StringBuilder(512);
            sb.Append("Desglose de CPU (ms por frame): frames de Unity ").Append(unityFrames).Append(", con ojos ").Append(eyeFrames);
            sb.Append("; cámaras de Unity para el monitor: ");
            Top(sb, monitorMs, uf, monitorCount, 6);
            sb.Append("; en los ojos (2 ojos): ");
            Top(sb, eyeMs, ef, null, 8);
            sb.Append("; partes: ");
            Top(sb, partMs, ef, null, 12);
            sb.Append("; tiempo entre frames: <9 ms ").Append(buckets[0]).Append(", 9-12,5 ").Append(buckets[1]).Append(", 12,5-17,5 ")
              .Append(buckets[2]).Append(", 17,5-25 ").Append(buckets[3]).Append(", más ").Append(buckets[4]);
            System.Array.Clear(buckets, 0, buckets.Length);
            sb.Append("; lo más largo: ");
            var mx = new List<KeyValuePair<string, float>>(partMax);
            mx.Sort((a, b) => b.Value.CompareTo(a.Value));
            for (int i = 0; i < mx.Count && i < 6; i++)
                sb.Append(i > 0 ? ", " : "").Append(mx[i].Key).Append(' ').Append(mx[i].Value.ToString("F1", System.Globalization.CultureInfo.InvariantCulture));
            sb.Append("; frames largos ").Append(longFrames).Append(" con: ");
            if (longWith.Count == 0) sb.Append("-");
            bool first = true;
            foreach (var kv in longWith) { sb.Append(first ? "" : ", ").Append(kv.Key).Append(' ').Append(kv.Value); first = false; }
            partMax.Clear();
            longWith.Clear();
            longFrames = 0;
            monitorMs.Clear();
            monitorCount.Clear();
            eyeMs.Clear();
            partMs.Clear();
            return sb.ToString();
        }
    }
}
