using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace SilksongVR
{
    // Sesión de VR: arranca OpenXR, marca el ritmo del juego con el casco y entrega una imagen por ojo.
    // Fase 5: las imágenes son el juego renderizado desde cada ojo (EyeRenderer); el patrón de prueba de la Fase 4
    // sigue disponible como opción. El menú del mod se lleva al casco copiando su recuadro de la pantalla.
    //
    // Hilos (como en OriVR): en el hilo principal, al final de cada frame, SVR_BeginFrame espera al casco (xrWaitFrame,
    // que marca el ritmo del juego) y lee la pose de los ojos; en el hilo de render, los eventos de GL.IssuePluginEvent
    // crean la sesión y envían cada frame. Si OpenXR no arranca, el juego sigue en plano.
    //
    // Coordenadas del stage: las de OpenXR (mano derecha, -Z hacia delante), igual que en OriVR.
    internal class XrRig : MonoBehaviour
    {
        public string PluginDir;
        public FloatSetting Distance, Width, Sharpen, Depth, PopOut, Intensity, Resolution, HeadScale, Smoothing, FollowTime;
        public ChoiceSetting ScreenMode, FollowStyle;
        public static float TurnParallax, Particles, WallGap = 1.5f, Haze, Sparks = 0.6f, Bursts = 0.6f;
        public static float ParticleCount = 60, ParticleSize = 1, ParticleSpeed = 1, ParticleSpread, ParticleBokeh = 0.6f, ParticleFlash = 0.5f, ParticleHead = 0.5f, ParticleThemed;
        public FloatSetting HudDepth, UiDepth, MenuDepth;
        public FloatSetting Tilt, Brightness, Contrast, Saturation, SoftEdge, Curve, HudSize, HudInset, Glow, GlowSize, TextDepth, DialogSize, DialogLower;
        public FloatSetting CinemaScale, InventoryCloser, GlowBlur, Height, BackgroundDepth;
        public BoolSetting Flat;
        public BoolSetting ShareLayers, SharedHud;
        public FloatSetting CameraZoom, RoomReflection, FloorEyeHeight, RoomSharpness;
        public ChoiceSetting Room;
        public ChoiceSetting AutoRecenter;

        // Fase 9: tamaño y distancia efectivos del stage. Durante las cinemáticas la pantalla crece (y se aleja la mitad,
        // como al pasar a una sala de cine) y con el inventario abierto se acerca. Cambian poco a poco (unos 0,6 s).
        float widthMul = 1f, distMul = 1f;
        float EffWidth => Width.Value * widthMul;
        float EffDistance => Distance.Value * distMul;

        // Fase 9: recentrado automático. «Al cargar»: al pasar del menú de título (o de no tener partida) a jugar.
        // «Al alejarte»: si en modo Lock la cabeza pasa 3 s seguidos a más de 0,6 m o girada más de 50° respecto al recentrado.
        string lastScene = "";
        bool wasPlaying;
        float awaySince = -1f;

        void CheckAutoRecenter(NativeBridge.FrameInfo info)
        {
            string mode = AutoRecenter != null ? AutoRecenter.Value : "No";
            if (mode == "No") return;
            bool onLoad = mode == "Al cargar" || mode == "Ambos", onAway = mode == "Al alejarte" || mode == "Ambos";

            string scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().name;
            if (scene != lastScene) { lastScene = scene; QuickMapState.Reset(); }
            bool playing = GameRefs.Hero != null && !scene.StartsWith("Menu") && !scene.StartsWith("Pre_Menu");
            if (onLoad && playing && !wasPlaying)
            {
                wasPlaying = true;
                Recenter();
                Plugin.Log.LogInfo("Recentrado automático al cargar partida (" + scene + ")");
                return;
            }
            wasPlaying = playing;

            if (!onAway || (ScreenMode != null && ScreenMode.Value == "Follow")) { awaySince = -1f; return; }
            var head = (new Vector3(info.eye0.px, info.eye0.py, info.eye0.pz) + new Vector3(info.eye1.px, info.eye1.py, info.eye1.pz)) * 0.5f;
            var forward = new Quaternion(info.eye0.qx, info.eye0.qy, info.eye0.qz, info.eye0.qw) * new Vector3(0f, 0f, -1f);
            var stageFwd = viewTurn * new Vector3(0f, 0f, -1f);
            float yaw = Vector2.Angle(new Vector2(forward.x, forward.z), new Vector2(stageFwd.x, stageFwd.z));
            bool away = (head - viewPoint).magnitude > 0.6f || yaw > 50f;
            if (!away) { awaySince = -1f; return; }
            if (awaySince < 0f) { awaySince = Time.realtimeSinceStartup; return; }
            if (Time.realtimeSinceStartup - awaySince < 3f) return;
            awaySince = -1f;
            Recenter();
            Plugin.Log.LogInfo(string.Format("Recentrado automático: te alejaste {0:F2} m / giraste {1:F0}°", (head - viewPoint).magnitude, yaw));
        }

        void UpdateViewScale()
        {
            var gc = GameRefs.Cameras;
            bool cinema = gc != null && gc.IsInCinematic;
            bool inventory = FrozenView.Active(out _, out _, out _) || QuickMapState.Open;
            float cs = CinemaScale != null ? CinemaScale.Value : 1f;
            float wantW = cinema ? cs : 1f;
            float wantD = cinema ? 1f + (cs - 1f) * 0.5f : inventory ? 1f - (InventoryCloser != null ? InventoryCloser.Value : 0f) : 1f;
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime / 0.2f);
            float w = Mathf.Abs(wantW - widthMul) < 0.002f ? wantW : Mathf.Lerp(widthMul, wantW, k);
            float d = Mathf.Abs(wantD - distMul) < 0.002f ? wantD : Mathf.Lerp(distMul, wantD, k);
            if (w == widthMul && d == distMul) return;
            widthMul = w;
            distMul = d;
            SendStage();
        }
        public BoolSetting MonoCinematics, CatchUp;
        public ChoiceSetting RefreshRate;
        public string PerfText { get; private set; } = "-";
        public BoolSetting ClampToRoom;
        public ChoiceSetting Picture, Surround;
        public BoolSetting FlipY, TestPattern, FlipMenu, LimitDivergence;
        public MenuUI Menu;
        public Diagnostics Diag;

        public int EyeWidth { get; private set; } = 1920;
        public int EyeHeight { get; private set; } = 1080;

        public bool Active { get; private set; }
        public string StartProblem { get; private set; }
        public string RuntimeName { get; private set; } = "";
        public string HeadsetName { get; private set; } = "";
        // Tiempo real desde el que la sesión tiene el foco (casco puesto y la imagen del juego a la vista), -1 sin foco.
        public float FocusedSince { get; private set; } = -1f;
        public float RefreshHz { get; private set; }
        public float EyeRenderMs { get; private set; }

        readonly RenderTexture[] eyeRender = new RenderTexture[2];  // con profundidad: aquí dibujan las cámaras
        readonly RenderTexture[] eyeOut = new RenderTexture[2];     // la copia (girada si hace falta) que lee el nativo
        readonly Texture2D[] pattern = new Texture2D[2];
        RenderTexture menuFlipped;
        int savedVsync, savedTargetFps;
        int lastState = -1;
        uint submittedPairs, renderedPairs;
        bool wantRecenter = true;
        float firstValidView = -1f;
        float eyeTanSpan;
        Vector3 viewPoint;
        Quaternion viewTurn = Quaternion.identity;
        bool loggedNoGame;
        // Fase 8: ritmo del casco.
        bool pacing;
        double gameTime, lastDisplay;
        int missedFrames;

        // Texto corto para el menú.
        public string Status
        {
            get
            {
                if (!Active) return Loc.T(StartProblem != null ? "Falló (ver descripción)" : "Apagado");
                int s = NativeBridge.Loaded ? NativeBridge.State() : -1;
                string layer = NativeBridge.Loaded ? (NativeBridge.ActiveLayer() == 1 ? "Steady" : NativeBridge.ActiveLayer() == 0 ? "Panel" : "-") : "-";
                return s == NativeBridge.StateReady
                    ? string.Format("{0:F0} Hz · {1} · {2}x{3} · {5} {4:F1} ms", RefreshHz, layer, EyeWidth, EyeHeight, EyeRenderMs, Loc.T("ojos"))
                    : s == NativeBridge.StateStarting ? Loc.T("Arrancando…") : Loc.T("Estado") + " " + s;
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

            CreateEyeTextures(EyeWidth, EyeHeight);
            for (int e = 0; e < 2; e++) pattern[e] = MakePattern(e);
            Plugin.Log.LogInfo("Espacio de color de Unity: " + QualitySettings.activeColorSpace + ", textura de ojo sRGB=" + eyeOut[0].sRGB);

            savedTargetFps = Application.targetFrameRate;
            savedVsync = QualitySettings.vSyncCount;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;  // ahora el ritmo lo marca xrWaitFrame
            // El juego puede renderizar la cámara principal a menos resolución en su propia RT; con VR se fuerza la completa
            // para que la cámara dibuje en la textura del ojo.
            try { CameraRenderScaled.AddForceFullResolution(this); } catch (Exception e) { Plugin.Log.LogWarning("CameraRenderScaled: " + e.Message); }

            wantRecenter = true;
            recenterNow = false;
            firstValidView = -1f;
            lastState = -1;
            submittedPairs = renderedPairs = 0;
            ApplyStage();
            NativeBridge.Start(eyeOut[0].GetNativeTexturePtr(), eyeOut[1].GetNativeTexturePtr(), EyeWidth, EyeHeight);
            GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventInit);
            Active = true;
            Application.onBeforeRender += HideGameCameras;
            PerfProbe.Hook();
            if (Menu != null) Menu.WantVrTarget = true;
            Plugin.Log.LogInfo(string.Format("VR arrancando: ojo {0}x{1}, pantalla de {2:F1} m a {3:F1} m, profundidad {4:F2}, {5}",
                EyeWidth, EyeHeight, Width.Value, Distance.Value, Depth.Value, TestPattern.Value ? "patrón de prueba" : "juego en estéreo"));
            StartCoroutine(Loop());
        }

        public void End()
        {
            if (!Active) return;
            Active = false;
            Application.onBeforeRender -= HideGameCameras;
            PerfProbe.Unhook();
            ShowGameCameras();
            if (Menu != null) Menu.WantVrTarget = false;
            Application.targetFrameRate = savedTargetFps;
            QualitySettings.vSyncCount = savedVsync;
            StopPacing();
            try { CameraRenderScaled.RemoveForceFullResolution(this); } catch (Exception) { }
            OverlayCanvases.RestoreAll();
            HudLayers.Forget();
            MapRelief.Forget();
            GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventShutdown);
            Plugin.Log.LogInfo("VR detenido tras " + submittedPairs + " frames (" + renderedPairs + " con el juego en estéreo)");
            StartCoroutine(ReleaseLater());
        }

        // Las texturas se liberan un poco después, cuando el hilo de render ya ha procesado el apagado.
        IEnumerator ReleaseLater()
        {
            yield return null;
            yield return null;
            DestroyEyeTextures();
            for (int e = 0; e < 2; e++) if (pattern[e] != null) { Destroy(pattern[e]); pattern[e] = null; }
            if (menuFlipped != null) { menuFlipped.Release(); Destroy(menuFlipped); menuFlipped = null; }
        }

        void CreateEyeTextures(int w, int h)
        {
            for (int e = 0; e < 2; e++)
            {
                eyeRender[e] = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                    { name = "SilksongVR eye render " + e, hideFlags = HideFlags.HideAndDontSave };
                eyeRender[e].Create();
                eyeOut[e] = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default)
                    { name = "SilksongVR eye " + e, hideFlags = HideFlags.HideAndDontSave };
                eyeOut[e].Create();
            }
        }

        void DestroyEyeTextures()
        {
            for (int e = 0; e < 2; e++)
            {
                // Los frames ya en cola guardan su propia referencia en el nativo, así que se pueden destruir.
                if (eyeRender[e] != null) { eyeRender[e].Release(); Destroy(eyeRender[e]); eyeRender[e] = null; }
                if (eyeOut[e] != null) { eyeOut[e].Release(); Destroy(eyeOut[e]); eyeOut[e] = null; }
            }
        }

        // Recentrado pedido (atajo, menú o automático) con la sesión ya en marcha: se hace en el siguiente frame con vistas
        // válidas, sin esperar al foco. En el Steam Frame sin PC la sesión se queda en VISIBLE (4) y nunca llega a FOCUSED (5):
        // antes el recentrado tardaba 20 s y parecía que el atajo no funcionaba.
        public void Recenter() { wantRecenter = true; recenterNow = true; firstValidView = -1f; haveSmoothed = false; }
        bool recenterNow;

        // Envía al nativo solo la posición del stage (para Follow, cada frame).
        void PushStage() { SendStage(); }

        // Giro del stage: el horizontal del recentrado y la inclinación de la opción (positivo: la pantalla sube y mira
        // hacia abajo, para jugar recostado). Gira alrededor del punto de vista, así que la distancia no cambia.
        Quaternion StageRot => viewTurn * Quaternion.Euler(Tilt != null ? Tilt.Value : 0f, 0f, 0f);

        void SendStage()
        {
            if (!NativeBridge.Loaded) return;
            var rot = StageRot;
            // La altura sube la pantalla en vertical (de la sala), sin mover la cámara del juego.
            var c = viewPoint + rot * new Vector3(0f, 0f, -EffDistance) + Vector3.up * (Height != null ? Height.Value : 0f);
            NativeBridge.SetStage(c.x, c.y, c.z, EffWidth, EffWidth * EyeHeight / EyeWidth, rot.y, rot.w);
            NativeBridge.SetStageTilt(rot.x, rot.y, rot.z, rot.w);
            // Imagen del casco (solo en Steady). Borde suave: hasta un 8 % del ancho. Curva: radio = distancia / curvatura.
            float curve = Curve != null ? Curve.Value : 0f;
            NativeBridge.SetLook(Brightness != null ? Brightness.Value : 1f, Contrast != null ? Contrast.Value : 1f,
                Saturation != null ? Saturation.Value : 1f, (SoftEdge != null ? SoftEdge.Value : 0f) * 0.08f * EffWidth,
                curve > 0.001f ? EffDistance / curve : 0f);
            NativeBridge.SetGlow(Glow != null ? Glow.Value : 0f, (GlowSize != null ? GlowSize.Value : 0.3f) * EffWidth);
            NativeBridge.SetGlowBlur(GlowBlur != null ? GlowBlur.Value : 0.5f);
            // Sala virtual: el suelo está EyeHeight por debajo de los ojos al recentrar, bajo el centro de la pantalla y girado
            // como ella (solo el giro horizontal: el suelo sigue horizontal aunque la pantalla se incline).
            int room = Room != null ? Room.Index : 0;
            float floorY = viewPoint.y - (FloorEyeHeight != null ? FloorEyeHeight.Value : 1.2f);
            float bottom = Mathf.Max(0f, c.y - EffWidth * EyeHeight / Mathf.Max(1, EyeWidth) * 0.5f - floorY);
            NativeBridge.SetRoomSharpness(RoomSharpness != null ? RoomSharpness.Value : 0.6f);
            NativeBridge.SetParticles?.Invoke(Particles);
            NativeBridge.SetWallGap?.Invoke(WallGap);
            NativeBridge.SetHaze?.Invoke(Haze);
            NativeBridge.SetBursts?.Invoke(Sparks, Bursts);
            NativeBridge.SetParticleLook?.Invoke(ParticleCount, ParticleSize, ParticleSpeed, ParticleSpread);
            NativeBridge.SetParticleFx?.Invoke(ParticleBokeh, ParticleFlash);
            NativeBridge.SetParticleLife?.Invoke(ParticleHead, ParticleThemed);
            NativeBridge.SetRoom(room, c.x, floorY, c.z, viewTurn.y, viewTurn.w, bottom, RoomReflection != null ? RoomReflection.Value : 0.6f, EffDistance);
        }

        // Modo Follow: el stage se acerca poco a poco a la posición y el giro actuales de la cabeza (solo el giro horizontal,
        // así el horizonte queda siempre nivelado). Los movimientos rápidos siguen dando paralaje; los lentos recolocan la pantalla.
        bool snapping;
        void Follow(NativeBridge.FrameInfo info)
        {
            var a = new Vector3(info.eye0.px, info.eye0.py, info.eye0.pz);
            var b = new Vector3(info.eye1.px, info.eye1.py, info.eye1.pz);
            var forward = new Quaternion(info.eye0.qx, info.eye0.qy, info.eye0.qz, info.eye0.qw) * new Vector3(0f, 0f, -1f);
            var turn = Quaternion.Euler(0f, Mathf.Atan2(-forward.x, -forward.z) * Mathf.Rad2Deg, 0f);
            var head = (a + b) * 0.5f;
            // Por pasos: la pantalla se queda quieta hasta que te giras más de 25° o te mueves más de 35 cm, y entonces
            // vuelve delante de ti (con el mismo tiempo de seguimiento) hasta quedar centrada.
            if (FollowStyle != null && FollowStyle.Index == 1)
            {
                float angle = Quaternion.Angle(viewTurn, turn), moved = (viewPoint - head).magnitude;
                if (!snapping && (angle > 25f || moved > 0.35f)) snapping = true;
                if (snapping && angle < 1.5f && moved < 0.02f) snapping = false;
                if (!snapping) return;
            }
            float k = 1f - Mathf.Exp(-Time.unscaledDeltaTime / Mathf.Max(0.05f, FollowTime != null ? FollowTime.Value : 1.5f));
            if (FollowStyle != null && FollowStyle.Index == 1) k = Mathf.Max(k, Time.unscaledDeltaTime * 2.5f);
            viewPoint = Vector3.Lerp(viewPoint, head, k);
            viewTurn = Quaternion.Slerp(viewTurn, turn, k);
            PushStage();
        }

        // Suavizado de la cabeza: Smoothing es lo que se conserva del valor anterior en cada frame a 60 Hz (0 = inmediato).
        Vector3 smoothedHead;
        bool haveSmoothed;
        Vector3 SmoothHead(Vector3 head)
        {
            float s = Smoothing != null ? Mathf.Clamp(Smoothing.Value, 0f, 0.95f) : 0f;
            if (!haveSmoothed || s <= 0f) { smoothedHead = head; haveSmoothed = true; return head; }
            float keep = Mathf.Pow(s, Time.unscaledDeltaTime * 60f);
            smoothedHead = Vector3.Lerp(head, smoothedHead, keep);
            return smoothedHead;
        }

        // Pasa al nativo la posición y el tamaño del stage, y las opciones de imagen; y al renderizador, la profundidad.
        public void ApplyStage()
        {
            float k = Intensity.Value;
            if (NativeBridge.Loaded && RefreshRate != null)
                NativeBridge.SetRefreshRate(float.TryParse(RefreshRate.Value, out float hz) ? hz : 0f);
            EyeRenderer.Separation = Depth.Value * k;
            EyeRenderer.PopOut = PopOut.Value;
            EyeRenderer.LimitDivergence = LimitDivergence == null || LimitDivergence.Value;
            EyeRenderer.HeadScale = HeadScale != null ? HeadScale.Value : -1f;
            EyeRenderer.ClampToRoom = ClampToRoom == null || ClampToRoom.Value;
            EyeRenderer.MonoCinematics = MonoCinematics == null || MonoCinematics.Value;
            EyeRenderer.Flat = Flat != null && Flat.Value;
            EyeRenderer.ShareFarLayers = ShareLayers != null && ShareLayers.Value;
            EyeRenderer.SharedHud = SharedHud != null && SharedHud.Value;
            EyeRenderer.Zoom = CameraZoom != null ? CameraZoom.Value : 1f;
            EyeRenderer.StageDistance = Distance.Value;
            EyeRenderer.BackgroundDepth = BackgroundDepth != null ? BackgroundDepth.Value : 1f;
            if (HudDepth != null) HudLayers.Hud = HudDepth.Value * k;
            if (UiDepth != null) HudLayers.Ui = UiDepth.Value * k;
            if (MenuDepth != null) HudLayers.Menus = MenuDepth.Value * k;
            if (HudSize != null) HudLayers.Size = HudSize.Value;
            if (HudInset != null) HudLayers.Inset = HudInset.Value;
            if (TextDepth != null) HudLayers.Text = TextDepth.Value * k;
            if (DialogSize != null) HudLayers.DialogSize = DialogSize.Value;
            if (DialogLower != null) HudLayers.DialogLower = DialogLower.Value;
            if (!NativeBridge.Loaded) return;
            NativeBridge.SetSharpen(Sharpen.Value);
            NativeBridge.SetLayerMode(WantSteady ? 1 : 0);
            NativeBridge.SetSurround(Surround.Index);
            SendStage();
            UpdateResolution();
        }

        // Ancho de imagen que iguala la densidad de píxeles del casco sobre el stage (como OriVR).
        int WantedWidth()
        {
            int rec = NativeBridge.Loaded ? NativeBridge.RecommendedWidth() : 0;
            if (rec <= 0 || eyeTanSpan <= 0f) return EyeWidth;
            int w = Mathf.RoundToInt(rec * (Width.Value / Distance.Value) / eyeTanSpan * Resolution.Value);
            return Mathf.Clamp(w / 16 * 16, 960, 4096);
        }

        // Rehace las texturas de ojo cuando el tamaño deseado se aleja más de un 3 % del actual.
        void UpdateResolution()
        {
            if (!Active || NativeBridge.State() != NativeBridge.StateReady) return;
            int w = WantedWidth();
            if (Mathf.Abs(w - EyeWidth) <= EyeWidth * 0.03f) return;
            int h = w * 9 / 16;
            DestroyEyeTextures();
            CreateEyeTextures(w, h);
            EyeWidth = w;
            EyeHeight = h;
            NativeBridge.SetSize(w, h);
            GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventResize);
            SendStage();
            Plugin.Log.LogInfo(string.Format("Resolución por ojo: {0}x{1} (pantalla {2:F1} m a {3:F1} m, escala {4:P0})", w, h, Width.Value, Distance.Value, Resolution.Value));
        }

        // Steady (capa de proyección) para Virtual Desktop, Panel (quads) para el resto, como en OriVR.
        bool WantSteady
        {
            get
            {
                if (Picture.Value == "Steady") return true;
                if (Picture.Value == "Panel") return false;
                return true;  // Auto: Steady. Panel daba tirones en SteamVR (Steam Frame) al mover la cabeza
            }
        }

        void Update()
        {
            // Marca de GPU del inicio del frame: lo que haya hasta la siguiente es el juego dibujándose (monitor).
            if (Active && NativeBridge.State() == NativeBridge.StateReady) NativeBridge.Mark(0);
            double tUpd = PerfProbe.Start();
            try { UpdateInner(); }
            finally { PerfProbe.Part("Update de la VR", tUpd); }
        }

        void UpdateInner()
        {
            NativeBridge.DrainLog();
            if (Active) MenuSelectionGuard.Tick(Menu != null && Menu.IsOpen);
            if (InputBridge.KeyDown(KeyCode.F11)) RequestEyeCapture();
            if (InputBridge.KeyDown(KeyCode.F9)) RequestBurst();
            if (Active && InputBridge.RecenterPressed()) { Recenter(); Plugin.Log.LogInfo("Recentrado pedido con atajo"); }
            if (InputBridge.KeyDown(KeyCode.F6) && Flat != null)
            {
                Flat.Value = !Flat.Value;
                Plugin.Log.LogInfo(Flat.Value ? "Modo 2D (F6)" : "Modo 3D (F6)");
            }
        }

        bool captureNext;

        // Ráfaga: el ojo izquierdo cada 3 frames durante unos 2 s, a media resolución, con el estado de las cámaras en el
        // log. Sirve para transiciones (abrir/cerrar inventario, mapa) que no se pueden pillar con una sola captura.
        int burstLeft, burstFrame, burstIndex;
        string burstStamp;

        public void RequestBurst()
        {
            if (!Active) { Plugin.Log.LogInfo("Ráfaga: la VR no está activa"); return; }
            burstLeft = 24;
            burstFrame = 0;
            burstIndex = 0;
            burstStamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            Plugin.Log.LogInfo("Ráfaga de capturas empezada: burst_" + burstStamp + "_NN.png");
        }

        void BurstStep()
        {
            if (burstFrame++ % 3 != 0) return;
            burstLeft--;
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "SilksongVR_Debug");
                System.IO.Directory.CreateDirectory(dir);
                var half = RenderTexture.GetTemporary(eyeRender[0].width / 2, eyeRender[0].height / 2, 0, RenderTextureFormat.ARGB32);
                Graphics.Blit(eyeRender[0], half);
                string name = string.Format("burst_{0}_{1:00}.png", burstStamp, burstIndex++);
                SavePng(half, System.IO.Path.Combine(dir, name));
                RenderTexture.ReleaseTemporary(half);
                Plugin.Log.LogInfo("Ráfaga " + name + ": " + CameraStateLine());
            }
            catch (Exception e) { Plugin.Log.LogError("Ráfaga: " + e); burstLeft = 0; }
        }

        static string Path(Transform t)
        {
            string p = t.name;
            for (int i = 0; i < 3 && t.parent != null; i++) { t = t.parent; p = t.name + "/" + p; }
            return p;
        }

        // Estado de las cámaras del juego en una línea (para la ráfaga).
        static string CameraStateLine()
        {
            var gc = GameRefs.Cameras;
            if (gc == null || gc.mainCamera == null) return "sin cámaras";
            var sb = new StringBuilder();
            sb.AppendFormat("frame {0}, timeScale {1:F2}", Time.frameCount, Time.timeScale);
            foreach (var c in gc.mainCamera.GetComponentsInChildren<Camera>(true))
                sb.AppendFormat("; {0} {1} {2:F1}-{3:F1}", c.name, c.isActiveAndEnabled ? "on" : "off", c.nearClipPlane, c.farClipPlane);
            if (gc.hudCamera != null) sb.AppendFormat("; HudCamera {0}", gc.hudCamera.isActiveAndEnabled ? "on" : "off");
            var plane = GameObject.Find("BlurPlane");
            sb.AppendFormat("; BlurPlane {0}", plane != null && plane.activeInHierarchy ? "on" : "off");
            // Quién puede estar mostrando una foto plana del juego durante las transiciones:
            try
            {
                foreach (var a in UnityEngine.Object.FindObjectsByType<CameraRenderScaledApply>(FindObjectsSortMode.None))
                    sb.AppendFormat("; ScaledApply({0}) {1} activo={2} tex={3}", a.name, a.enabled ? "on" : "off", a.IsActive, a.Texture != null ? a.Texture.name : "-");
                foreach (var c in UnityEngine.Object.FindObjectsByType<CameraCaptureRender>(FindObjectsSortMode.None))
                    sb.AppendFormat("; CaptureRender({0}) {1}", c.name, c.isActiveAndEnabled ? "on" : "off");
                foreach (var b in UnityEngine.Object.FindObjectsByType<CameraBlurPlane>(FindObjectsSortMode.None))
                    sb.AppendFormat("; CameraBlurPlane({0}) {1}", b.name, b.isActiveAndEnabled ? "on" : "off");
                // Renderers y RawImage visibles que pintan una RenderTexture (una foto de una cámara).
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled || !r.gameObject.activeInHierarchy || r.sharedMaterial == null) continue;
                    var m = r.sharedMaterial;
                    foreach (var prop in m.GetTexturePropertyNameIDs())
                    {
                        var t = m.GetTexture(prop) as RenderTexture;
                        if (t != null) { sb.AppendFormat("; RT en {0} [{1}] {2}={3}", Path(r.transform), LayerMask.LayerToName(r.gameObject.layer), m.shader != null ? m.shader.name : "?", t.name); break; }
                    }
                }
                foreach (var ri in UnityEngine.Object.FindObjectsByType<UnityEngine.UI.RawImage>(FindObjectsSortMode.None))
                    if (ri.isActiveAndEnabled && ri.texture is RenderTexture)
                        sb.AppendFormat("; RawImage {0}={1} alfa {2:F2}", Path(ri.transform), ri.texture.name, ri.color.a);
            }
            catch (Exception e) { sb.Append("; (error: " + e.Message + ")"); }
            return sb.ToString();
        }

        // Prueba de igualdad de ojos (guía, Fase 5): en el próximo frame los dos ojos se dibujan desde el mismo punto. Si el
        // juego no cambia nada entre el render de un ojo y el del otro, las dos imágenes deben salir iguales; si salen
        // distintas, algo avanza por render (partículas, animaciones) y un ojo ve un estado distinto del otro.
        bool equalityNext;
        public void RequestEqualityTest()
        {
            if (!Active) { MenuUI.Toast(Loc.T("La VR no está activa")); return; }
            equalityNext = true;
        }

        void CompareEyes(bool drewGame)
        {
            if (!drewGame) { MenuUI.Toast(Loc.T("Igualdad de ojos: no se dibujó el juego")); return; }
            var a = ReadSmall(eyeRender[0]);
            var b = ReadSmall(eyeRender[1]);
            int differ = 0, maxDiff = 0;
            for (int i = 0; i < a.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(a[i].r - b[i].r), Mathf.Max(Mathf.Abs(a[i].g - b[i].g), Mathf.Abs(a[i].b - b[i].b)));
                if (d > 3) differ++;
                if (d > maxDiff) maxDiff = d;
            }
            float pct = 100f * differ / Mathf.Max(1, a.Length);
            string msg = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                Loc.T("Igualdad de ojos") + ": {0:F2} % " + Loc.T("de píxeles distintos") + " (máx. {1})", pct, maxDiff);
            Plugin.Log.LogInfo(msg + (pct < 0.5f ? ": los ojos ven el mismo estado del juego" : ": hay cosas que cambian entre un ojo y otro (revisa las capturas F11)"));
            MenuUI.Toast(msg, 5f);
        }

        static Color32[] ReadSmall(RenderTexture src)
        {
            int w = src.width / 2, h = src.height / 2;
            var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            Graphics.Blit(src, tmp);
            var old = RenderTexture.active;
            RenderTexture.active = tmp;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(tmp);
            var px = tex.GetPixels32();
            Destroy(tex);
            return px;
        }

        // Guarda en SilksongVR_Debug/ lo que recibe cada ojo en el próximo frame de VR (F11 o el menú de Desarrollo).
        public void RequestEyeCapture()
        {
            if (!Active) { Plugin.Log.LogInfo("Captura de los ojos: la VR no está activa"); return; }
            captureNext = true;
        }

        // Se guarda eyeRender en la orientación de Unity (fila 0 abajo): el PNG se ve como debería verse en el casco.
        void SaveEyeCapture()
        {
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "SilksongVR_Debug");
                System.IO.Directory.CreateDirectory(dir);
                string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                SavePng(eyeRender[0], System.IO.Path.Combine(dir, "eyes_" + stamp + "_izq.png"));
                SavePng(eyeRender[1], System.IO.Path.Combine(dir, "eyes_" + stamp + "_der.png"));
                if (Menu != null && Menu.IsOpen && Menu.VrTarget != null)
                    SavePng(Menu.VrTarget, System.IO.Path.Combine(dir, "eyes_" + stamp + "_menu.png"));
                Plugin.Log.LogInfo(string.Format("Captura de los ojos guardada: eyes_{0}_*.png ({1}x{2}, menú {3}, rect {4}, Invertir menú {5})",
                    stamp, EyeWidth, EyeHeight, Menu != null && Menu.IsOpen ? "abierto" : "cerrado",
                    Menu != null ? Menu.PanelScreenRect.ToString() : "-", FlipMenu != null && FlipMenu.Value));
            }
            catch (Exception e) { Plugin.Log.LogError("Captura de los ojos: " + e); }
            Plugin.Log.LogInfo(string.Format("Profundidad (pantalla {0:F1} m a {1:F1} m, imagen {2}, Profundidad {3:F2} x Intensidad {4:F2}): {5}",
                Width.Value, Distance.Value, WantSteady ? "Steady" : "Panel", Depth.Value, Intensity.Value, EyeRenderer.DepthReport(Distance.Value, Width.Value)));
        }

        static void SavePng(RenderTexture rt, string path)
        {
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = old;
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            Destroy(tex);
        }

        void OnApplicationQuit() { End(); }

        // Monitor como copia del casco: mientras la VR dibuja el juego, Unity no dibuja las cámaras del juego para el monitor
        // (justo antes de que Unity dibuje se apagan, y al final del frame se vuelven a encender antes de dibujar los ojos,
        // así el juego las ve siempre encendidas). Ahorra la CPU y la GPU de ese dibujo; el monitor enseña el ojo izquierdo.
        public static bool MonitorMirror = true;
        public static int HiddenCameras;  // en el último frame, para el log
        readonly List<Camera> hiddenCams = new List<Camera>();
        readonly List<Camera> camScratch = new List<Camera>();
        bool hidCameras, eyesDrawn;

        void HideGameCameras()
        {
            if (!Active || !MonitorMirror || !eyesDrawn) { HiddenCameras = 0; return; }
            var gc = GameRefs.Cameras;
            if (gc == null || gc.mainCamera == null) { HiddenCameras = 0; return; }
            gc.mainCamera.GetComponentsInChildren(false, camScratch);  // tk2dCamera y sus hijas (Darkness, BlurCamera)
            if (gc.hudCamera != null) camScratch.Add(gc.hudCamera);
            MapRelief.AddHideable(camScratch);  // las del mapa las dibuja MapRelief en cada ojo
            foreach (var c in camScratch)
                if (c != null && c.enabled) { c.enabled = false; hiddenCams.Add(c); }
            HiddenCameras = hiddenCams.Count;
            hidCameras = hiddenCams.Count > 0;
        }

        void ShowGameCameras()
        {
            foreach (var c in hiddenCams) if (c != null) c.enabled = true;
            hiddenCams.Clear();
        }

        // Rendimiento: en el hilo principal, el juego (de un envío al siguiente, sin la espera), la espera al casco
        // (xrWaitFrame) y los ojos; en la GPU, entre las marcas del frame (ver NativeBridge.Mark).
        double loopEnd;
        float gameMsSum, waitMsSum;
        int timedFrames;
        readonly float[] gpuSeg = new float[32];

        string TimingReport(int eyeFrames)
        {
            int n = Mathf.Max(1, timedFrames);
            string s = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Tiempos por frame: CPU del juego {0:F2} ms, espera al casco {1:F2} ms, CPU de los ojos {2:F2} ms, monitor {3}",
                gameMsSum / n, waitMsSum / n, EyeRenderMs,
                !MonitorMirror ? "con el juego" : HiddenCameras > 0 ? "copia del casco (" + HiddenCameras + " cámaras sin dibujar)" : "con el juego (copia pedida, sin aplicar)");
            gameMsSum = waitMsSum = 0f;
            timedFrames = 0;
            if (NativeBridge.GpuStats == null) return s + "; GPU sin medir (DLL nativo antiguo)";
            NativeBridge.GpuStats(gpuSeg, out float total, out int frames, out int dropped);
            if (frames == 0) return s + "; GPU sin datos (" + dropped + " frames descartados)";
            float waitImage = 0f, endFrame = 0f;
            if (NativeBridge.SubmitCpu != null) NativeBridge.SubmitCpu(out waitImage, out endFrame);
            // Los dos ojos de la vista del casco sumados (marcas 10-18 y 20-28).
            System.Func<int, float> eyes = k => gpuSeg[10 + k] + gpuSeg[20 + k];
            return s + string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "; GPU {0:F2} ms: juego en el monitor {1:F2}, mundo de los ojos {2:F2}, HUD {3:F2}, menú y copia {4:F2}; "
                + "vista del casco (2 ojos): espera a la imagen {5:F2}, nitidez {6:F2}, difuminado {7:F2}, suelo y paredes {8:F2}, "
                + "neblina {9:F2}, luz ambiental {10:F2}, pantalla {11:F2}, motas y chispas {12:F2}, xrEndFrame {13:F2}; "
                + "hilo de render bloqueado: espera a la imagen {14:F2} ms, xrEndFrame {15:F2} ms; {16} frames medidos, {17} descartados",
                total, gpuSeg[1], gpuSeg[2] + gpuSeg[4], gpuSeg[3] + gpuSeg[5], gpuSeg[6] + gpuSeg[8],
                eyes(0), eyes(1), eyes(2), eyes(3), eyes(4) + eyes(7), eyes(5), eyes(6), eyes(8), gpuSeg[30] + gpuSeg[31],
                waitImage, endFrame, frames, dropped);
        }

        IEnumerator Loop()
        {
            var wait = new WaitForEndOfFrame();
            float nextStat = Time.realtimeSinceStartup + 5f;
            uint pairsAtStat = 0;
            float renderMsSum = 0f;
            int renderMsCount = 0;
            float worstFrame = 0f;  // el frame más largo del intervalo (los tirones se ven aquí)
            double lastReal = 0;
            int longFrames = 0;     // frames que tardaron más de 1,5 periodos del casco
            var sw = new System.Diagnostics.Stopwatch();
            while (Active)
            {
                yield return wait;
                ShowGameCameras();
                bool monitorMirror = hidCameras;
                hidCameras = false;
                eyesDrawn = false;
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

                for (int e = 0; e < 2; e++)
                {
                    if (!eyeRender[e].IsCreated()) eyeRender[e].Create();
                    if (!eyeOut[e].IsCreated()) eyeOut[e].Create();
                }

                double resumed = Time.realtimeSinceStartupAsDouble;
                if (loopEnd > 0) gameMsSum += (float)((resumed - loopEnd) * 1000.0);
                sw.Reset();
                sw.Start();
                int begun = NativeBridge.BeginFrame(out var info, eyeOut[0].GetNativeTexturePtr(), eyeOut[1].GetNativeTexturePtr());
                sw.Stop();
                waitMsSum += (float)sw.Elapsed.TotalMilliseconds;
                timedFrames++;
                if (begun == 0)
                {
                    loopEnd = 0;
                    StopPacing();
                    continue;  // sesión todavía sin arrancar o en pausa: el juego sigue en plano
                }
                double tBefore = PerfProbe.Start();
                if (info.periodMs > 0f) RefreshHz = 1000f / info.periodMs;
                // VISIBLE (4) cuenta también: en el Steam Frame sin PC la sesión no pasa de ahí aunque tengas el casco puesto.
                if (info.sessionState == 5 || info.sessionState == 4) { if (FocusedSince < 0f) FocusedSince = Time.realtimeSinceStartup; }
                else FocusedSince = -1f;
                Pace(info);

                // El stage se coloca cuando la sesión tiene el foco (estado 5). Antes, Virtual Desktop da una pose provisional.
                if (info.viewsValid != 0 && wantRecenter && firstValidView < 0f) firstValidView = Time.realtimeSinceStartup;
                if (info.viewsValid != 0 && wantRecenter && (info.sessionState == 5 || recenterNow || Time.realtimeSinceStartup - firstValidView > 20f))
                {
                    wantRecenter = false;
                    recenterNow = false;
                    TakeView(info);
                    MenuUI.Toast(Loc.T("Recentrado"), 1.5f);
                }

                if (info.viewsValid != 0 && !wantRecenter && ScreenMode != null && ScreenMode.Value == "Follow") Follow(info);
                if (!wantRecenter) UpdateViewScale();
                if (!wantRecenter && info.viewsValid != 0) CheckAutoRecenter(info);

                PerfProbe.Part("bucle antes de los ojos", tBefore);
                if (info.shouldRender != 0)
                {
                    sw.Reset();
                    sw.Start();
                    bool sameTest = equalityNext;
                    if (sameTest) { equalityNext = false; EyeRenderer.SameEyes = true; }
                    bool drewGame;
                    NativeBridge.Mark(1);
                    try { drewGame = !TestPattern.Value && RenderGame(info); }
                    finally { EyeRenderer.SameEyes = false; }
                    if (sameTest) CompareEyes(drewGame);
                    // HUD compartido: viaja con este frame (el nativo lo pega sobre cada ojo al componer).
                    if (drewGame && EyeRenderer.SharedHudUsed && NativeBridge.SetFrameHud != null)
                        NativeBridge.SetFrameHud(EyeRenderer.SharedHudTex, EyeRenderer.SharedHudOffL, EyeRenderer.SharedHudOffR,
                            FlipY == null || FlipY.Value ? 1 : 0);  // CopyOut voltea los ojos; el HUD hay que voltearlo igual al leerlo
                    if (!drewGame)
                    {
                        if (TestPattern.Value) for (int e = 0; e < 2; e++) Graphics.Blit(pattern[e], eyeRender[e]);
                        else FallbackUi.Render(eyeRender[0], eyeRender[1]);
                    }
                    NativeBridge.Mark(6);
                    double tMenu = PerfProbe.Start();
                    DrawMenu();
                    PerfProbe.Part("menú del mod", tMenu);
                    if (captureNext) { captureNext = false; SaveEyeCapture(); }
                    if (burstLeft > 0) BurstStep();
                    tMenu = PerfProbe.Start();
                    for (int e = 0; e < 2; e++) CopyOut(e);
                    PerfProbe.Part("copia al casco", tMenu);
                    sw.Stop();
                    renderMsSum += (float)sw.Elapsed.TotalMilliseconds;
                    renderMsCount++;
                    if (drewGame) renderedPairs++;
                    eyesDrawn = drewGame;
                    // Las cámaras del juego no se dibujaron para el monitor: el monitor enseña el ojo izquierdo.
                    if (monitorMirror) Graphics.Blit(eyeRender[0], (RenderTexture)null);
                }
                double tAfter = PerfProbe.Start();
                GL.IssuePluginEvent(NativeBridge.RenderEvent, NativeBridge.EventSubmit);
                NativeBridge.Mark(31);
                submittedPairs++;
                MotionProbe.Sample();
                OverlayCanvases.Tick();
                PerfProbe.Part("bucle tras los ojos", tAfter);
                loopEnd = Time.realtimeSinceStartupAsDouble;
                // Tiempo real (con el ritmo del casco, unscaledDeltaTime es el paso que le damos al juego, no lo que tardó).
                double nowReal = Time.realtimeSinceStartupAsDouble;
                float dt = lastReal > 0 ? (float)(nowReal - lastReal) : 0f;
                lastReal = nowReal;
                if (dt > worstFrame) worstFrame = dt;
                if (dt > 0f) { PerfProbe.Interval(dt * 1000f); PerfProbe.EndFrame(dt * 1000f, info.periodMs); }
                if (info.periodMs > 0f && dt * 1000f > info.periodMs * 1.5f) longFrames++;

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
                    EyeRenderMs = renderMsCount > 0 ? renderMsSum / renderMsCount : 0f;
                    float worldMs = renderMsCount > 0 ? EyeRenderer.WorldMs / renderMsCount : 0f;
                    float hudMs = renderMsCount > 0 ? EyeRenderer.HudMs / renderMsCount : 0f;
                    EyeRenderer.WorldMs = EyeRenderer.HudMs = 0f;
                    NativeBridge.Stats(out uint frames, out uint layers, out uint skipped);
                    Plugin.Log.LogInfo(string.Format("XR stats: {0:F0} frames/s, enviados {1}, con imagen {2}, saltados {3}, casco {4:F1} Hz, CPU de los ojos {5:F2} ms (mundo {9:F2}, HUD {10:F2}), "
                        + "frames largos {6}, peor {7:F1} ms, escena {8}",
                        (submittedPairs - pairsAtStat) / 5f, frames, layers, skipped, RefreshHz, EyeRenderMs,
                        longFrames, worstFrame * 1000f, UnityEngine.SceneManagement.SceneManager.GetActiveScene().name, worldMs, hudMs));
                    Plugin.Log.LogInfo(TimingReport(renderMsCount));
                    Plugin.Log.LogInfo(PerfProbe.Report(renderMsCount));
                    Plugin.Log.LogInfo(MotionProbe.Report());
                    Plugin.Log.LogInfo(EyeRenderer.ComfortReport());
                    if (EyeRenderer.NearBoost > 0.01f || HudLayers.Relief > 0.01f || EyeRenderer.Shadow > 0.01f) Plugin.Log.LogInfo(DepthCurve.Stats());
                    if (EyeRenderer.Shadow > 0.01f) Plugin.Log.LogInfo(EyeRenderer.ShadowStatus());
                    if (HudLayers.Relief > 0.01f) Plugin.Log.LogInfo(HudLayers.ReliefStatus());
                    Plugin.Log.LogInfo(HudLayers.TextStatus());
                    Plugin.Log.LogInfo("Proyección de cada ojo: " + (Tk2dProjectionPatch.Enabled ? "activada" : "apagada (como antes)")
                        + ", tk2dCamera frenada " + Tk2dProjectionPatch.Skipped + " veces en 5 s");
                    Tk2dProjectionPatch.Skipped = 0;
                    float fps = (submittedPairs - pairsAtStat) / 5f;
                    PerfText = string.Format("{0:F0}/{1:F0} fps · {5} {2} · {6} {3:F1} ms{4}", fps, RefreshHz, missedFrames, EyeRenderMs,
                        AvailableRates.Length > 0 ? " · " + Loc.T("casco") + ": " + AvailableRates : "", Loc.T("perdidos"), Loc.T("ojos"));
                    Plugin.Log.LogInfo(string.Format("Ritmo: frames del casco perdidos {0}, ritmo del casco {1}", missedFrames, pacing ? "activo" : "apagado"));
                    missedFrames = 0;
                    worstFrame = 0f;
                    longFrames = 0;
                    pairsAtStat = submittedPairs;
                    renderMsSum = 0f;
                    renderMsCount = 0;
                    nextStat = Time.realtimeSinceStartup + 5f;
                }
            }
        }

        // Fase 8. Cada frame se muestra en el casco en info.displayTime. El paso de tiempo del frame siguiente se elige para
        // que su estado del juego corresponda a la hora en que se verá (displayTime + un periodo): el movimiento avanza
        // lo mismo en cada imagen aunque el PC tarde más o menos en cada frame. Si se pierde un frame del casco, la imagen
        // llega un periodo tarde y ese periodo se suma al paso siguiente (recupera el tiempo, nunca cámara lenta).
        void Pace(NativeBridge.FrameInfo info)
        {
            if (info.displayTime <= 0 || info.periodMs <= 0f) { StopPacing(); return; }
            double t = info.displayTime / 1e9, period = info.periodMs / 1000.0;
            if (lastDisplay > 0 && t - lastDisplay > period * 1.5) missedFrames += (int)Math.Round((t - lastDisplay) / period) - 1;
            lastDisplay = t;
            if (CatchUp == null || !CatchUp.Value) { StopPacing(keepDisplay: true); return; }
            if (!pacing) { pacing = true; gameTime = t; }
            double err = t - gameTime;  // lo que el estado del juego va por detrás de la imagen que se está mostrando
            if (Math.Abs(err) > period * 6) { gameTime = t; err = 0; }  // tras una carga larga no se intenta recuperar todo
            double step = Math.Min(period * 4, Math.Max(period * 0.25, period + err));
            Time.captureDeltaTime = (float)step;
            gameTime += step;
        }

        void StopPacing(bool keepDisplay = false)
        {
            if (pacing) Time.captureDeltaTime = 0f;
            pacing = false;
            if (!keepDisplay) lastDisplay = 0;
        }

        static readonly StringBuilder ratesBuf = new StringBuilder(128);
        public string AvailableRates
        {
            get
            {
                if (!NativeBridge.Loaded || NativeBridge.RefreshRates == null) return "";
                ratesBuf.Length = 0;
                NativeBridge.RefreshRates(ratesBuf, ratesBuf.Capacity);
                return ratesBuf.ToString().Trim();
            }
        }

        bool RenderGame(NativeBridge.FrameInfo info)
        {
            Vector3 e0, e1;
            if (info.viewsValid != 0)
            {
                e0 = ToLocal(info.eye0);
                e1 = ToLocal(info.eye1);
            }
            else
            {
                // Sin seguimiento: los ojos en el punto de vista normal, con una separación fija.
                e0 = new Vector3(-0.0315f, 0f, 0f);
                e1 = new Vector3(0.0315f, 0f, 0f);
            }
            bool ok;
            // Los dos ojos se mueven con la cabeza suavizada, pero conservan su separación real.
            var head = (e0 + e1) * 0.5f;
            var smooth = SmoothHead(head);
            e0 += smooth - head;
            e1 += smooth - head;
            // Ideas 3: paralaje al girar. Hacia donde miras (respecto al frente de la pantalla), la cabeza se desplaza un poco más,
            // hasta 25 cm a 90°: igual para los dos ojos, así solo cambia el punto de vista, no la separación.
            if (TurnParallax > 0f && info.viewsValid != 0)
            {
                var q = Quaternion.Inverse(StageRot) * new Quaternion(info.eye0.qx, info.eye0.qy, info.eye0.qz, info.eye0.qw);
                var f = q * new Vector3(0f, 0f, -1f);  // OpenXR: mirar al frente es -z
                var shift = new Vector3(f.x, f.y, 0f) * (0.25f * TurnParallax);
                smooth += shift; e0 += shift; e1 += shift;
            }
            try { ok = EyeRenderer.Render(smooth, e0, e1, EffWidth, eyeRender[0], eyeRender[1]); }
            catch (Exception ex) { Plugin.Log.LogError("Error al renderizar los ojos: " + ex); ok = false; }
            if (!ok && !loggedNoGame) { loggedNoGame = true; Plugin.Log.LogInfo("No hay cámaras del juego (carga o cambio de escena): negro con la UI sin cámara encima"); }
            if (ok) loggedNoGame = false;
            return ok;
        }

        // Posición del ojo respecto al punto de vista del recentrado, girada al frente del stage y en ejes de Unity.
        Vector3 ToLocal(NativeBridge.EyeView e)
        {
            var l = Quaternion.Inverse(StageRot) * (new Vector3(e.px, e.py, e.pz) - viewPoint);  // OpenXR: z hacia atrás
            return new Vector3(l.x, l.y, -l.z);
        }

        // Copia la imagen del ojo a la textura que lee el nativo, girada en vertical si hace falta.
        void CopyOut(int e)
        {
            bool flip = FlipY == null || FlipY.Value;
            if (flip) Graphics.Blit(eyeRender[e], eyeOut[e], new Vector2(1f, -1f), new Vector2(0f, 1f));
            else Graphics.Blit(eyeRender[e], eyeOut[e]);
        }

        // El menú del mod lo dibuja MenuUI con IMGUI, también en su propia textura (Menu.VrTarget, tamaño de pantalla y fondo
        // transparente). Aquí se pega esa textura entera en cada ojo, sin paralaje, sobre el stage.
        void DrawMenu()
        {
            // Fase 9: el HUD de depuración F10 también llega al casco, por el mismo camino (debajo del menú).
            if (Diag != null && Diag.VrTarget != null && Diag.VrTargetFrame >= Time.frameCount - 1) DrawFull(Diag.VrTarget);
            if (Menu == null || !(Menu.IsOpen || Menu.ToastVisible)) return;
            var src = Menu.VrTarget;
            if (src == null || Menu.VrTargetFrame < Time.frameCount - 1) return;
            Texture tex = src;
            if (FlipMenu != null && FlipMenu.Value)
            {
                if (menuFlipped == null || menuFlipped.width != src.width || menuFlipped.height != src.height)
                {
                    if (menuFlipped != null) { menuFlipped.Release(); Destroy(menuFlipped); }
                    menuFlipped = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32) { name = "SilksongVR menu flipped", hideFlags = HideFlags.HideAndDontSave };
                    menuFlipped.Create();
                }
                Graphics.Blit(src, menuFlipped, new Vector2(1f, -1f), new Vector2(0f, 1f));
                tex = menuFlipped;
            }
            DrawFull(tex);
        }

        void DrawFull(Texture tex)
        {
            for (int e = 0; e < 2; e++)
            {
                var target = eyeRender[e];
                var old = RenderTexture.active;
                RenderTexture.active = target;
                GL.PushMatrix();
                GL.LoadPixelMatrix(0, target.width, target.height, 0);
                Graphics.DrawTexture(new Rect(0, 0, target.width, target.height), tex);
                GL.PopMatrix();
                RenderTexture.active = old;
            }
        }

        void TakeView(NativeBridge.FrameInfo info)
        {
            var a = new Vector3(info.eye0.px, info.eye0.py, info.eye0.pz);
            var b = new Vector3(info.eye1.px, info.eye1.py, info.eye1.pz);
            viewPoint = (a + b) * 0.5f;
            var forward = new Quaternion(info.eye0.qx, info.eye0.qy, info.eye0.qz, info.eye0.qw) * new Vector3(0f, 0f, -1f);
            viewTurn = Quaternion.Euler(0f, Mathf.Atan2(-forward.x, -forward.z) * Mathf.Rad2Deg, 0f);
            eyeTanSpan = Mathf.Tan(info.eye0.right) - Mathf.Tan(info.eye0.left);
            Plugin.Log.LogInfo(string.Format("Recentrado: cabeza en ({0:F2}, {1:F2}, {2:F2}), giro {3:F0}°, el casco recomienda {4} px de ancho por ojo sobre {5:F2} de vista plana",
                viewPoint.x, viewPoint.y, viewPoint.z, viewTurn.eulerAngles.y, NativeBridge.RecommendedWidth(), eyeTanSpan));
            ApplyStage();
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
    }
}
