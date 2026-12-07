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

        struct Entry { public Transform t; public Kind kind; public bool pinned, corner, dialog; public Vector2 cornerSign; public List<TMProOld.TMP_Text> texts; }

        // Textos de un grupo suelto (para el esmerilado): los TMP de debajo, sin los del recuadro de diálogo.
        static List<TMProOld.TMP_Text> LooseTexts(Transform t)
        {
            var list = new List<TMProOld.TMP_Text>();
            var box = t.Find("DialogueBox");
            foreach (var x in t.GetComponentsInChildren<TMProOld.TMP_Text>(true))
                if (box == null || !x.transform.IsChildOf(box)) list.Add(x);
            return list;
        }

        static readonly Vector3[] corners = new Vector3[4];

        // Rectángulo en la vista (0..1) y alfa de los textos visibles de un grupo, o alfa 0 si no hay ninguno.
        static TextFrost.Panel PanelOf(Camera hud, List<TMProOld.TMP_Text> texts, float dxView)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue, alpha = 0f, lineH = 0f;
            foreach (var t in texts)
            {
                if (t == null || !t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) continue;
                float a = t.color.a;
                if (t is TMProOld.TextMeshProUGUI) { if (t.canvasRenderer != null) a *= t.canvasRenderer.GetInheritedAlpha(); }
                else { var r = t.GetComponent<Renderer>(); if (r != null && !r.enabled) continue; }
                if (a <= 0.02f) continue;
                var b = t.textBounds;
                if (b.size.x <= 0f || b.size.y <= 0f) continue;
                var c = b.center; var e = b.extents;
                corners[0] = t.transform.TransformPoint(new Vector3(c.x - e.x, c.y - e.y, c.z));
                corners[1] = t.transform.TransformPoint(new Vector3(c.x + e.x, c.y - e.y, c.z));
                corners[2] = t.transform.TransformPoint(new Vector3(c.x + e.x, c.y + e.y, c.z));
                corners[3] = t.transform.TransformPoint(new Vector3(c.x - e.x, c.y + e.y, c.z));
                float ty0 = float.MaxValue, ty1 = float.MinValue;
                foreach (var w in corners)
                {
                    var v = hud.WorldToViewportPoint(w);
                    x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y);
                    ty0 = Mathf.Min(ty0, v.y); ty1 = Mathf.Max(ty1, v.y);
                }
                int lines = Mathf.Max(1, t.textInfo != null ? t.textInfo.lineCount : 1);
                lineH = Mathf.Max(lineH, (ty1 - ty0) / lines);
                alpha = Mathf.Max(alpha, a);
            }
            if (alpha <= 0f || x1 <= x0) return new TextFrost.Panel();
            return new TextFrost.Panel { rect = Rect.MinMaxRect(x0 + dxView, y0, x1 + dxView, y1), alpha = alpha, lineHeight = lineH };
        }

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

        // Relieve en la GPU (curva de profundidad en modo ortográfico): profundidad de referencia del grupo a la vista, el
        // inventario si está abierto y si no el HUD de la esquina (mediana de la distancia a HudCamera de sus renderers).
        public static float Relief;
        public static bool ReliefOn;  // este ojo se dibuja con relieve (lo pone EyeRenderer antes de Shift)

        // v que el relieve suma a algo a la profundidad d de HudCamera: lo mismo que hace el shader (0,05 · Relief por unidad
        // delante de la referencia, hasta 4 unidades y a 0 a las 8).
        static float ReliefV(float d)
        {
            if (!ReliefOn) return 0f;
            float r = FocusDepth - d, ar = Mathf.Abs(r);
            float f = ar <= 4f ? r : Mathf.Sign(r) * Mathf.Max(0f, 8f - ar);
            return 0.05f * Relief * f;
        }

        // Textos sueltos (nombres de zona, carteles del mundo, mensajes de recuerdos y de la aguja, avisos): se dibujan encima
        // de todo, así que si su profundidad los deja detrás de lo que tapan (el primer plano, que con la profundidad de lo
        // cercano sale mucho) la vista no consigue fusionarlos. Con TextFloor no bajan de lo más cercano de la sala + un
        // margen (NearPlane lo pone EyeRenderer cada frame, con la separación extra de la curva). Los diálogos con recuadro
        // tapan lo que hay detrás y se quedan con su profundidad.
        public static bool TextFloor = true;
        public static float NearPlane;
        const float FloorMargin = 0.05f, FloorMax = 1.5f;  // 1,5: a 1/2,5 de la distancia de la pantalla
        static int raisedCount;
        static float lastFloor;
        static readonly List<Renderer> dialogBox = new List<Renderer>();

        static bool DialogBoxShown()
        {
            foreach (var r in dialogBox)
                if (r != null && r.enabled && r.isVisible && r.gameObject.activeInHierarchy) return true;
            return false;
        }
        public static float FocusDepth = 36f;
        static string focusName = "-";
        static float focusLo, focusHi, nextFocus, nextRendererScan;
        static int focusCount;
        static readonly List<Renderer> invRenderers = new List<Renderer>(), hudRenderers = new List<Renderer>();
        static readonly List<float> depths = new List<float>();

        static bool Measure(List<Renderer> rs, Vector3 camPos, Vector3 fwd, int minCount)
        {
            depths.Clear();
            foreach (var r in rs)
                if (r != null && r.enabled && r.isVisible && r.gameObject.activeInHierarchy) depths.Add(Vector3.Dot(r.bounds.center - camPos, fwd));
            if (depths.Count < minCount) return false;
            depths.Sort();
            FocusDepth = Mathf.Lerp(FocusDepth, depths[depths.Count / 2], focusCount == depths.Count ? 0.5f : 1f);
            focusLo = depths[0];
            focusHi = depths[depths.Count - 1];
            focusCount = depths.Count;
            return true;
        }

        // Cada cuarto de segundo: qué grupo está a la vista y su profundidad.
        static void UpdateFocus(Camera hud)
        {
            if (Time.unscaledTime < nextFocus) return;
            nextFocus = Time.unscaledTime + 0.25f;
            if (Time.unscaledTime >= nextRendererScan)
            {
                nextRendererScan = Time.unscaledTime + 5f;
                invRenderers.Clear();
                hudRenderers.Clear();
                foreach (var e in entries)
                {
                    if (e.t == null || e.pinned) continue;
                    if (e.corner) hudRenderers.AddRange(e.t.GetComponentsInChildren<Renderer>(true));
                    else if (e.kind == Kind.Menu && e.t.name.ToLowerInvariant().Contains("inventory")) invRenderers.AddRange(e.t.GetComponentsInChildren<Renderer>(true));
                }
            }
            var camPos = hud.transform.position;
            var fwd = hud.transform.forward;
            if (Measure(invRenderers, camPos, fwd, 6)) focusName = "inventario";
            else if (Measure(hudRenderers, camPos, fwd, 1)) focusName = "HUD";
            else focusName = "-";
        }

        public static string ReliefStatus() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Relieve del HUD: {0:0%}, grupo a la vista {1} ({2} renderers, profundidad {3:F1} a {4:F1}, referencia {5:F1})",
            Relief, focusName, focusCount, focusLo, focusHi, FocusDepth);

        static readonly List<Entry> entries = new List<Entry>();
        static readonly List<Vector3> saved = new List<Vector3>(), savedScale = new List<Vector3>();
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
            dialogBox.Clear();
            scannedFor = hud;
            var ingame = hud.transform.Find("In-game");
            if (ingame != null)
            {
                foreach (Transform c in ingame)
                {
                    string n = c.name.ToLowerInvariant();
                    if (IsFullScreen(c.name) || n.Contains("map rendering")) continue;
                    var kind = n.Contains("inventory") ? Kind.Menu : IsText(n) ? Kind.Text : Kind.Hud;
                    Vector2 sign = Vector2.zero;
                    bool corner = kind == Kind.Hud && n.StartsWith("anchor") && CornerOf(c.name, out sign);
                    if (corner && !logged)
                    {
                        var rel = hud.transform.InverseTransformPoint(c.position);
                        Plugin.Log.LogInfo(string.Format("HUD de esquina {0}: esquina ({1}, {2}), posición respecto a la cámara ({3:F2}, {4:F2}), media vista {5:F2} x {6:F2}",
                            c.name, sign.x, sign.y, rel.x, rel.y, hud.orthographicSize * hud.aspect, hud.orthographicSize));
                    }
                    entries.Add(new Entry { t = c, kind = kind, corner = corner, cornerSign = corner ? sign : Vector2.zero, dialog = n.Contains("dialoguemanager"),
                        texts = kind == Kind.Text ? LooseTexts(c) : null });
                    if (n.Contains("dialoguemanager"))
                    {
                        var box = c.Find("DialogueBox");
                        if (box != null) dialogBox.AddRange(box.GetComponentsInChildren<Renderer>(true));
                    }
                    // Dentro del inventario, lo que cubre toda la pantalla se queda quieto.
                    foreach (var r in c.GetComponentsInChildren<Renderer>(true))
                        if (IsFullScreen(r.name)) entries.Add(new Entry { t = r.transform, kind = kind, pinned = true });
                }
            }
            // Carteles del mundo («ASCEND», «LISTEN»...): los dibuja HudCamera pero no cuelgan de In-game.
            foreach (var pm in Object.FindObjectsOfType<PromptMarker>())
                if (pm != null && (ingame == null || !pm.transform.IsChildOf(ingame))) entries.Add(new Entry { t = pm.transform, kind = Kind.Text, texts = LooseTexts(pm.transform) });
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
                if (!IsFullScreen(c.name)) entries.Add(new Entry { t = c, kind = kind, texts = kind == Kind.Ui ? LooseTexts(c) : null });
        }

        // Línea del HUD F10: profundidad de los textos y cuánto se movieron en el último ojo (para comprobar que se aplica).
        static float lastTextShift; static int lastTextCount;
        public static string TextStatus() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Textos: v {0:+0.00;-0.00;0} (plano jugable {1:+0.00;-0.00;0} + ajuste {2:+0.00;-0.00;0}), {3} grupos, desplazados {4:+0.000;-0.000;0} uds; "
            + "lo más cercano {5:+0.00;-0.00;0}, suelo de los textos sueltos {6}, {7} subidos en el último ojo",
            Mathf.Max(-0.95f, PlayPlane + Text), PlayPlane, Text, lastTextCount, lastTextShift, NearPlane,
            TextFloor ? lastFloor.ToString("+0.00;-0.00;0", System.Globalization.CultureInfo.InvariantCulture) : "apagado", raisedCount)
            + "; " + TextFrost.Status();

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
            if (Relief > 0.01f) UpdateFocus(hud);
            float worldWidth = 2f * hud.orthographicSize * hud.aspect;
            var right = hud.transform.right;
            var up = hud.transform.up;
            var camPos = hud.transform.position;
            var fwd = hud.transform.forward;
            bool resize = Mathf.Abs(Size - 1f) > 0.001f || Inset > 0.001f;
            bool dialogResize = Mathf.Abs(DialogSize - 1f) > 0.001f || DialogLower > 0.001f;
            float sign = eye == 0 ? 1f : -1f;  // delante de la pantalla: el ojo izquierdo lo ve más a la derecha
            int textCount = 0;
            float floor = Mathf.Min(FloorMax, NearPlane + FloorMargin);
            lastFloor = floor;
            bool boxShown = DialogBoxShown();
            int raised = 0;
            TextFrost.Panels.Clear();
            TextFrost.Candidates = 0;
            bool frost = TextFrost.Amount > 0.01f;
            foreach (var e in entries)
            {
                if (e.t == null) { saved.Add(Vector3.zero); savedScale.Add(Vector3.one); continue; }
                float v = Mathf.Max(-0.95f, e.kind == Kind.Hud ? Hud : e.kind == Kind.Ui ? Ui : e.kind == Kind.Text ? PlayPlane + Text : Menus);
                bool loose = (e.kind == Kind.Text || e.kind == Kind.Ui) && !(e.dialog && boxShown);
                float rv = loose ? ReliefV(Vector3.Dot(e.t.position - camPos, fwd)) : 0f;
                // Lo que vaya a sumar o restar el relieve en la GPU cuenta: el suelo es para la profundidad final.
                if (TextFloor && loose && v + rv < floor) { v = floor - rv; raised++; }
                float shift = sign * (ipd * v * 0.5f) / Mathf.Max(0.1f, stageWidth) * worldWidth;
                saved.Add(e.t.position);
                savedScale.Add(e.t.localScale);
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
                if (frost && loose && e.texts != null && e.texts.Count > 0)
                {
                    TextFrost.Candidates += e.texts.Count;
                    // El panel va donde acaba el texto en este ojo, también con lo que lo mueva el relieve en la GPU.
                    float dxView = sign * ipd * rv / Mathf.Max(0.1f, stageWidth) * 0.5f;
                    var p = PanelOf(hud, e.texts, dxView);
                    if (p.alpha > 0f) TextFrost.Panels.Add(p);
                }
            }
            lastTextCount = textCount;
            raisedCount = raised;
        }

        public static void Restore()
        {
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

        public static void Forget() { entries.Clear(); invRenderers.Clear(); hudRenderers.Clear(); nextRendererScan = 0f; scannedFor = null; logged = false; }
    }
}
