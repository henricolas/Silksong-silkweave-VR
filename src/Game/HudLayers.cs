using System.Collections.Generic;
using System.Text;
using HarmonyLib;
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
        // Textos sin profundidad: todos los textos (diálogos, carteles, nombres de zona, mensajes y avisos) en el plano de la
        // pantalla, igual en los dos ojos; se descuenta lo que les mueva el relieve en la GPU. Solo con TextScene apagada.
        public static bool TextFlat;
        // Textos según la escena (ver UpdateSceneTexts): cada texto va un poco por delante de lo más cercano que tiene debajo,
        // y los carteles de interacción además a la profundidad del punto del mundo que siguen. Medido en una captura: con
        // la convergencia automática y la perspectiva toda la escena queda delante de la pantalla (fondo −40 px, Hornet −52,
        // primer plano −100 a −170), así que un texto en la pantalla (+6 px) quedaba detrás de todo lo que tapa.
        // TextMinDistance: nunca más cerca de los ojos que estos metros.
        public static bool TextScene = true;
        public static float TextMinDistance = 1f;

        enum Kind { Hud, Ui, Menu, Text }

        struct Entry { public Transform t; public Kind kind; public bool pinned, corner, dialog; public Vector2 cornerSign; public TMProOld.TMP_Text[] texts; public PromptMarker prompt; }

        // Se ve de verdad: activo, con texto y sin estar fundido. DialogueManager tiene siempre activos textos de muestra
        // («Primary Text», «Dialogue text kasjdjds...») a alfa 0 en sus grupos de fundido: contados como visibles, el grupo
        // ocupaba media pantalla y su profundidad se calculaba aunque no hubiera ningún diálogo.
        static bool TextVisible(TMProOld.TMP_Text t)
        {
            if (t == null || !t.isActiveAndEnabled || string.IsNullOrEmpty(t.text)) return false;
            if (t.color.a < 0.05f) return false;
            var fade = t.GetComponentInParent<TeamCherry.NestedFadeGroup.NestedFadeGroupBase>();
            return fade == null || fade.AlphaTotal >= 0.05f;
        }

        // Profundidad media (distancia a HudCamera) de los textos visibles de un grupo; false si no hay ninguno.
        static bool TextDepth(Entry e, Vector3 camPos, Vector3 fwd, out float d)
        {
            d = 0f;
            int n = 0;
            if (e.texts != null)
                foreach (var t in e.texts)
                    if (TextVisible(t))
                    {
                        d += Vector3.Dot(t.transform.position - camPos, fwd);
                        n++;
                    }
            if (n == 0) return false;
            d /= n;
            return true;
        }

        static string flatInfo = "";
        static readonly StringBuilder flatSb = new StringBuilder();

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

        static readonly List<Renderer> dialogBox = new List<Renderer>();

        // Referencia del relieve, ventana (medio ancho, en unidades de profundidad) y fuerza relativa. El HUD de la esquina:
        // mediana, ±4, fuerza 1. El inventario tiene piezas a varias profundidades muy separadas (fondo hacia 38, iconos y
        // textos hacia 7-12, según la pestaña): con la mediana y ±4 la referencia saltaba de un grupo a otro y el otro se
        // quedaba plano. Ahí la ventana cubre del percentil 10 al 90 (sin el mapa del fondo, a 141) con la referencia en el
        // centro, y la fuerza baja si la ventana pasa de ±6 para que el relieve total no supere 1,5 veces el del HUD.
        public static float FocusDepth = 36f, FocusRange = 4f, FocusGain = 1f;
        const float InvMaxDepth = 80f, HudRange = 4f, MaxSpread = 6f, MaxRange = 20f;
        static string depthHistogram = "";
        static string focusName = "-";
        static float focusLo, focusHi, nextFocus, nextRendererScan;
        static int focusCount;
        static readonly List<Renderer> invRenderers = new List<Renderer>(), hudRenderers = new List<Renderer>();
        static readonly List<float> depths = new List<float>();

        static bool Measure(List<Renderer> rs, Vector3 camPos, Vector3 fwd, int minCount, bool spread, string name)
        {
            depths.Clear();
            foreach (var r in rs)
                if (r != null && r.enabled && r.isVisible && r.gameObject.activeInHierarchy)
                {
                    float d = Vector3.Dot(r.bounds.center - camPos, fwd);
                    if (!spread || d < InvMaxDepth) depths.Add(d);
                }
            if (depths.Count < minCount) return false;
            depths.Sort();
            float center, range;
            if (spread)
            {
                float p10 = depths[depths.Count / 10], p90 = depths[(depths.Count * 9) / 10];
                center = 0.5f * (p10 + p90);
                range = Mathf.Clamp(0.5f * (p90 - p10) + 0.5f, HudRange, MaxRange);
            }
            else
            {
                center = depths[depths.Count / 2];
                range = HudRange;
            }
            float gain = Mathf.Min(1f, MaxSpread / range);
            // Al cambiar de grupo, directamente; dentro del mismo, poco a poco (sin saltos al cambiar de pestaña).
            float t = name == focusName ? 0.35f : 1f;
            FocusDepth = Mathf.Lerp(FocusDepth, center, t);
            FocusRange = Mathf.Lerp(FocusRange, range, t);
            FocusGain = Mathf.Lerp(FocusGain, gain, t);
            focusLo = depths[0];
            focusHi = depths[depths.Count - 1];
            focusCount = depths.Count;
            if (spread && name != focusName) depthHistogram = Histogram();
            return true;
        }

        // Profundidades redondeadas y cuántas piezas hay en cada una (para el log, al abrir el inventario).
        static string Histogram()
        {
            var sb = new StringBuilder();
            int i = 0;
            while (i < depths.Count)
            {
                int d = Mathf.RoundToInt(depths[i]), n = 0;
                while (i < depths.Count && Mathf.RoundToInt(depths[i]) == d) { i++; n++; }
                sb.Append(d).Append('×').Append(n).Append(' ');
            }
            return sb.ToString();
        }

        // Cada cuarto de segundo: qué grupo está a la vista y su profundidad.
        static void UpdateFocus(Camera hud)
        {
            if (Time.unscaledTime < nextFocus) return;
            nextFocus = Time.unscaledTime + 0.25f;
            if (Time.unscaledTime >= nextRendererScan)
            {
                double t0 = PerfProbe.Start();
                nextRendererScan = Time.unscaledTime + 10f;
                invRenderers.Clear();
                hudRenderers.Clear();
                foreach (var e in entries)
                {
                    if (e.t == null || e.pinned) continue;
                    if (e.corner) hudRenderers.AddRange(e.t.GetComponentsInChildren<Renderer>(true));
                    else if (e.kind == Kind.Menu && e.t.name.ToLowerInvariant().Contains("inventory")) invRenderers.AddRange(e.t.GetComponentsInChildren<Renderer>(true));
                }
                PerfProbe.Part("HUD: renderers del relieve", t0);
            }
            var camPos = hud.transform.position;
            var fwd = hud.transform.forward;
            if (Measure(invRenderers, camPos, fwd, 6, true, "inventario")) focusName = "inventario";
            else if (Measure(hudRenderers, camPos, fwd, 1, false, "HUD")) focusName = "HUD";
            else focusName = "-";
        }

        public static string ReliefStatus() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Relieve del HUD: {0:0%}, grupo a la vista {1} ({2} renderers, profundidad {3:F1} a {4:F1}, referencia {5:F1} ±{6:F1}, fuerza {7:0%})",
            Relief, focusName, focusCount, focusLo, focusHi, FocusDepth, FocusRange, FocusGain)
            + (focusName == "inventario" && depthHistogram.Length > 0 ? "; profundidades al abrirlo: " + depthHistogram : "");

        static readonly List<Entry> entries = new List<Entry>();
        static readonly List<Vector3> saved = new List<Vector3>(), savedScale = new List<Vector3>();
        static readonly List<bool> touched = new List<bool>();
        // Fase 10 (Steam Frame sin PC): la separación del grupo HUD (vida, seda, mapa rápido) la pone la proyección de
        // HudCamera en vez de mover sus objetos, y a los demás grupos solo se les mueve la diferencia. Mover un objeto de un
        // canvas obliga a Unity a rehacer el lote de ese canvas: dos veces por ojo (mover y devolver). En el Frame el HUD
        // costaba unos 6 ms por frame. Lo que HudCamera dibuja fuera de los grupos también se desplaza con la proyección
        // (antes se quedaba en el plano de la pantalla); son fundidos a pantalla completa y similares.
        public static bool CameraShift = true;

        // Desplazamiento (unidades del mundo, hacia la derecha de HudCamera) que pone la proyección en este ojo.
        public static float BaseShift(Camera hud, int eye, float ipd, float stageWidth)
        {
            if (!CameraShift || hud == null || !hud.orthographic) return 0f;
            float worldWidth = 2f * hud.orthographicSize * hud.aspect;
            float sign = eye == 0 ? 1f : -1f;
            return sign * (ipd * Mathf.Max(-0.95f, Hud) * 0.5f) / Mathf.Max(0.1f, stageWidth) * worldWidth;
        }
        static float nextScan;
        static Camera scannedFor;
        static bool logged;

        static bool IsFullScreen(string n)
        {
            n = n.ToLowerInvariant();
            return n.Contains("fader") || n.Contains("blackout") || n.Contains("masker") || n.Contains("screenplane") || n.Contains("vignette");
        }

        // Recorrido de los grupos de HudCamera. La parte fija (grupos de In-game con todos sus renderers, también los ocultos
        // del inventario, y los canvas de _UIManager) cuesta unos 4 ms: se rehace al cambiar de HudCamera o de escena, si algún
        // grupo se destruyó y cada 30 s. Los carteles del mundo (PromptMarker) los apunta SceneRegistry al activarse (buscarlos costaba 7 ms).
        static readonly List<Entry> fixedEntries = new List<Entry>();
        static readonly List<Renderer> fixedDialogBox = new List<Renderer>();
        static Camera fixedFor;
        static float nextFixed;
        static int fixedEpoch = -1;

        static void Scan(Camera hud)
        {
            double t0 = PerfProbe.Start();
            bool lost = false;
            foreach (var e in fixedEntries) if (e.t == null) { lost = true; break; }
            if (hud != fixedFor || fixedEpoch != RoomDepth.SceneEpoch || Time.unscaledTime >= nextFixed || lost)
            {
                SceneRegistry.Prune();
                ScanFixed(hud);
                fixedFor = hud;
                fixedEpoch = RoomDepth.SceneEpoch;
                nextFixed = Time.unscaledTime + 30f;
                PerfProbe.Part("HUD: recorrido de grupos", t0);
                t0 = PerfProbe.Start();
            }
            scannedFor = hud;
            entries.Clear();
            entries.AddRange(fixedEntries);
            dialogBox.Clear();
            dialogBox.AddRange(fixedDialogBox);
            var ingame = hud.transform.Find("In-game");
            // Carteles del mundo («ASCEND», «LISTEN»...): los dibuja HudCamera pero no cuelgan de In-game.
            foreach (var pm in SceneRegistry.Prompts)
                if (pm != null && (ingame == null || !pm.transform.IsChildOf(ingame)))
                    entries.Add(new Entry { t = pm.transform, kind = Kind.Text, texts = pm.GetComponentsInChildren<TMProOld.TMP_Text>(true), prompt = pm });
            PerfProbe.Part("HUD: carteles del mundo", t0);
            if (!logged)
            {
                logged = true;
                Plugin.Log.LogInfo("Profundidad de HUD/UI/menús: " + Describe());
            }
        }

        static void ScanFixed(Camera hud)
        {
            var entries = fixedEntries;
            var dialogBox = fixedDialogBox;
            entries.Clear();
            dialogBox.Clear();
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
                        texts = kind == Kind.Text ? c.GetComponentsInChildren<TMProOld.TMP_Text>(true) : null });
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
            AddCanvas("UICanvas", Kind.Menu);
            AddCanvas("GenericMessageCanvas", Kind.Ui);
        }

        static void AddCanvas(string name, Kind kind)
        {
            var go = GameObject.Find("_UIManager/" + name);
            if (go == null) return;
            foreach (Transform c in go.transform)
                if (!IsFullScreen(c.name))
                    fixedEntries.Add(new Entry { t = c, kind = kind, texts = kind == Kind.Ui ? c.GetComponentsInChildren<TMProOld.TMP_Text>(true) : null });
        }

        // Línea del HUD F10 y del log: cómo se colocan los textos.
        static float lastTextShift; static int lastTextCount;
        public static string TextStatus()
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            if (TextScene)
                return string.Format(ci, "Textos: según la escena (no más cerca de {0:F1} m = v {1:+0.00}, margen {2:+0.00;-0.00;0}, plano jugable {3:+0.00;-0.00;0}): {4}",
                    SceneMinDistance(), SceneVMax(), SceneMargin(), PlayPlane, sceneInfo.Length > 0 ? sceneInfo : "ninguno visible");
            return string.Format(ci, "Textos: {0}v {1:+0.00;-0.00;0} (plano jugable {2:+0.00;-0.00;0} + ajuste {3:+0.00;-0.00;0}), {4} grupos, desplazados {5:+0.000;-0.000;0} uds",
                TextFlat ? "SIN PROFUNDIDAD (en la pantalla), si no " : "", Mathf.Max(-0.95f, PlayPlane + Text), PlayPlane, Text, lastTextCount, lastTextShift)
                + (TextFlat && ReliefOn ? "; textos a la referencia del relieve: " + (flatInfo.Length > 0 ? flatInfo : "ninguno visible") : "");
        }

        // ---- Textos según la escena ----
        class SceneText { public float v, target, under, anchor; public int count; public bool seen, wasSeen, hasAnchor; }
        static readonly Dictionary<Transform, SceneText> sceneTexts = new Dictionary<Transform, SceneText>();
        static readonly List<KeyValuePair<SceneText, Rect>> pending = new List<KeyValuePair<SceneText, Rect>>();
        static readonly System.Reflection.FieldInfo followField = AccessTools.Field(typeof(PromptMarker), "followTransform"),
            offsetField = AccessTools.Field(typeof(PromptMarker), "followOffset"), ownerField = AccessTools.Field(typeof(PromptMarker), "owner");
        static float nextScene;
        static string sceneInfo = "";
        static readonly StringBuilder sceneSb = new StringBuilder();
        const float SceneMarginBase = 0.03f;  // por delante de lo que tienen debajo, además del ajuste de los textos

        static float SceneMargin() => SceneMarginBase + Text;
        // Separación máxima: un punto a D metros con la pantalla a S se ve con v = S/D − 1.
        // La distancia mínima nunca pasa del 60 % de la de la pantalla: más lejos los textos no podrían salir de la pantalla y
        // quedarían detrás de lo que tapan (pasó con 3 m y la pantalla a 2,5 m: todo recortado a +0,05, como sin profundidad).
        static float SceneMinDistance() => Mathf.Min(Mathf.Max(0.2f, TextMinDistance), 0.6f * EyeRenderer.StageDistance);
        static float SceneVMax() => Mathf.Max(0.05f, EyeRenderer.StageDistance / SceneMinDistance() - 1f);

        // Rectángulo (viewport de HudCamera, 0..1) que ocupan los textos visibles de un grupo, y el recuadro del diálogo si se
        // ve; con el tamaño y la bajada de los diálogos ya aplicados.
        static bool TextRect(Entry e, Camera hud, out Rect rect)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = float.MinValue, y1 = float.MinValue;
            bool any = false;
            void Add(Vector3 w)
            {
                var p = hud.WorldToViewportPoint(w);
                x0 = Mathf.Min(x0, p.x); y0 = Mathf.Min(y0, p.y); x1 = Mathf.Max(x1, p.x); y1 = Mathf.Max(y1, p.y);
                any = true;
            }
            if (e.texts != null)
                foreach (var t in e.texts)
                {
                    if (!TextVisible(t)) continue;
                    var r = t.GetComponent<Renderer>();
                    if (r != null && r.enabled) { var b = r.bounds; Add(b.min); Add(b.max); }
                    else if (t.transform is RectTransform rt)
                    {
                        rt.GetWorldCorners(corners);
                        Add(corners[0]); Add(corners[2]);
                    }
                }
            if (any && e.dialog)
                foreach (var r in dialogBox)
                    if (r != null && r.enabled && r.gameObject.activeInHierarchy) { var b = r.bounds; Add(b.min); Add(b.max); }
            if (!any) { rect = default; return false; }
            if (e.dialog && (Mathf.Abs(DialogSize - 1f) > 0.001f || DialogLower > 0.001f))
            {
                // Como en Shift: escala alrededor del centro de arriba y baja DialogLower del alto.
                x0 = 0.5f + (x0 - 0.5f) * DialogSize; x1 = 0.5f + (x1 - 0.5f) * DialogSize;
                y0 = 1f + (y0 - 1f) * DialogSize - DialogLower; y1 = 1f + (y1 - 1f) * DialogSize - DialogLower;
            }
            rect = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }
        static readonly Vector3[] corners = new Vector3[4];

        // Punto del mundo que sigue un cartel de interacción (el juego lo proyecta con la cámara principal a HudCamera).
        static bool PromptAnchor(PromptMarker pm, out Vector3 p)
        {
            p = Vector3.zero;
            try
            {
                Transform ft = followField?.GetValue(pm) as Transform;
                if (ft == null)
                {
                    var o = ownerField?.GetValue(pm);
                    ft = o is GameObject go ? go.transform : o is Component c ? c.transform : null;
                }
                if (ft == null) return false;
                p = ft.position;
                if (offsetField != null && offsetField.GetValue(pm) is Vector3 off) p += off;
                return true;
            }
            catch { return false; }
        }

        // Cada 0,2 s (en el primer ojo, antes de mover nada): qué hay debajo de cada texto visible y a qué profundidad debe ir.
        // Lo de debajo: los renderers de la sala (RoomDepth.Scenery) que se están dibujando, proyectados como los ven los ojos,
        // con la profundidad que les da la GPU (EyeRenderer.SceneV). Se ignoran las capas enormes (niebla, rayos de luz,
        // cielos), casi transparentes y que harían saltar los textos hacia delante sin tapar nada.
        static readonly System.Diagnostics.Stopwatch sceneWatch = new System.Diagnostics.Stopwatch();
        static void UpdateSceneTexts(Camera hud)
        {
            sceneWatch.Restart();
            pending.Clear();
            foreach (var st in sceneTexts.Values) { st.wasSeen = st.seen; st.seen = false; }
            foreach (var e in entries)
            {
                if (e.t == null || e.pinned || (e.kind != Kind.Text && e.kind != Kind.Ui)) continue;
                if (!TextRect(e, hud, out var rect)) continue;
                if (!sceneTexts.TryGetValue(e.t, out var st)) sceneTexts[e.t] = st = new SceneText();
                st.seen = true;
                st.under = float.MinValue;
                st.count = 0;
                Vector3 anchorPos = Vector3.zero;
                st.hasAnchor = e.prompt != null && PromptAnchor(e.prompt, out anchorPos);
                st.anchor = st.hasAnchor ? EyeRenderer.SceneV(anchorPos.z) : 0f;
                rect.xMin -= 0.015f; rect.xMax += 0.015f; rect.yMin -= 0.015f; rect.yMax += 0.015f;
                pending.Add(new KeyValuePair<SceneText, Rect>(st, rect));
            }
            sceneSb.Length = 0;
            if (pending.Count > 0)
            {
                foreach (var r in RoomDepth.Scenery)
                {
                    if (r == null || !r.enabled || !r.isVisible) continue;
                    var b = r.bounds;
                    float z = b.center.z;
                    var p0 = EyeRenderer.SceneViewport(new Vector3(b.min.x, b.min.y, z));
                    var p1 = EyeRenderer.SceneViewport(new Vector3(b.max.x, b.max.y, z));
                    float w = p1.x - p0.x, h = p1.y - p0.y;
                    if (w <= 0f || h <= 0f || w > 0.7f || h > 0.9f) continue;
                    if (p1.x < 0f || p0.x > 1f || p1.y < 0f || p0.y > 1f) continue;
                    float v = float.NaN;
                    foreach (var kv in pending)
                    {
                        var q = kv.Value;
                        if (p1.x < q.xMin || p0.x > q.xMax || p1.y < q.yMin || p0.y > q.yMax) continue;
                        if (float.IsNaN(v)) v = EyeRenderer.SceneV(z);
                        if (v > kv.Key.under) kv.Key.under = v;
                        kv.Key.count++;
                    }
                }
                float max = SceneVMax(), margin = SceneMargin();
                foreach (var kv in pending)
                {
                    var st = kv.Key;
                    float baseV = st.count > 0 ? st.under : PlayPlane;
                    if (st.hasAnchor) baseV = Mathf.Max(baseV, st.anchor);
                    st.target = Mathf.Clamp(baseV + margin, -0.95f, max);
                    if (!st.wasSeen) st.v = st.target;  // al aparecer, directamente
                }
            }
            foreach (var e in entries)
                if (e.t != null && sceneTexts.TryGetValue(e.t, out var st) && st.seen)
                    sceneSb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0}: debajo {1} ({2} piezas){3} → v {4:+0.00;-0.00;0} ({5:F1} m); ",
                        e.t.name, st.count > 0 ? st.under.ToString("+0.00;-0.00;0", System.Globalization.CultureInfo.InvariantCulture) : "nada",
                        st.count, st.hasAnchor ? string.Format(System.Globalization.CultureInfo.InvariantCulture, ", anclaje {0:+0.00;-0.00;0}", st.anchor) : "",
                        st.target, EyeRenderer.StageDistance / Mathf.Max(0.05f, 1f + st.target));
            if (pending.Count > 0)
                sceneSb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} piezas de la sala, cálculo {1:F2} ms", RoomDepth.Scenery.Count, sceneWatch.Elapsed.TotalMilliseconds);
            sceneInfo = sceneSb.ToString();
        }

        // Cada frame (primer ojo): hacia delante deprisa (0,1 s), hacia atrás despacio (1,5 s), para que no se mueva al leer.
        static void SmoothSceneTexts()
        {
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            foreach (var st in sceneTexts.Values)
                if (st.seen) st.v = Mathf.Lerp(st.v, st.target, 1f - Mathf.Exp(-dt / (st.target > st.v ? 0.1f : 1.5f)));
        }

        public static string Describe()
        {
            var sb = new StringBuilder();
            foreach (var e in entries)
                if (e.t != null) sb.AppendFormat("{0}{1}={2}; ", e.pinned ? "(fijo) " : "", e.t.name, e.kind);
            return sb.ToString();
        }

        // Desplaza las categorías para el ojo eye (0 izquierdo, 1 derecho). ipd y stageWidth en metros.
        public static void Shift(Camera hud, int eye, float ipd, float stageWidth, float baseShift = 0f)
        {
            saved.Clear();
            savedScale.Clear();
            touched.Clear();
            if (hud == null || !hud.orthographic) return;
            if (hud != scannedFor || Time.unscaledTime >= nextScan) { Scan(hud); nextScan = Time.unscaledTime + 1f; }
            if (Relief > 0.01f && eye == 0) UpdateFocus(hud);  // igual en los dos ojos del mismo frame
            float worldWidth = 2f * hud.orthographicSize * hud.aspect;
            var right = hud.transform.right;
            var up = hud.transform.up;
            var camPos = hud.transform.position;
            var fwd = hud.transform.forward;
            bool resize = Mathf.Abs(Size - 1f) > 0.001f || Inset > 0.001f;
            bool dialogResize = Mathf.Abs(DialogSize - 1f) > 0.001f || DialogLower > 0.001f;
            float sign = eye == 0 ? 1f : -1f;  // delante de la pantalla: el ojo izquierdo lo ve más a la derecha
            int textCount = 0;
            bool sceneOn = TextScene && EyeRenderer.SceneDepthReady && ipd > 0.001f;
            if (sceneOn && eye == 0)
            {
                if (Time.unscaledTime >= nextScene) { nextScene = Time.unscaledTime + 0.2f; double t0 = PerfProbe.Start(); UpdateSceneTexts(hud); PerfProbe.Part("textos según la escena", t0); }
                SmoothSceneTexts();
            }
            flatSb.Length = 0;
            foreach (var e in entries)
            {
                if (e.t == null) { saved.Add(Vector3.zero); savedScale.Add(Vector3.one); touched.Add(false); continue; }
                float v = Mathf.Max(-0.95f, e.kind == Kind.Hud ? Hud : e.kind == Kind.Ui ? Ui : e.kind == Kind.Text ? PlayPlane + Text : Menus);
                bool textLike = e.kind == Kind.Text || e.kind == Kind.Ui;
                bool scene = sceneOn && textLike && !e.pinned && sceneTexts.TryGetValue(e.t, out var stx) && stx.seen;
                bool flat = !TextScene && TextFlat && textLike;
                if (scene) v = sceneTexts[e.t].v;
                else if (flat) v = 0f;
                float shift = sign * (ipd * v * 0.5f) / Mathf.Max(0.1f, stageWidth) * worldWidth;
                saved.Add(e.t.position);
                savedScale.Add(e.t.localScale);
                // Lo que la proyección ya desplaza no se mueve; lo fijo se mueve como antes (al revés que su padre).
                float move = e.pinned ? -shift : shift - baseShift;
                bool reliefMove = (flat || scene) && ReliefOn;
                bool touch = Mathf.Abs(move) > 1e-6f || reliefMove || (resize && e.corner) || (dialogResize && e.dialog);
                touched.Add(touch);
                if (e.kind == Kind.Text) { textCount++; lastTextShift = shift; }
                if (!touch) continue;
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
                // Lo fijo se mueve al revés que su padre, que ya se ha desplazado antes (va después en la lista).
                e.t.position += right * move;
                if (reliefMove)
                {
                    // Sin profundidad: los textos se llevan a la profundidad de referencia del relieve, donde la GPU no los
                    // mueve nada (en vista ortográfica no cambia dónde se ven). Con la profundidad de los textos, no la
                    // de la raíz del grupo, que puede estar a otra.
                    float d;
                    bool own = TextDepth(e, camPos, fwd, out d);
                    if (!own) d = Vector3.Dot(e.t.position - camPos, fwd);
                    float delta = FocusDepth - d;
                    if (Mathf.Abs(delta) < 2f * FocusRange) e.t.position += fwd * delta;
                    if (eye == 0 && own && flat) flatSb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, "{0} {1:F1}→{2:F1}; ", e.t.name, d, FocusDepth);
                }
            }
            if (eye == 0) { flatInfo = flatSb.ToString(); flatSb.Length = 0; }
            lastTextCount = textCount;
        }

        public static void Restore()
        {
            // En orden inverso: primero lo fijo (hijo) y después su padre.
            for (int i = saved.Count - 1; i >= 0; i--)
                if (i < entries.Count && entries[i].t != null && (i >= touched.Count || touched[i]))
                {
                    entries[i].t.position = saved[i];
                    if (i < savedScale.Count) entries[i].t.localScale = savedScale[i];
                }
            saved.Clear();
            savedScale.Clear();
            touched.Clear();
        }

        public static void Forget() { fixedEntries.Clear(); fixedDialogBox.Clear(); fixedFor = null; entries.Clear(); invRenderers.Clear(); hudRenderers.Clear(); nextRendererScan = 0f; scannedFor = null; logged = false; sceneTexts.Clear(); sceneInfo = ""; }
    }
}
