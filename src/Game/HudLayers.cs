using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SilksongVR
{
    // Fase 7: profundidad propia para lo que dibuja HudCamera, que es ortográfica (no tiene paralaje).
    //
    // Como en Sterallax (idea de comportamiento, código propio): por cada ojo se desplazan en horizontal los objetos de
    // cada categoría, en sentidos opuestos en cada ojo, y después se devuelven a su sitio. La separación resultante entre
    // ojos es la que tendría un objeto a esa profundidad:
    //   valor v (pestaña Profundidad): separación en el stage = IPD · v.
    //   v = 0 sobre la pantalla, v = 1 a medio camino hacia ti, v = −1 en el infinito (no se permite pasar de −0,95).
    //   Textos (diálogos, Prompts, Area Title y los PromptMarker del mundo): relativos al plano jugable, no a la pantalla.
    //
    // Categorías (rutas de los volcados F12):
    //   HUD:   HudCamera/In-game/* salvo el inventario, el mapa y los fundidos (máscaras, seda, rosarios, herramientas).
    //   Menús: HudCamera/In-game/Inventory (inventario, mapa, tienda...) y los hijos de UICanvas (pausa, título, opciones).
    //   UI:    los hijos de GenericMessageCanvas (avisos, objetos recogidos).
    // No se mueven los fundidos de pantalla completa (Screen Fader, Masker/Blackout) ni la foto congelada del inventario
    // (ScreenPlane): desplazados dejarían una franja sin cubrir en el borde.
    internal static class HudLayers
    {
        public static float Hud = 0.3f, Ui = 0.2f, Menus = 0.4f;  // ya multiplicadas por la intensidad general
        // Fase 9: tamaño del HUD de las esquinas (los objetos «Anchor ...»: máscaras, seda, rosarios, herramientas) y cuánto
        // se acerca al centro (0 en su sitio, 0,3 un 30 % más cerca). Se escala alrededor de su anclaje, así que crece
        // hacia dentro de la pantalla.
        public static float Size = 1f, Inset = 0f;
        // Textos del mundo (diálogos, carteles «ASCEND», nombres de zona y de personaje). Van relativos al plano jugable, no
        // a la pantalla: si el plano jugable sale hacia ti (PopOut, profundidad automática) y el texto se queda en la
        // pantalla, se dibuja encima de algo que los ojos ven más cerca y cuesta enfocarlo. Text = cuánto más cerca que el
        // plano jugable (misma escala que v); PlayPlane lo pone EyeRenderer cada frame.
        public static float Text = 0.05f, PlayPlane;
        // Tamaño de los cuadros de diálogo (alrededor del centro de arriba de la vista) y cuánto bajan (fracción del alto).
        public static float DialogSize = 1f, DialogLower = 0f;

        enum Kind { Hud, Ui, Menu, Text }

        struct Entry { public Transform t; public Kind kind; public bool pinned, corner, dialog; public Vector2 cornerSign; }

        static bool IsText(string n) => n.Contains("dialogue") || n.Contains("prompts") || n.Contains("area title");

        // Esquina de un anclaje del HUD por su nombre («Anchor TL» arriba a la izquierda...). El objeto del anclaje no tiene
        // por qué estar en la esquina (comprobado: acercarlo al centro desde su posición no lo movía), así que se usa la
        // esquina de la vista como punto fijo.
        static bool CornerOf(string name, out Vector2 sign)
        {
            sign = Vector2.zero;
            string n = name.ToUpperInvariant();
            int sp = n.LastIndexOf(' ');
            string tag = sp >= 0 ? n.Substring(sp + 1) : "";
            if (tag.Length != 2) return false;
            float y = tag[0] == 'T' ? 1f : tag[0] == 'B' ? -1f : tag[0] == 'M' || tag[0] == 'C' ? 0f : float.NaN;
            float x = tag[1] == 'L' ? -1f : tag[1] == 'R' ? 1f : tag[1] == 'M' || tag[1] == 'C' ? 0f : float.NaN;
            if (float.IsNaN(x) || float.IsNaN(y)) return false;
            sign = new Vector2(x, y);
            return true;
        }

        static readonly List<Entry> entries = new List<Entry>();
        static readonly List<Vector3> saved = new List<Vector3>(), savedScale = new List<Vector3>();
        // Lo de In-game que no se desplaza por ojo (fundidos de pantalla completa, el render del mapa): para el HUD
        // flotante también se aparta, o el panel saldría negro en cada fundido.
        static readonly List<Transform> others = new List<Transform>();
        static readonly List<Vector3> savedOthers = new List<Vector3>();
        // HUD flotante: el HUD de la esquina no se dibuja en los ojos (va a su panel).
        public static bool HideCorner;
        static float nextScan;
        static Camera scannedFor;
        static bool logged;

        static bool IsFullScreen(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("fader") || n.Contains("blackout") || n.Contains("masker") || n.Contains("screenplane") || n.Contains("vignette");
        }

        static void Scan(Camera hud)
        {
            entries.Clear();
            others.Clear();
            scannedFor = hud;
            var ingame = hud.transform.Find("In-game");
            if (ingame != null)
            {
                foreach (Transform c in ingame)
                {
                    string n = c.name.ToLowerInvariant();
                    if (IsFullScreen(c.name) || n.Contains("map rendering")) { others.Add(c); continue; }
                    var kind = n.Contains("inventory") ? Kind.Menu : IsText(n) ? Kind.Text : Kind.Hud;
                    Vector2 sign = Vector2.zero;
                    bool corner = kind == Kind.Hud && n.StartsWith("anchor") && CornerOf(c.name, out sign);
                    if (corner && !logged)
                    {
                        var rel = hud.transform.InverseTransformPoint(c.position);
                        Plugin.Log.LogInfo(string.Format("HUD de esquina {0}: esquina ({1}, {2}), posición respecto a la cámara ({3:F2}, {4:F2}), media vista {5:F2} x {6:F2}",
                            c.name, sign.x, sign.y, rel.x, rel.y, hud.orthographicSize * hud.aspect, hud.orthographicSize));
                    }
                    entries.Add(new Entry { t = c, kind = kind, corner = corner, cornerSign = corner ? sign : Vector2.zero, dialog = n.Contains("dialoguemanager") });
                    // Dentro del inventario, lo que cubre toda la pantalla se queda quieto.
                    foreach (var r in c.GetComponentsInChildren<Renderer>(true))
                        if (IsFullScreen(r.name)) entries.Add(new Entry { t = r.transform, kind = kind, pinned = true });
                }
            }
            // Carteles del mundo («ASCEND», «LISTEN»...): los dibuja HudCamera pero no cuelgan de In-game.
            foreach (var pm in Object.FindObjectsOfType<PromptMarker>())
                if (pm != null && (ingame == null || !pm.transform.IsChildOf(ingame))) entries.Add(new Entry { t = pm.transform, kind = Kind.Text });
            AddCanvas("UICanvas", Kind.Menu);
            AddCanvas("GenericMessageCanvas", Kind.Ui);
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo("Profundidad de HUD/UI/menús: " + Describe());
            }
        }

        static void AddCanvas(string name, Kind kind)
        {
            var go = GameObject.Find("_UIManager/" + name);
            if (go == null) return;
            foreach (Transform c in go.transform)
                if (!IsFullScreen(c.name)) entries.Add(new Entry { t = c, kind = kind });
        }

        // Línea del HUD F10: profundidad de los textos y cuánto se movieron en el último ojo (para comprobar que se aplica).
        static float lastTextShift; static int lastTextCount;
        public static string TextStatus() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Textos: v {0:+0.00;-0.00;0} (plano jugable {1:+0.00;-0.00;0} + ajuste {2:+0.00;-0.00;0}), {3} grupos, desplazados {4:+0.000;-0.000;0} uds",
            Mathf.Max(-0.95f, PlayPlane + Text), PlayPlane, Text, lastTextCount, lastTextShift);

        public static string Describe()
        {
            var sb = new StringBuilder();
            foreach (var e in entries)
                if (e.t != null) sb.AppendFormat("{0}{1}={2}; ", e.pinned ? "(fijo) " : "", e.t.name, e.kind);
            return sb.ToString();
        }

        // Desplaza las categorías para el ojo eye (0 izquierdo, 1 derecho). ipd y stageWidth en metros.
        public static void Shift(Camera hud, int eye, float ipd, float stageWidth)
        {
            saved.Clear();
            savedScale.Clear();
            if (hud == null || !hud.orthographic) return;
            if (hud != scannedFor || Time.unscaledTime >= nextScan) { Scan(hud); nextScan = Time.unscaledTime + 1f; }
            float worldWidth = 2f * hud.orthographicSize * hud.aspect;
            var right = hud.transform.right;
            var up = hud.transform.up;
            var camPos = hud.transform.position;
            var fwd = hud.transform.forward;
            bool resize = Mathf.Abs(Size - 1f) > 0.001f || Inset > 0.001f;
            bool dialogResize = Mathf.Abs(DialogSize - 1f) > 0.001f || DialogLower > 0.001f;
            float sign = eye == 0 ? 1f : -1f;  // delante de la pantalla: el ojo izquierdo lo ve más a la derecha
            int textCount = 0;
            foreach (var e in entries)
            {
                if (e.t == null) { saved.Add(Vector3.zero); savedScale.Add(Vector3.one); continue; }
                float v = Mathf.Max(-0.95f, e.kind == Kind.Hud ? Hud : e.kind == Kind.Ui ? Ui : e.kind == Kind.Text ? PlayPlane + Text : Menus);
                float shift = sign * (ipd * v * 0.5f) / Mathf.Max(0.1f, stageWidth) * worldWidth;
                saved.Add(e.t.position);
                savedScale.Add(e.t.localScale);
                if (HideCorner && e.corner)
                {
                    e.t.position += right * (worldWidth * 4f);  // fuera de la vista: va al panel flotante
                    continue;
                }
                if (resize && e.corner)
                {
                    // Escala alrededor de su esquina de la vista y después lo acerca al centro: Inset es la fracción del
                    // camino entre la esquina y el centro.
                    float along = Vector3.Dot(e.t.position - camPos, fwd);
                    var toCorner = right * (e.cornerSign.x * worldWidth * 0.5f) + up * (e.cornerSign.y * hud.orthographicSize);
                    var pivot = camPos + fwd * along + toCorner;
                    e.t.localScale = e.t.localScale * Size;
                    e.t.position = pivot + (e.t.position - pivot) * Size - toCorner * Mathf.Clamp01(Inset);
                }
                if (dialogResize && e.dialog)
                {
                    // Escala alrededor del centro de arriba de la vista (el cuadro sale arriba) y después lo baja.
                    float along = Vector3.Dot(e.t.position - camPos, fwd);
                    var pivot = camPos + fwd * along + up * hud.orthographicSize;
                    e.t.localScale = e.t.localScale * DialogSize;
                    e.t.position = pivot + (e.t.position - pivot) * DialogSize - up * (2f * hud.orthographicSize * Mathf.Clamp01(DialogLower));
                }
                if (e.kind == Kind.Text) { textCount++; lastTextShift = shift; }
                // Lo fijo se mueve al revés que su padre, que ya se ha desplazado antes (va después en la lista).
                e.t.position += right * (e.pinned ? -shift : shift);
            }
            lastTextCount = textCount;
        }

        // HUD flotante: deja en la vista solo el HUD de la esquina, a su tamaño y en su sitio; todo lo demás se aparta.
        public static void ShiftForPanel(Camera hud)
        {
            saved.Clear();
            savedScale.Clear();
            savedOthers.Clear();
            if (hud == null) return;
            if (hud != scannedFor || Time.unscaledTime >= nextScan) { Scan(hud); nextScan = Time.unscaledTime + 1f; }
            var away = hud.transform.right * (4f * 2f * hud.orthographicSize * hud.aspect);
            foreach (var e in entries)
            {
                if (e.t == null) { saved.Add(Vector3.zero); savedScale.Add(Vector3.one); continue; }
                saved.Add(e.t.position);
                savedScale.Add(e.t.localScale);
                if (!e.corner && !e.pinned) e.t.position += away;  // lo fijo va con su padre
            }
            foreach (var t in others)
            {
                savedOthers.Add(t != null ? t.position : Vector3.zero);
                if (t != null) t.position += away;
            }
        }

        public static void Restore()
        {
            for (int i = 0; i < savedOthers.Count && i < others.Count; i++)
                if (others[i] != null) others[i].position = savedOthers[i];
            savedOthers.Clear();
            // En orden inverso: primero lo fijo (hijo) y después su padre.
            for (int i = saved.Count - 1; i >= 0; i--)
                if (i < entries.Count && entries[i].t != null)
                {
                    entries[i].t.position = saved[i];
                    if (i < savedScale.Count) entries[i].t.localScale = savedScale[i];
                }
            saved.Clear();
            savedScale.Clear();
        }

        public static void Forget() { entries.Clear(); others.Clear(); scannedFor = null; logged = false; }
    }
}
