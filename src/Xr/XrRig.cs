using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEngine;

namespace SilksongVR
{
    // Fase 4: arranca OpenXR y envía al casco una imagen por ojo. De momento es un patrón de prueba (rojo a la
    // izquierda, azul a la derecha, con una rejilla y una marca blanca en la esquina superior izquierda para comprobar
    // la orientación). En la Fase 5 las mismas texturas recibirán el juego renderizado desde cada ojo.
    //
    // Hilos (como en OriVR): en el hilo principal, al final de cada frame, SVR_BeginFrame espera al casco (xrWaitFrame,
    // que marca el ritmo del juego) y lee la pose de los ojos; en el hilo de render, los eventos de GL.IssuePluginEvent
    // crean la sesión y envían cada frame. Si OpenXR no arranca, el juego sigue en plano.
    //
    // Coordenadas del stage: las de OpenXR (mano derecha, -Z hacia delante), igual que en OriVR.
    internal class XrRig : MonoBehaviour
    {
        public string PluginDir;
        public FloatSetting Distance, Width, Sharpen;
        public ChoiceSetting Picture, Surround;
        public BoolSetting FlipY;

        public const int EyeWidth = 1920, EyeHeight = 1080;

        public bool Active { get; private set; }
        public string StartProblem { get; private set; }
        public string RuntimeName { get; private set; } = "";
        public string HeadsetName { get; private set; } = "";
        public float RefreshHz { get; private set; }

        readonly RenderTexture[] eyeOut = new RenderTexture[2];
        readonly Texture2D[] pattern = new Texture2D[2];
        int savedVsync, savedTargetFps;
        int lastState = -1;
        uint submittedPairs;
        bool wantRecenter = true;
        float firstValidView = -1f;
        Vector3 viewPoint;
        Quaternion viewTurn = Quaternion.identity;

        // Texto corto para el menú.
        public string Status
        {
            get
            {
                if (!Active) return StartProblem != null ? "Falló (ver descripción)" : "Apagado";
                int s = NativeBridge.Loaded ? NativeBridge.State() : -1;
                string layer = NativeBridge.Loaded ? (NativeBridge.ActiveLayer() == 1 ? "Steady" : NativeBridge.ActiveLayer() == 0 ? "Panel" : "-") : "-";
                return s == NativeBridge.StateReady
                    ? string.Format("En marcha · {0} · {1:F0} Hz · {2}", string.IsNullOrEmpty(HeadsetName) ? RuntimeName : HeadsetName, RefreshHz, layer)
                    : s == NativeBridge.StateStarting ? "Arrancando…" : "Estado " + s;
            }
        }

        public void Toggle() { if (Active) End(); else Begin(); }

        public void Begin()
        {
            if (Active) return;
            StartProblem = null;
            if (!NativeBridge.Load(PluginDir)) { StartProblem = NativeBridge.LoadProblem; return; }
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11)
            {
                StartProblem = "El juego usa " + SystemInfo.graphicsDeviceType + "; el mod solo funciona con Direct3D 11.";
                Plugin.Log.LogError(StartProblem);
                return;
            }

            for (int e = 0; e < 2; e++)
            {
                eyeOut[e] = new RenderTexture(EyeWidth, EyeHeight, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                    { name = "SilksongVR eye " + e, hideFlags = HideFlags.HideAndDontSave };
                eyeOut[e].Create();
                pattern[e] = MakePattern(e);
            }
            Plugin.Log.LogInfo("Espacio de color de Unity: " + QualitySettings.activeColorSpace + ", textura de ojo sRGB=" + eyeOut[0].sRGB);

            savedTargetFps = Application.targetFrameRate;
            savedVsync = QualitySettings.vSyncCount;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;  // ahora el ritmo lo marca xrWaitFrame

            wantRecenter = true;
            firstValidView = -1f;
            lastState = -1;
            submittedPairs = 0;
            ApplyStage();
            NativeBridge.Start(eyeOut[0].GetNativeTexturePtr(), eyeOut[1].GetNativeTexturePtr(), EyeWidth, EyeHeight);
            GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventInit);
            Active = true;
            Plugin.Log.LogInfo(string.Format("VR arrancando (prueba de la Fase 4): ojo {0}x{1}, pantalla de {2:F1} m a {3:F1} m", EyeWidth, EyeHeight, Width.Value, Distance.Value));
            StartCoroutine(Loop());
        }

        public void End()
        {
            if (!Active) return;
            Active = false;
            Application.targetFrameRate = savedTargetFps;
            QualitySettings.vSyncCount = savedVsync;
            GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventShutdown);
            Plugin.Log.LogInfo("VR detenido tras " + submittedPairs + " pares de imágenes");
            // Las texturas se liberan un poco después, cuando el hilo de render ya ha procesado el apagado.
            StartCoroutine(ReleaseLater());
        }

        IEnumerator ReleaseLater()
        {
            yield return null;
            yield return null;
            for (int e = 0; e < 2; e++)
            {
                if (eyeOut[e] != null) { eyeOut[e].Release(); Destroy(eyeOut[e]); eyeOut[e] = null; }
                if (pattern[e] != null) { Destroy(pattern[e]); pattern[e] = null; }
            }
        }

        public void Recenter() { wantRecenter = true; firstValidView = -1f; }

        // Pasa al nativo la posición y el tamaño del stage, y las opciones de imagen.
        public void ApplyStage()
        {
            if (!NativeBridge.Loaded) return;
            NativeBridge.SetSharpen(Sharpen.Value);
            NativeBridge.SetLayerMode(WantSteady ? 1 : 0);
            NativeBridge.SetSurround(Surround.Index);
            var c = viewPoint + viewTurn * new Vector3(0f, 0f, -Distance.Value);
            NativeBridge.SetStage(c.x, c.y, c.z, Width.Value, Width.Value * EyeHeight / EyeWidth, viewTurn.y, viewTurn.w);
        }

        // Steady (capa de proyección) para Virtual Desktop, Panel (quads) para el resto, como en OriVR.
        bool WantSteady
        {
            get
            {
                if (Picture.Value == "Steady") return true;
                if (Picture.Value == "Panel") return false;
                string n = RuntimeName.ToLowerInvariant().Replace(" ", "").Replace("-", "").Replace("_", "");
                return n.Contains("virtualdesktop") || n.Contains("vdxr");
            }
        }

        void Update() { NativeBridge.DrainLog(); }

        void OnApplicationQuit() { End(); }

        IEnumerator Loop()
        {
            var wait = new WaitForEndOfFrame();
            float nextStat = Time.realtimeSinceStartup + 5f;
            uint pairsAtStat = 0;
            while (Active)
            {
                yield return wait;
                if (!Active) break;

                int state = NativeBridge.State();
                if (state != lastState)
                {
                    lastState = state;
                    Plugin.Log.LogInfo("Estado del nativo: " + state);
                }
                if (state == NativeBridge.StateFailed)
                {
                    var layers = new StringBuilder(512);
                    NativeBridge.FailedLayers(layers, layers.Capacity);
                    StartProblem = DescribeStartFailure(NativeBridge.LastError(), layers.ToString());
                    Plugin.Log.LogError(StartProblem);
                    End();
                    yield break;
                }
                if (state != NativeBridge.StateReady) continue;
                if (RuntimeName.Length == 0) ReadRuntime();

                for (int e = 0; e < 2; e++) if (!eyeOut[e].IsCreated()) eyeOut[e].Create();

                if (NativeBridge.BeginFrame(out var info, eyeOut[0].GetNativeTexturePtr(), eyeOut[1].GetNativeTexturePtr()) == 0)
                    continue;  // sesión todavía sin arrancar o en pausa: el juego sigue en plano
                if (info.periodMs > 0f) RefreshHz = 1000f / info.periodMs;

                // El stage se coloca cuando la sesión tiene el foco (estado 5). Antes, Virtual Desktop da una pose provisional.
                if (info.viewsValid != 0 && wantRecenter && firstValidView < 0f) firstValidView = Time.realtimeSinceStartup;
                if (info.viewsValid != 0 && wantRecenter && (info.sessionState == 5 || Time.realtimeSinceStartup - firstValidView > 20f))
                {
                    wantRecenter = false;
                    TakeView(info);
                }

                if (info.shouldRender != 0) DrawTestPattern();
                GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventSubmit);
                submittedPairs++;

                // El juego vuelve a poner VSync o un límite de FPS en algunos momentos (por ejemplo en las cinemáticas: VSync 4
                // y 30 FPS). Con VR activo los dos tienen que estar apagados, o el juego esperará al monitor y perderá frames.
                if (QualitySettings.vSyncCount != 0 || Application.targetFrameRate > 0)
                {
                    Plugin.Log.LogInfo("El juego activó VSync " + QualitySettings.vSyncCount + " / límite " + Application.targetFrameRate + " durante VR: se vuelven a quitar");
                    QualitySettings.vSyncCount = 0;
                    Application.targetFrameRate = -1;
                }

                if (Time.realtimeSinceStartup >= nextStat)
                {
                    NativeBridge.Stats(out uint frames, out uint layers, out uint skipped);
                    Plugin.Log.LogInfo(string.Format("XR stats: {0:F0} pares/s, frames {1}, con imagen {2}, saltados {3}, casco {4:F1} Hz",
                        (submittedPairs - pairsAtStat) / 5f, frames, layers, skipped, RefreshHz));
                    pairsAtStat = submittedPairs;
                    nextStat = Time.realtimeSinceStartup + 5f;
                }
            }
        }

        void TakeView(NativeBridge.FrameInfo info)
        {
            var a = new Vector3(info.eye0.px, info.eye0.py, info.eye0.pz);
            var b = new Vector3(info.eye1.px, info.eye1.py, info.eye1.pz);
            viewPoint = (a + b) * 0.5f;
            var forward = new Quaternion(info.eye0.qx, info.eye0.qy, info.eye0.qz, info.eye0.qw) * new Vector3(0f, 0f, -1f);
            viewTurn = Quaternion.Euler(0f, Mathf.Atan2(-forward.x, -forward.z) * Mathf.Rad2Deg, 0f);
            ApplyStage();
            Plugin.Log.LogInfo(string.Format("Recentrado: cabeza en ({0:F2}, {1:F2}, {2:F2}), giro {3:F0}°, el casco recomienda {4} px de ancho por ojo",
                viewPoint.x, viewPoint.y, viewPoint.z, viewTurn.eulerAngles.y, NativeBridge.RecommendedWidth()));
        }

        void ReadRuntime()
        {
            var runtime = new StringBuilder(128);
            var headset = new StringBuilder(256);
            NativeBridge.RuntimeInfo(runtime, runtime.Capacity, headset, headset.Capacity);
            RuntimeName = runtime.ToString();
            HeadsetName = headset.ToString();
            Plugin.Log.LogInfo("Runtime OpenXR: " + RuntimeName + ", casco: " + HeadsetName + ", imagen: " + (WantSteady ? "Steady" : "Panel"));
            ApplyStage();  // el modo Auto depende del runtime
        }

        static string DescribeStartFailure(int error, string layers)
        {
            const string log = " Detalles en BepInEx\\LogOutput.log.";
            if (error == -32)
                return "OpenXR no arrancó porque no se pudo cargar un complemento de OpenXR (error -32)" + (layers.Length > 0 ? ": " + layers : "") + "." + log;
            if (error == -51)
                return "No se encontró un runtime de OpenXR (error -51). En SteamVR: Ajustes > OpenXR > poner SteamVR como runtime de OpenXR." + log;
            return "OpenXR no pudo arrancar" + (error != 0 ? " (error " + error + ")" : "") + ". Comprueba que el casco está encendido y SteamVR (o Virtual Desktop) en marcha." + log;
        }

        // ---------------------------------------------------------------- patrón de prueba

        static Texture2D MakePattern(int eye)
        {
            const int w = 480, h = 270;
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var bg = eye == 0 ? new Color32(170, 30, 40, 255) : new Color32(30, 60, 170, 255);
            var line = new Color32(235, 235, 235, 255);
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    bool grid = x % 30 == 0 || y % 30 == 0 || x == w - 1 || y == h - 1;
                    bool cross = Math.Abs(x - w / 2) < 2 || Math.Abs(y - h / 2) < 2;
                    // Fila 0 de Texture2D = abajo; la marca va arriba a la izquierda de la imagen.
                    bool marker = x < 60 && y >= h - 60;
                    // Una barra que marca el ojo: a la izquierda en el ojo izquierdo, a la derecha en el derecho.
                    bool eyeBar = y > h / 2 - 15 && y < h / 2 + 15 && (eye == 0 ? (x > 60 && x < 150) : (x > w - 150 && x < w - 60));
                    px[y * w + x] = marker || eyeBar ? new Color32(255, 255, 255, 255) : grid || cross ? line : bg;
                }
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }

        void DrawTestPattern()
        {
            bool flip = FlipY == null || FlipY.Value;
            for (int e = 0; e < 2; e++)
            {
                if (flip) Graphics.Blit(pattern[e], eyeOut[e], new Vector2(1f, -1f), new Vector2(0f, 1f));
                else Graphics.Blit(pattern[e], eyeOut[e]);
            }
        }
    }
}
