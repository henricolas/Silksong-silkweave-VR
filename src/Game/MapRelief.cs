using System.Collections.Generic;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace SilksongVR
{
    // Ideas 3 (última lluvia): relieve del mapa. El juego dibuja el mapa (rápido y del inventario) con sus propias cámaras
    // ortográficas (Map Camera y Decorator Camera, bajo HudCamera/In-game/Game Map Rendering) en una textura que una malla
    // enseña en el HUD; todas sus piezas están a la misma profundidad, así que se ve plano. Aquí, en cada ojo, esas cámaras
    // se vuelven a dibujar con las piezas desplazadas de lado según su nivel: las salas en su sitio, los nombres de zona
    // un poco delante y los iconos (marcadores, bancos, la brújula de Hornet...) más delante. Se restauran justo después; no
    // son objetos con física, como el HUD que ya mueve HudLayers.
    internal static class MapRelief
    {
        public static float Amount = 1f;
        const float StepV = 0.12f;  // separación (en la escala de HudLayers: fracción del IPD) por nivel, al 100 %

        struct Item { public Transform t; public float level; }
        static readonly List<Item> items = new List<Item>();
        static readonly List<Vector3> savedPos = new List<Vector3>();
        static readonly List<Camera> cams = new List<Camera>();
        static readonly HashSet<Renderer> displays = new HashSet<Renderer>();
        static readonly Dictionary<Transform, float> applied = new Dictionary<Transform, float>();
        static readonly List<Renderer> rs = new List<Renderer>();
        static Camera scannedHud;
        // La cámara del mapa (sus piezas cuelgan de su padre) y la de decoraciones. Tras la actualización grande del juego hay
        // una tercera cámara con CameraRenderToMesh y, ordenadas por profundidad, la primera ya no era la del mapa: se buscaba
        // en el padre equivocado y salían 0 piezas (los iconos dejaron de verse delante del mapa).
        static Camera mapCam, decorCam;
        static string camsLogged = "";
        static float nextCamScan, nextItemScan, nextLog;
        static int lastLoggedCount = -1;
        static string status = "sin mapa a la vista";
        static readonly int[] levelCount = new int[3];
        static readonly StringBuilder[] samples = { new StringBuilder(), new StringBuilder(), new StringBuilder() };
        static readonly System.Reflection.FieldInfo meshField = AccessTools.Field(typeof(CameraRenderToMesh), "meshRenderer");

        public static string Status() => "Relieve del mapa: " + (Amount > 0.01f ? status : "apagado");

        static void ScanCams(Camera hud)
        {
            cams.Clear();
            displays.Clear();
            foreach (var crm in hud.GetComponentsInChildren<CameraRenderToMesh>(true))
            {
                var c = crm.GetComponent<Camera>();
                if (c != null && c.orthographic) cams.Add(c);
                if (meshField != null && meshField.GetValue(crm) is Renderer mr && mr != null) displays.Add(mr);
            }
            cams.Sort((a, b) => a.depth.CompareTo(b.depth));
            mapCam = cams.Find(c => c.name.IndexOf("Map Camera", System.StringComparison.OrdinalIgnoreCase) >= 0);
            decorCam = cams.Find(c => c.name.IndexOf("Decor", System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (mapCam == null)
            {
                // Sin nombres conocidos: la que tenga más renderers bajo su padre.
                int best = -1;
                foreach (var c in cams)
                {
                    int n = c.transform.parent != null ? c.transform.parent.GetComponentsInChildren<Renderer>(true).Length : 0;
                    if (n > best) { best = n; mapCam = c; }
                }
            }
            if (decorCam == null && cams.Count > 1) decorCam = cams[cams.Count - 1] != mapCam ? cams[cams.Count - 1] : null;
            var sb = new StringBuilder();
            foreach (var c in cams)
                sb.Append(c.transform.parent != null ? c.transform.parent.name + "/" : "").Append(c.name).Append('(').Append(c.depth)
                  .Append(c == mapCam ? ", mapa" : c == decorCam ? ", decoraciones" : "").Append("); ");
            string list = sb.ToString();
            if (list != camsLogged)
            {
                camsLogged = list;
                Plugin.Log.LogInfo("Cámaras del mapa: " + list);
            }
        }

        static bool Has(string n, string[] keys)
        {
            foreach (var k in keys) if (n.Contains(k)) return true;
            return false;
        }

        static readonly string[] IconKeys = { "compass", "marker", "pin", "icon", "bench", "pointer", "shop", "flea", "quest", "you are", "player", "location", "spot" };

        // 0 salas y fondo, 1 nombres de zona y lo que dibuja la cámara de decoraciones, 2 iconos.
        static int Level(Renderer r, Camera decor)
        {
            string n = r.name.ToLowerInvariant();
            var parent = r.transform.parent;
            string p = parent != null ? parent.name.ToLowerInvariant() : "";
            if (p.StartsWith("game_map")) p = "";
            if (n.Contains("shade") || n.Contains("fader") || n.Contains("backboard")) return 0;  // sombreados y fundidos del mapa: grandes
            if (r.GetComponent<TMProOld.TMP_Text>() != null || r.GetComponent<TextMesh>() != null || n.Contains("name") || n.Contains("label")) return 1;
            if (Has(n, IconKeys) || Has(p, IconKeys)) return 2;
            if (decor != null)
            {
                float d = Vector3.Dot(r.bounds.center - decor.transform.position, decor.transform.forward);
                if (d >= decor.nearClipPlane && d <= decor.farClipPlane) return 1;
            }
            return 0;
        }

        static int Depth(Transform t)
        {
            int d = 0;
            for (; t != null; t = t.parent) d++;
            return d;
        }

        // Plan de desplazamientos: por cada renderer, su nivel menos lo que ya le dan sus padres (que se mueven antes).
        static void ScanItems()
        {
            items.Clear();
            applied.Clear();
            rs.Clear();
            for (int k = 0; k < 3; k++) { levelCount[k] = 0; samples[k].Length = 0; }
            if (mapCam == null) return;
            var root = mapCam.transform.parent;
            if (root == null) return;
            Camera decor = decorCam;
            root.GetComponentsInChildren(false, rs);
            rs.RemoveAll(r => r == null || displays.Contains(r) || !r.enabled);
            rs.Sort((a, b) => Depth(a.transform).CompareTo(Depth(b.transform)));
            foreach (var r in rs)
            {
                var t = r.transform;
                if (applied.ContainsKey(t)) continue;
                int level = Level(r, decor);
                levelCount[level]++;
                if (samples[level].Length < 300) samples[level].Append(r.name).Append("; ");
                float inherited = 0f;
                for (var a = t.parent; a != null && a != root; a = a.parent)
                    if (applied.TryGetValue(a, out float v)) inherited += v;
                float delta = level - inherited;
                applied[t] = delta;
                if (Mathf.Abs(delta) > 1e-3f) items.Add(new Item { t = t, level = delta });
            }
        }

        // Antes de dibujar HudCamera en el ojo eye: vuelve a dibujar las cámaras del mapa con el relieve de ese ojo.
        public static void Render(Camera hud, int eye, float ipd, float stageWidth)
        {
            if (Amount <= 0.01f || hud == null) return;
            // Sin separación (modo 2D, cinemáticas) se dibuja igual, sin mover nada: el monitor ya no lo dibuja (AddHideable).
            bool stereo = ipd > 0.001f && stageWidth > 0.01f;
            if (hud != scannedHud || Time.unscaledTime >= nextCamScan) { ScanCams(hud); scannedHud = hud; nextCamScan = Time.unscaledTime + 5f; }
            bool any = false;
            foreach (var c in cams) if (c != null && c.isActiveAndEnabled) { any = true; break; }
            if (!any) { status = "sin mapa a la vista"; nextItemScan = 0f; return; }
            if (eye == 0 && Time.unscaledTime >= nextItemScan)
            {
                double t0 = PerfProbe.Start();
                ScanItems();
                PerfProbe.Part("mapa: recorrido de piezas", t0);
                nextItemScan = Time.unscaledTime + 1f;
                status = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "{0:0%}, {1} cámaras, piezas: salas {2}, nombres {3}, iconos {4}; se mueven {5}",
                    Amount, cams.Count, levelCount[0], levelCount[1], levelCount[2], items.Count);
                int total = levelCount[0] + levelCount[1] + levelCount[2];
                if (total != lastLoggedCount && Time.unscaledTime >= nextLog)
                {
                    lastLoggedCount = total;
                    nextLog = Time.unscaledTime + 10f;
                    Plugin.Log.LogInfo(Status() + ". Ejemplos de salas: " + samples[0] + " | nombres: " + samples[1] + " | iconos: " + samples[2]);
                }
            }
            if (items.Count == 0 || !stereo)
            {
                if (eye == 0) foreach (var c in cams) if (c != null && c.isActiveAndEnabled) c.Render();
                return;
            }
            var cam0 = mapCam != null ? mapCam : cams[0];
            float worldWidth = 2f * cam0.orthographicSize * cam0.aspect;
            float sign = eye == 0 ? 1f : -1f;  // delante de la pantalla: el ojo izquierdo lo ve más a la derecha
            float unit = sign * ipd * StepV * Amount * 0.5f / stageWidth * worldWidth;
            var right = cam0.transform.right;
            savedPos.Clear();
            foreach (var it in items)
            {
                if (it.t == null) { savedPos.Add(Vector3.zero); continue; }
                savedPos.Add(it.t.localPosition);  // local: los hijos de algo movido se restauran bien en cualquier orden
                it.t.position += right * (unit * it.level);
            }
            try
            {
                foreach (var c in cams)
                    if (c != null && c.isActiveAndEnabled) c.Render();
            }
            finally
            {
                for (int k = items.Count - 1; k >= 0; k--)
                    if (items[k].t != null) items[k].t.localPosition = savedPos[k];
            }
        }

        // Para «Monitor: copia del casco»: con el relieve, el juego no necesita dibujar el mapa una vez más para el monitor.
        public static void AddHideable(List<Camera> list)
        {
            if (Amount <= 0.01f) return;
            foreach (var c in cams) if (c != null) list.Add(c);
        }

        public static void Forget() { cams.Clear(); items.Clear(); mapCam = decorCam = null; scannedHud = null; nextItemScan = 0f; lastLoggedCount = -1; }
    }
}
