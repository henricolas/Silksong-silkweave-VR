using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SilksongVR
{
    // Menú de opciones del mod. Se construye solo a partir del registro de ajustes (Settings): pestañas, filas,
    // valor y descripción. La lógica (selección, navegación) está separada del dibujo para que la Fase 5 pueda
    // llevar el mismo menú al casco. De momento se dibuja con IMGUI en la pantalla del PC.
    internal class MenuUI : MonoBehaviour
    {
        public bool IsOpen { get; private set; }
        // Recuadro del panel en píxeles de pantalla (y desde arriba), para copiarlo al casco.
        public Rect PanelScreenRect { get; private set; }
        // Con VR activa, el menú se dibuja también aquí (tamaño de pantalla, fondo transparente) para pegarlo en los ojos.
        public bool WantVrTarget;
        public RenderTexture VrTarget { get; private set; }
        public int VrTargetFrame { get; private set; } = -1;
        public string Version = "";
        public FloatSetting Size, Height;
        public BoolSetting PauseGame;
        public IntSetting Sounds;
        public ChoiceSetting Level;
        MenuSound sound;

        // Aviso breve en pantalla y en el casco (atajos, recentrado, resultados de pruebas), también con el menú cerrado.
        static string toastText;
        static float toastUntil;
        public static void Toast(string text, float seconds = 2.5f)
        {
            toastText = text;
            toastUntil = Time.unscaledTime + seconds;
        }
        public bool ToastVisible => toastText != null && Time.unscaledTime < toastUntil;

        void Awake() { sound = gameObject.AddComponent<MenuSound>(); }

        void Beep(System.Action<MenuSound> play)
        {
            if (sound == null) return;
            sound.Level = Sounds != null ? Sounds.Value : 2;
            play(sound);
        }

        int tab, row;
        float scroll;
        float savedTimeScale = -1f;
        GUIStyle panel, title, tabOn, tabOff, rowLabel, rowValue, rowSel, desc, footer, pending, toast, levelStyle;
        Texture2D bg, selBg, tabBg;

        // Pestañas y filas del nivel elegido. Al cambiar de nivel la pestaña y la fila se ajustan para no salirse.
        List<string> Tabs
        {
            get
            {
                var t = Settings.VisibleTabs();
                if (t.Count > 0) tab = Mathf.Clamp(tab, 0, t.Count - 1);
                return t;
            }
        }
        List<Setting> Rows
        {
            get
            {
                var t = Tabs;
                var r = t.Count > 0 ? Settings.VisibleRows(t[tab]) : new List<Setting>();
                if (r.Count > 0) row = Mathf.Clamp(row, 0, r.Count - 1);
                return r;
            }
        }

        public void Toggle() { if (IsOpen) Close(); else Open(); }

        public void Open()
        {
            if (IsOpen || Tabs.Count == 0) return;
            IsOpen = true;
            InputBridge.BlockGame();
            if (PauseGame != null && PauseGame.Value && Time.timeScale > 0f)
            {
                savedTimeScale = Time.timeScale;
                Time.timeScale = 0f;
            }
            Beep(m => m.Open());
            Plugin.Log.LogInfo("Menú del mod abierto");
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            // Solo se restaura si nadie más ha cambiado el timeScale mientras tanto (por ejemplo la pausa del juego).
            if (savedTimeScale >= 0f && Time.timeScale == 0f) Time.timeScale = savedTimeScale;
            savedTimeScale = -1f;
            InputBridge.ReleaseGame();
            Settings.SaveNow();
            Beep(m => m.Close());
            Plugin.Log.LogInfo("Menú del mod cerrado");
        }

        void Update()
        {
            if (InputBridge.MenuTogglePressed()) { Toggle(); return; }
            if (!IsOpen) return;

            var rows = Rows;
            var nav = InputBridge.ReadNav(out bool fast);
            if (rows.Count == 0 && nav >= InputBridge.Nav.Up && nav <= InputBridge.Nav.Right) return;
            if (rows.Count == 0 && nav == InputBridge.Nav.Accept) return;
            switch (nav)
            {
                case InputBridge.Nav.Up: row = (row - 1 + rows.Count) % rows.Count; Beep(m => m.Move()); break;
                case InputBridge.Nav.Down: row = (row + 1) % rows.Count; Beep(m => m.Move()); break;
                case InputBridge.Nav.Left: Change(rows[row], () => rows[row].Step(-1, fast)); break;
                case InputBridge.Nav.Right: Change(rows[row], () => rows[row].Step(1, fast)); break;
                case InputBridge.Nav.Accept: Change(rows[row], () => rows[row].Activate(), always: rows[row] is ActionSetting); break;
                case InputBridge.Nav.TabPrev: SwitchTab(-1); Beep(m => m.Tab()); break;
                case InputBridge.Nav.TabNext: SwitchTab(1); Beep(m => m.Tab()); break;
                case InputBridge.Nav.Back: Close(); break;
            }
        }

        // Suena «cambiar» si el valor cambió y el tono grave si ya estaba en su límite (o la opción está pendiente o es informativa).
        void Change(Setting s, System.Action act, bool always = false)
        {
            string before = s.Display;
            act();
            // Sonidos: el nivel nuevo se oye al cambiarlo.
            Beep(m => { if (always || s.Display != before) m.Change(); else m.Refused(); });
        }

        void SwitchTab(int dir)
        {
            int n = Tabs.Count;
            tab = (tab + dir + n) % n;
            row = 0;
            scroll = 0f;
        }

        static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        void EnsureStyles()
        {
            if (panel != null) return;
            bg = Solid(new Color(0.05f, 0.05f, 0.08f, 0.92f));
            selBg = Solid(new Color(0.75f, 0.2f, 0.25f, 0.55f));
            tabBg = Solid(new Color(1f, 1f, 1f, 0.12f));
            panel = new GUIStyle { normal = { background = bg } };
            title = new GUIStyle { fontSize = 22, fontStyle = FontStyle.Bold, normal = { textColor = Color.white } };
            tabOn = new GUIStyle { fontSize = 16, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white, background = selBg } };
            tabOff = new GUIStyle { fontSize = 16, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.75f, 0.75f, 0.8f), background = tabBg } };
            rowLabel = new GUIStyle { fontSize = 18, alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 0, 0, 0), normal = { textColor = Color.white } };
            rowValue = new GUIStyle(rowLabel) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(0, 12, 0, 0) };
            rowSel = new GUIStyle { normal = { background = selBg } };
            pending = new GUIStyle(rowLabel) { normal = { textColor = new Color(0.55f, 0.55f, 0.6f) } };
            desc = new GUIStyle { fontSize = 16, wordWrap = true, normal = { textColor = new Color(0.85f, 0.85f, 0.9f) } };
            footer = new GUIStyle { fontSize = 14, alignment = TextAnchor.MiddleCenter, normal = { textColor = new Color(0.6f, 0.6f, 0.65f) } };
            toast = new GUIStyle { fontSize = 22, alignment = TextAnchor.MiddleCenter, wordWrap = true, normal = { textColor = Color.white, background = bg } };
            levelStyle = new GUIStyle { fontSize = 16, alignment = TextAnchor.MiddleRight, normal = { textColor = new Color(0.75f, 0.75f, 0.8f) } };
        }

        void OnGUI()
        {
            if (!IsOpen && !ToastVisible) return;
            EnsureStyles();

            // Diseño a 1920x1080, escalado al tamaño real de la pantalla y al ajuste "Tamaño del menú".
            float scale = Screen.height / 1080f * (Size != null ? Size.Value : 1f);
            var old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(scale, scale, 1f));
            float w = 820f, h = 680f;
            float vw = Screen.width / scale, vh = Screen.height / scale;
            float x = (vw - w) / 2f;
            float y = (vh - h) / 2f + (Height != null ? -Height.Value * vh * 0.5f : 0f);

            // Para el casco: el panel se dibuja también en VrTarget (fondo transparente), solo en el evento de pintado.
            // La captura de pantalla de Unity se hace antes de OnGUI y no incluye este menú (comprobado con F11).
            if (WantVrTarget && Event.current.type == EventType.Repaint)
            {
                if (VrTarget == null || VrTarget.width != Screen.width || VrTarget.height != Screen.height)
                {
                    if (VrTarget != null) { VrTarget.Release(); Destroy(VrTarget); }
                    VrTarget = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32)
                        { name = "SilksongVR menu", hideFlags = HideFlags.HideAndDontSave };
                    VrTarget.Create();
                }
                var prev = RenderTexture.active;
                RenderTexture.active = VrTarget;
                GL.Clear(false, true, new Color(0f, 0f, 0f, 0f));
                DrawAll(new Rect(x, y, w, h), vw, vh);
                RenderTexture.active = prev;
                VrTargetFrame = Time.frameCount;
            }

            DrawAll(new Rect(x, y, w, h), vw, vh);
            GUI.matrix = old;
            PanelScreenRect = new Rect(x * scale, y * scale, w * scale, h * scale);
        }

        void DrawAll(Rect r, float vw, float vh)
        {
            if (IsOpen) DrawPanel(r);
            if (ToastVisible)
            {
                // Con el menú abierto, debajo de él; si no, en el tercio inferior.
                float tw = 640f, th = 56f;
                float ty = IsOpen ? r.yMax + 12f : vh * 0.68f;
                GUI.Label(new Rect((vw - tw) / 2f, ty, tw, th), toastText, toast);
            }
        }

        void DrawPanel(Rect r)
        {
            GUI.Box(r, GUIContent.none, panel);
            GUI.Label(new Rect(r.x + 20, r.y + 14, r.width - 40, 30), "SilksongVR " + Version, title);
            if (Level != null)
                GUI.Label(new Rect(r.x + 20, r.y + 14, r.width - 40, 30), Loc.Label(Level) + ": " + Loc.Value(Level), levelStyle);

            // Pestañas: en dos filas si son muchas.
            var tabs = Tabs;
            int n = tabs.Count, perRow = n > 7 ? (n + 1) / 2 : n, tabRows = (n + perRow - 1) / perRow;
            float tabY = r.y + 54, tabW = (r.width - 40) / Mathf.Max(1, perRow);
            for (int i = 0; i < n; i++)
                GUI.Label(new Rect(r.x + 20 + (i % perRow) * tabW + 2, tabY + (i / perRow) * 36f, tabW - 4, 32), Loc.Tab(tabs[i]), i == tab ? tabOn : tabOff);

            // Filas (con desplazamiento si no caben)
            var rows = Rows;
            const float rowH = 38f;
            float listY = tabY + tabRows * 36f + 12f, listH = 400f - (tabRows - 1) * 36f;
            int visible = Mathf.FloorToInt(listH / rowH);
            if (row < scroll) scroll = row;
            if (row >= scroll + visible) scroll = row - visible + 1;
            GUI.BeginGroup(new Rect(r.x + 20, listY, r.width - 40, listH));
            for (int i = (int)scroll; i < rows.Count && i < scroll + visible; i++)
            {
                var s = rows[i];
                var rr = new Rect(0, (i - scroll) * rowH, r.width - 40, rowH - 2);
                if (i == row) GUI.Box(rr, GUIContent.none, rowSel);
                var labelStyle = s.Pending ? pending : rowLabel;
                GUI.Label(rr, Loc.Label(s) + (s.Pending ? "  (" + Loc.T("Fase") + " " + s.Phase + ")" : ""), labelStyle);
                string value = s is ActionSetting ? "[ " + Loc.Value(s) + " ]" : "‹  " + Loc.Value(s) + "  ›";
                GUI.Label(rr, value, s.Pending ? new GUIStyle(pending) { alignment = TextAnchor.MiddleRight, padding = new RectOffset(0, 12, 0, 0) } : rowValue);
            }
            GUI.EndGroup();
            if (rows.Count > visible)
                GUI.Label(new Rect(r.x + 20, listY + listH - 4, r.width - 40, 20), (row + 1) + " / " + rows.Count, footer);

            // Descripción de la fila seleccionada
            if (row < rows.Count)
            {
                var s = rows[row];
                string text = Loc.Desc(s) + (s.Pending ? "\n" + Loc.Pending(s.Phase) : "");
                GUI.Label(new Rect(r.x + 24, listY + listH + 14, r.width - 48, 110), text, desc);
            }

            GUI.Label(new Rect(r.x, r.yMax - 34, r.width, 26),
                Loc.Footer(InputBridge.MenuKey.ToString()),
                footer);
        }
    }
}
