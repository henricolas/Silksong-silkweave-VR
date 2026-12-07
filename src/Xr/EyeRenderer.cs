using System.Collections.Generic;
using UnityEngine;

namespace SilksongVR
{
    // Renderiza el juego una vez por ojo, desde el mismo tick, en la textura de ese ojo.
    //
    // Silksong dibuja el mundo con tres cámaras encadenadas, todas hijas de tk2dCamera (ver docs/game-notes.md):
    //   Darkness Camera (40) -> RT de oscuridad
    //   BlurCamera (45)      -> RT del fondo lejano difuminado (más allá del corte near/far, que cambia por escena)
    //   tk2dCamera (50)      -> plano jugable y primer plano; pega las RT anteriores con un blit en coordenadas de pantalla
    // y luego HudCamera (100, ortográfica) dibuja HUD y menús encima. Para cada ojo se renderizan las tres del mundo
    // desde la posición de ese ojo y con la misma proyección descentrada, así el fondo pegado en pantalla casa con el
    // primer plano. HudCamera se dibuja tal cual (sin paralaje, sobre el stage) hasta la Fase 7.
    //
    // Geometría (como OriVR): el ojo en reposo ocupa el sitio de la cámara del juego, así se conserva la perspectiva
    // original; el desplazamiento del ojo en la sala, en metros, se pasa a unidades del juego con el ancho del stage.
    // La proyección descentrada hace que el plano z = planeZ del juego caiga exactamente sobre el rectángulo del stage.
    internal static class EyeRenderer
    {
        public static float Separation = 1.5f;  // fuerza de la separación entre ojos (1 = natural)
        public static float HeadScale = -1f;    // unidades del juego que se mueve la cámara por metro de cabeza (<0: natural, la misma escala que el stage)
        public static float PopOut;             // 0: el plano jugable queda sobre el stage; más alto acerca la escena

        // Límite de divergencia. La separación entre las imágenes de los dos ojos para un objeto a z unidades detrás del
        // plano es IPD · Separation · g(z), con g(z) = 1 − (dist+planeZ)/(dist+z): no depende del tamaño del stage. Si
        // pasa de la IPD los ojos tendrían que mirar hacia fuera para fusionarlo; no pueden y el fondo se ve plano o
        // doble. Con dist 38 y el fondo más lejano a ~150 unidades, g ≈ 0,8: por encima de ~1,2 el fondo diverge.
        // Con el límite activo la separación se recorta para que lo más lejano quede justo en el infinito.
        public static bool LimitDivergence;  // desactivado por defecto: probado en el casco, se prefiere sin recorte
        public const float FarthestContent = 150f;  // z del fondo más lejano en los volcados (máx. 153 en Tut_01)
        public static float EffectiveSeparation { get; private set; } = 1f;

        public static bool ClampToRoom = true;
        public static bool MonoCinematics = true;

        static Vector3 ClampHead(GameCameras gc, Vector3 camPos, Vector3 head)
        {
            var cc = gc.cameraController;
            if (cc == null) return head;
            try
            {
                // Si la cámara del juego ya está fuera de los límites (zonas que lo permiten), no se recorta nada.
                var here = cc.KeepWithinSceneBounds(camPos);
                if (Mathf.Abs(here.x - camPos.x) > 0.01f || Mathf.Abs(here.y - camPos.y) > 0.01f) return head;
                var moved = cc.KeepWithinSceneBounds(camPos + new Vector3(head.x, head.y, 0f));
                return new Vector3(moved.x - camPos.x, moved.y - camPos.y, head.z);
            }
            catch (System.Exception) { return head; }
        }

        // Fase 9: modo 2D (sin 3D ni head tracking, atajo F6) y profundidad del fondo lejano (BlurCamera) respecto al resto.
        public static bool Flat;
        public static bool SameEyes;
        // Ideas 3, tanda B
        public static bool AutoDepth;          // profundidad automática por sala
        public static float FloatingWindow;    // 0: sin ventana flotante; 1: tapa la separación del primer plano más cercano
        static float autoSep = -1f;
        // Z del fondo más lejano: la medida de la sala si la hay, si no la de los volcados.
        public static float Far => RoomDepth.Far > 1f ? RoomDepth.Far : FarthestContent;
        public static float Near => RoomDepth.Near < -1f ? RoomDepth.Near : -24f;
        static Material maskMat;  // prueba de igualdad: los dos ojos desde el mismo punto
        // Experimental: aleja la cámara del juego (1 = como el juego). Los ojos se colocan Zoom veces más lejos del plano
        // jugable y la ventana al mundo crece igual: se ve más escenario, todo más pequeño, en la misma pantalla. Usa el
        // mismo mecanismo que acercar o alejar la cabeza (near/far corregidos), no cambia la proporción de la imagen.
        public static float Zoom = 1f;
        public static float BackgroundDepth = 1f;

        // Ideas 5, tanda A.
        // Empujón: en golpes y daño la escena sale un instante hacia ti (un pulso de «Salir de la pantalla») y vuelve.
        public static float Punch;
        static float punchTarget, punchShown;
        public static void Kick(float strength) { kicks++; if (Punch > 0f) punchTarget = Mathf.Max(punchTarget, Mathf.Clamp01(strength)); }
        // Prueba desde el menú: viñeta entera 2,5 s, un empujón entero a los 0,5 s y una captura de los ojos a los 0,6 s.
        static float testStart = -1f;
        static bool testKicked, testCaptured;
        public static void TestComfort()
        {
            testStart = Time.unscaledTime; testKicked = testCaptured = false;
            Kick(1f);
            MenuUI.Toast(Loc.T("Prueba de empujón y viñeta"));
        }
        static float TestTick()
        {
            if (testStart < 0f) return 0f;
            float t = Time.unscaledTime - testStart;
            if (t > 2.5f) { testStart = -1f; return 0f; }
            if (!testKicked && t > 0.5f) { testKicked = true; Kick(1f); }
            if (!testCaptured && t > 0.6f) { testCaptured = true; Plugin.Rig?.RequestEyeCapture(); }
            return 1f;
        }
        // Para el log cada 5 s: golpes recibidos y máximos de velocidad, viñeta y empujón.
        static int kicks;
        static float maxSpeed, maxVignette, maxPunch, maxPlaneShift;
        public static string ComfortReport()
        {
            string r = string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "Confort (5 s): opciones empujón {0:0%} viñeta {1:0%}; golpes {2}, empujón máx {3:0%} (ojos {4:F2} uds más cerca), velocidad máx {5:F2} anchos/s, viñeta máx {6:0%}",
                Punch, Vignette, kicks, maxPunch, maxPlaneShift, maxSpeed, maxVignette);
            kicks = 0; maxSpeed = maxVignette = maxPunch = maxPlaneShift = 0f;
            return r;
        }
        // Viñeta de confort: oscurece los bordes cuando la cámara del juego va muy deprisa.
        public static float Vignette;
        static float vignetteShown, camSpeed;
        static Vector3 lastCamPos;
        static bool haveCamPos;
        // Ideas 5, tanda C: primer plano con más separación entre ojos (1 = como el resto), sin mover nada del juego.
        // Unity pinta los objetos transparentes por sorting layer, orden en la capa, cola del material y, al final, de lejos
        // a cerca. Aquí se calcula ese mismo orden y, desde el primer objeto del primer plano, el resto de la lista (la cola: el
        // primer plano y lo que el juego pinta encima, como la viñeta oscura de Hornet o su luz) no entra en la pasada normal
        // de la cámara (forceRenderingOff solo mientras Unity decide qué ve) y un CommandBuffer, justo después de los
        // transparentes, la pinta en el mismo orden: el primer plano desde unos ojos más separados y lo demás desde los de
        // siempre. Después vienen los efectos de imagen del juego como siempre, así que el color no cambia.
        // Intentos anteriores, descartados: (1) la imagen entera otra vez con más separación pegada donde había primer plano
        // (las capas translúcidas que cubren la pantalla hacían que todo saliera doble); (2) el primer plano con una cámara
        // propia pegado al final (sin los filtros del juego: se perdía color); (3) el primer plano pintado lo último, encima de
        // la viñeta de Hornet y de su luz (cambiaba de color y desentonaba).
        public static float Foreground = 1f;
        public const float ForegroundSplit = -1.5f;  // Hornet y el terreno están en z ≈ 0; la decoración de delante, de -1 a -24
        const float ForegroundRamp = 4f;             // la separación extra crece sin saltos entre z = -1,5 y z = -5,5
        const int ForegroundMaxTail = 400;
        struct FgItem { public Renderer r; public int layer, order, queue; public float d2, w; public bool cand, draw; }
        static readonly List<Renderer> fgRenderers = new List<Renderer>();
        static readonly List<FgItem> fgSorted = new List<FgItem>(), fgTail = new List<FgItem>();
        static readonly List<Material> fgMats = new List<Material>();
        static readonly System.Comparison<FgItem> fgCompare = (a, b) =>
        {
            if (a.layer != b.layer) return a.layer.CompareTo(b.layer);
            if (a.order != b.order) return a.order.CompareTo(b.order);
            if (a.queue != b.queue) return a.queue.CompareTo(b.queue);
            return b.d2.CompareTo(a.d2);  // de lejos a cerca
        };
        static float fgNextScan, fgSceneStart;
        static int fgSceneHandle = -1, fgFrame = -1, fgLoggedScene = -1, fgOverlay = int.MinValue, fgCount, fgLoose, fgPlayValue = int.MinValue;
        static string fgPlayLayer = "-";
        static UnityEngine.Rendering.CommandBuffer fgCmd;
        static Camera fgHideCam;
        static bool fgHiding, fgHooked;

        // Los renderers de la escena (se buscan al cambiar de escena y cada 2 s).
        static void ScanForeground()
        {
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (scene == fgSceneHandle && Time.unscaledTime < fgNextScan) return;
            if (scene != fgSceneHandle) fgSceneStart = Time.unscaledTime;
            fgSceneHandle = scene;
            fgNextScan = Time.unscaledTime + 2f;
            fgRenderers.Clear();
            fgRenderers.AddRange(Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
        }

        static int LayerValue(string name)
        {
            foreach (var l in SortingLayer.layers) if (l.name == name) return l.value;
            return int.MaxValue;
        }

        // Una vez por fotograma: el orden de pintado de lo visible y la cola desde el primer objeto del primer plano.
        // Primer plano: delante de z = ForegroundSplit, en una sorting layer no inferior a la del plano jugable (si no, el juego
        // lo pinta detrás de Hornet y separarlo más haría que se contradijeran), por debajo de las capas de efectos (Vignette y
        // siguientes), no pegado a la cámara y no tan grande como para tapar la pantalla (velos y nieblas se quedan como están).
        static void PrepareForeground(Camera main)
        {
            if (fgFrame == Time.frameCount) return;
            fgFrame = Time.frameCount;
            ScanForeground();
            if (fgOverlay == int.MinValue) fgOverlay = LayerValue("Vignette");
            fgSorted.Clear();
            fgTail.Clear();
            int mask = main.cullingMask;
            var camPos = main.transform.position;
            float tanW = Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad) * main.aspect;
            int play = int.MinValue;
            foreach (var r in fgRenderers)
            {
                if (r == null || !r.enabled || r.forceRenderingOff || !r.isVisible || !r.gameObject.activeInHierarchy) continue;
                if ((mask & (1 << r.gameObject.layer)) == 0) continue;
                // Partículas, estelas y demás no se pasan al CommandBuffer: se quedan en la pasada normal (se cuentan, por si alguna
                // cae dentro de la cola y queda fuera de orden).
                bool draw = r is SpriteRenderer || r is MeshRenderer || r is SkinnedMeshRenderer;
                var m = r.sharedMaterial;
                if (m == null || m.renderQueue <= 2500) continue;  // solo transparentes
                var b = r.bounds;
                int layer = SortingLayer.GetLayerValueFromID(r.sortingLayerID);
                if (layer < fgOverlay && Mathf.Abs(b.center.z) < 1f && layer > play) play = layer;
                bool cand = false;
                float w = 0f;
                if (draw && b.max.z < ForegroundSplit && layer < fgOverlay && !r.transform.IsChildOf(main.transform))
                {
                    float depth = b.center.z - camPos.z;
                    cand = depth > 0.1f && b.size.x < 1.6f * depth * tanW;
                    w = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((ForegroundSplit - b.center.z) / ForegroundRamp));
                }
                fgSorted.Add(new FgItem { r = r, layer = layer, order = r.sortingOrder, queue = m.renderQueue, d2 = (b.center - camPos).sqrMagnitude, w = w, cand = cand, draw = draw });
            }
            fgSorted.Sort(fgCompare);
            int first = -1;
            fgCount = 0;
            for (int i = 0; i < fgSorted.Count; i++)
            {
                var it = fgSorted[i];
                it.cand = it.cand && it.layer >= play;
                if (!it.cand) it.w = 0f;
                fgSorted[i] = it;
                if (it.cand) { fgCount++; if (first < 0) first = i; }
            }
            fgLoose = 0;
            if (first >= 0 && fgSorted.Count - first <= ForegroundMaxTail)
                for (int i = first; i < fgSorted.Count; i++)
                {
                    if (fgSorted[i].draw) fgTail.Add(fgSorted[i]);
                    else fgLoose++;
                }
            if (play != fgPlayValue) { fgPlayValue = play; fgPlayLayer = play == int.MinValue ? "-" : LayerName(play); }
            // Una vez por escena, cuando ya hay primer plano (o a los 5 s si no lo hay): al cargar aún no se ha visto nada.
            if (fgLoggedScene != fgSceneHandle && (fgCount > 0 || Time.unscaledTime > fgSceneStart + 5f))
            {
                fgLoggedScene = fgSceneHandle;
                var sb = new System.Text.StringBuilder();
                sb.Append("Primer plano: ").Append(fgCount).Append(" objetos, cola de ").Append(fgTail.Count).Append(" (de ")
                  .Append(fgSorted.Count).Append(" transparentes visibles); capa del plano jugable = ").Append(fgPlayLayer)
                  .Append("; partículas u otros dentro de la cola, sin reordenar: ").Append(fgLoose);
                int shown = 0;
                foreach (var it in fgTail)
                {
                    if (shown++ >= 14) { sb.Append("\n  …"); break; }
                    sb.Append("\n  ").Append(it.cand ? "[1er plano] " : "[encima]    ").Append(it.r.name).Append(" | ")
                      .Append(LayerName(it.layer)).Append('/').Append(it.order).Append(" cola=").Append(it.queue)
                      .Append(" z=").Append(it.r.bounds.center.z.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
                }
                Plugin.Log.LogInfo(sb.ToString());
            }
        }

        static string LayerName(int value)
        {
            foreach (var l in SortingLayer.layers) if (l.value == value) return l.name;
            return value.ToString();
        }

        // Saca la cola de la pasada normal: solo hasta que Unity ha decidido qué dibuja (onPreRender va después del
        // culling), y entonces se devuelve todo a su estado para que el CommandBuffer pueda pintarlo.
        static void HideTail(Camera cam)
        {
            if (!fgHooked) { fgHooked = true; Camera.onPreRender += c => { if (fgHiding && c == fgHideCam) ShowTail(); }; }
            fgHideCam = cam;
            foreach (var it in fgTail) if (it.r != null) it.r.forceRenderingOff = true;
            fgHiding = true;
        }

        static void ShowTail()
        {
            if (!fgHiding) return;
            fgHiding = false;
            foreach (var it in fgTail) if (it.r != null) it.r.forceRenderingOff = false;
        }

        // El CommandBuffer de un ojo: la cola en orden, el primer plano con la separación multiplicada (sube de 1 a Foreground
        // con la distancia al plano jugable) y lo demás con la vista normal.
        static UnityEngine.Rendering.CommandBuffer BuildForeground(Vector3 eyeOff, float sepUpm, Vector3 headUnits, Matrix4x4 view, float dz,
            float n, float f, float halfH, float aspect, float dist, float eyeDist, float planeZ, Matrix4x4 eyeView, Matrix4x4 eyeProj)
        {
            if (fgCmd == null) fgCmd = new UnityEngine.Rendering.CommandBuffer { name = "SilksongVR foreground" };
            fgCmd.Clear();
            float lastK = -1f;
            foreach (var it in fgTail)
            {
                if (it.r == null) continue;
                float k = 1f + (Foreground - 1f) * it.w;
                if (Mathf.Abs(k - lastK) > 0.005f)
                {
                    lastK = k;
                    if (it.w <= 0f) fgCmd.SetViewProjectionMatrices(eyeView, eyeProj);
                    else
                    {
                        var l = eyeOff * (sepUpm * k) + headUnits;
                        fgCmd.SetViewProjectionMatrices(Matrix4x4.TRS(new Vector3(-l.x, -l.y, -dz), Quaternion.identity, Vector3.one) * view,
                            EyeProjection(n, f, halfH, aspect, dist, l.x, l.y, eyeDist, planeZ));
                    }
                }
                it.r.GetSharedMaterials(fgMats);
                for (int s = 0; s < fgMats.Count; s++)
                    if (fgMats[s] != null) fgCmd.DrawRenderer(it.r, fgMats[s], s);
            }
            fgCmd.SetViewProjectionMatrices(eyeView, eyeProj);
            return fgCmd;
        }

        static bool loggedFgError;
        static void LogFgError(System.Exception ex) { if (!loggedFgError) { loggedFgError = true; Plugin.Log.LogWarning("Primer plano: " + ex); } }

        public static string ForegroundStatus() => Foreground > 1.01f
            ? "Primer plano ×" + Foreground.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + ": " + fgCount + " objetos, cola " + fgTail.Count + " (+" + fgLoose + " sin reordenar), capa jugable " + fgPlayLayer
            : "Primer plano: desactivado";

        // Asomarse: el head tracking crece cuanto más te inclinas hacia la pantalla (hasta 1 + 2·Lean veces).
        public static float Lean;

        // true mientras se renderizan los ojos (para parches y diagnóstico).
        public static bool InEyeRender;

        // Tiempo de CPU acumulado (ms) en las cámaras del mundo y en el HUD; XrRig los lee y los pone a cero.
        public static float WorldMs, HudMs;

        // Geometría del último frame, para el informe de profundidad de F11.
        static readonly float[] lastEyeX = new float[2], lastEyeDist = new float[2];
        static float lastHalfW, lastPlaneZ, lastUpm, lastIpd;
        static int lastWidth;
        static float lastStageWidth;
        static bool lastFlat;

        // Ideas 3: separación en el stage del fondo más lejano (que dibuja BlurCamera, con su propia profundidad) dividida
        // entre la distancia real de los ojos. 1 = los ojos tendrían que ir paralelos; más, mirar hacia fuera. -1 sin datos.
        public static float FarRatio
        {
            get
            {
                if (lastWidth == 0 || lastIpd < 0.001f) return -1f;
                if (lastFlat) return 0f;
                float dM = (PlaneX(1, Far) - PlaneX(0, Far)) / (2f * lastHalfW) * lastStageWidth;
                return dM * BackgroundDepth / lastIpd;
            }
        }

        public static string ComfortText()
        {
            if (Plugin.Rig == null || !Plugin.Rig.Active) return "-";
            float r = FarRatio;
            if (r < 0f) return "-";
            string state = r < 0.85f ? Loc.T("cómodo") : r <= 1.0f ? Loc.T("al límite") : Loc.T("los ojos divergen");
            return Mathf.RoundToInt(r * 100f) + " % · " + state;
        }

        // Separación entre ojos en la imagen (píxeles) y profundidad aparente detrás del stage para objetos a varias
        // distancias del plano jugable (unidades del juego; negativo = primer plano). Igual geometría que EyeProjection.
        public static string DepthReport(float stageDistance, float stageWidth)
        {
            if (lastWidth == 0) return "sin datos";
            var sb = new System.Text.StringBuilder();
            sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "ojos separados {0:F3} m (real), en el juego {1:F2} uds (x {2:F2} / {3:F2}), {4:F2} uds/m, separación usada {5:F2}, cabeza {6:F2} uds/m:",
                lastIpd, lastEyeX[1] - lastEyeX[0], lastEyeX[0], lastEyeX[1], lastUpm, EffectiveSeparation, HeadScale < 0 ? lastUpm : HeadScale);
            foreach (float z in new[] { -10f, 0f, 10f, 30f, 60f, 150f })
            {
                float px0 = PlaneX(0, z), px1 = PlaneX(1, z);
                float dPx = (px1 - px0) / (2f * lastHalfW) * lastWidth;
                float dM = (px1 - px0) / (2f * lastHalfW) * stageWidth;
                // Profundidad aparente: con separación d en el stage y ojos a p, el punto se ve a D·p/(p−d) de los ojos.
                string seen = lastIpd - dM > 0.0005f ? (stageDistance * lastIpd / (lastIpd - dM)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " m" : "infinito";
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " z={0:+0;-0;0}: {1:F1} px, se ve a {2};", z, dPx, seen);
            }
            return sb.ToString();
        }

        static float PlaneX(int i, float z)
        {
            float xe = lastEyeX[i], d = lastEyeDist[i];
            return xe + (0f - xe) * (d + lastPlaneZ) / Mathf.Max(0.01f, d + z);
        }
        static readonly System.Diagnostics.Stopwatch lap = new System.Diagnostics.Stopwatch();
        static float Lap() { float ms = (float)lap.Elapsed.TotalMilliseconds; lap.Restart(); return ms; }

        static readonly List<Camera> worldCams = new List<Camera>();
        static bool loggedCams;

        // headLocal / eyeLocal: posición de la cabeza y de cada ojo respecto al punto de vista del recentrado, en metros y
        // en ejes de Unity (x derecha, y arriba, z hacia delante). XrRig convierte las de OpenXR (z hacia atrás).
        public static bool Render(Vector3 headLocal, Vector3 eyeLocal0, Vector3 eyeLocal1, float stageWidth, RenderTexture rt0, RenderTexture rt1)
        {
            var gc = GameRefs.Cameras;
            if (gc == null || gc.mainCamera == null) return false;
            if (SameEyes) eyeLocal1 = eyeLocal0;
            var main = gc.mainCamera;
            var hud = gc.hudCamera;

            worldCams.Clear();
            foreach (var c in main.GetComponentsInChildren<Camera>(true))
                if (c != main) worldCams.Add(c);
            worldCams.Sort((a, b) => a.depth.CompareTo(b.depth));
            worldCams.Add(main);
            if (!loggedCams)
            {
                loggedCams = true;
                var names = new List<string>();
                foreach (var c in worldCams) names.Add(c.name + "(" + c.depth + ")");
                Plugin.Log.LogInfo("Cámaras del mundo por ojo: " + string.Join(", ", names) + (hud != null ? " + " + hud.name : ""));
            }

            // Inventario y otras pantallas congeladas: ver FrozenView.
            bool frozen = FrozenView.Active(out var frozenPlane, out var frozenCam, out float frozenBlur);

            float dist = -main.transform.position.z;  // el plano jugable es z = 0
            if (dist < 1f) dist = 38.1f;
            float camDist = dist;              // distancia real de las cámaras del juego al plano jugable
            dist *= Mathf.Max(1f, Zoom);       // la de los ojos (y la de la ventana al mundo)
            float aspect = rt0.width / (float)rt0.height;
            float halfH = dist * Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float unitsPerMetre = 2f * halfH * aspect / Mathf.Max(0.1f, stageWidth);
            float planeZ = PopOut * dist;
            float gFar = 1f - (dist + planeZ) / (dist + Far);
            // Empujón: sube rápido (30 ms) y baja en ~0,2 s. Acerca los ojos al plano jugable, como si te inclinaras de golpe
            // hacia la pantalla: la escena crece y sale hacia ti. (Primera versión: solo se movía el plano de la pantalla; eso
            // cambia la convergencia pero no el tamaño, y en el casco no se notaba.)
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            punchTarget *= Mathf.Exp(-dt / 0.22f);
            punchShown = Mathf.Lerp(punchShown, punchTarget, 1f - Mathf.Exp(-dt / 0.03f));
            float punchUnits = punchShown * Punch * 0.15f * dist;
            maxPlaneShift = Mathf.Max(maxPlaneShift, punchUnits);
            maxPunch = Mathf.Max(maxPunch, punchShown * Punch);
            UpdateVignette(main.transform.position, 2f * halfH * aspect / Mathf.Max(1f, Zoom), dt);
            float sep = Separation;
            // Automática: la separación que deja el fondo más lejano de esta sala al 90 % del límite (con la profundidad del
            // fondo aplicada), entre 0,3 y 2,5, y con un paso suave de una sala a otra.
            if (AutoDepth && gFar > 0.01f)
            {
                float want = Mathf.Clamp(0.9f / (gFar * Mathf.Max(0.2f, BackgroundDepth)), 0.3f, 2.5f);
                autoSep = autoSep < 0f ? want : Mathf.MoveTowards(autoSep, want, Time.unscaledDeltaTime * 1.5f);
                sep = autoSep;
            }
            else autoSep = -1f;
            if (LimitDivergence && gFar > 0.01f) sep = Mathf.Min(sep, 0.95f / gFar);
            EffectiveSeparation = sep;

            lastHalfW = halfH * (dist + planeZ) / dist * aspect;
            lastPlaneZ = planeZ;
            lastUpm = unitsPerMetre;
            lastIpd = (eyeLocal1 - eyeLocal0).magnitude;
            lastWidth = rt0.width;
            lastStageWidth = stageWidth;
            lastFlat = (MonoCinematics && gc.IsInCinematic) || Flat;
            // Movimiento de la cabeza en unidades del juego, igual para los dos ojos. Con ClampToRoom no deja que el centro de
            // la vista salga de los límites de la sala que usa la propia cámara del juego (CameraController).
            var headUnits = headLocal * (HeadScale < 0f ? unitsPerMetre : HeadScale);
            // Asomarse: a partir de 5 cm hacia la pantalla la ganancia crece, y llega al máximo a 35 cm.
            if (Lean > 0f) headUnits *= 1f + 2f * Lean * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((headLocal.z - 0.05f) / 0.3f));
            if (ClampToRoom) headUnits = ClampHead(gc, main.transform.position, headUnits);
            headUnits.z += punchUnits;
            // Cinemáticas en 2D: el vídeo está en el plano jugable; sin separación ni movimiento de cabeza queda plano y quieto.
            if ((MonoCinematics && gc.IsInCinematic) || Flat) { sep = 0f; headUnits = Vector3.zero; }
            float hudIpd = Flat ? 0f : (eyeLocal1 - eyeLocal0).magnitude;
            InEyeRender = true;
            lap.Restart();
            try
            {
                for (int i = 0; i < 2; i++)
                {
                    var rt = i == 0 ? rt0 : rt1;
                    var eye = i == 0 ? eyeLocal0 : eyeLocal1;
                    // Separación entre ojos y movimiento de la cabeza por separado, para poder ajustarlos cada uno.
                    var local = (eye - headLocal) * (sep * unitsPerMetre) + headUnits;
                    float x = local.x;
                    float y = local.y;
                    // Acercarse al stage (z positivo hacia delante en Unity) acerca la cámara al plano.
                    float eyeDist = Mathf.Max(dist - local.z, dist * 0.25f);
                    lastEyeX[i] = x;
                    lastEyeDist[i] = eyeDist;
                    // near/far son relativos a la cámara: al mover el ojo en z se mueven con él. Se corrigen para que los
                    // cortes queden fijos en el mundo; si no, el corte entre BlurCamera y la principal se desplaza al acercar
                    // la cabeza y los objetos cercanos a él saltan de una cámara (y de un plano) a otra.
                    float dz = eyeDist - camDist;
                    // El fondo lejano (BlurCamera) puede tener su propia separación; la cabeza y la distancia son las mismas,
                    // así el corte entre las dos cámaras sigue en su sitio.
                    var bgLocal = (eye - headLocal) * (sep * BackgroundDepth * unitsPerMetre) + headUnits;

                    var old = RenderTexture.active;
                    RenderTexture.active = rt;
                    GL.Clear(true, true, Color.black);
                    RenderTexture.active = old;

                    bool fg = Foreground > 1.01f && !lastFlat && !frozen && main.isActiveAndEnabled;
                    if (fg) { try { PrepareForeground(main); } catch (System.Exception ex) { fgTail.Clear(); LogFgError(ex); } fg = fgTail.Count > 0; }
                    foreach (var cam in worldCams)
                    {
                        if (!cam.isActiveAndEnabled && !(frozen && cam == frozenCam && cam.gameObject.activeInHierarchy)) continue;
                        var view = cam.worldToCameraMatrix;
                        float savedNear = cam.nearClipPlane, savedFar = cam.farClipPlane;
                        float n = Mathf.Max(savedNear + dz, 0.05f);
                        float f = Mathf.Max(savedFar + dz, n + 0.01f);
                        // También las propiedades near/far, no solo la matriz: Unity las usa para descartar objetos, y si se
                        // quedan sin mover hay una franja que ninguna cámara dibuja (comprobado con F11: un objeto junto al
                        // corte desaparecía, salía borroso o nítido según la distancia de la cabeza).
                        cam.nearClipPlane = n;
                        cam.farClipPlane = f;
                        bool bg = cam.name.IndexOf("Blur", System.StringComparison.OrdinalIgnoreCase) >= 0;
                        float cx = bg ? bgLocal.x : x, cy = bg ? bgLocal.y : y;
                        var eyeView = Matrix4x4.TRS(new Vector3(-cx, -cy, -dz), Quaternion.identity, Vector3.one) * view;
                        var eyeProj = EyeProjection(n, f, halfH, aspect, dist, cx, cy, eyeDist, planeZ);
                        cam.worldToCameraMatrix = eyeView;
                        cam.projectionMatrix = eyeProj;
                        cam.cullingMatrix = eyeProj * eyeView;
                        if (cam == main)
                        {
                            var savedTarget = cam.targetTexture;
                            cam.targetTexture = rt;
                            UnityEngine.Rendering.CommandBuffer fgBuf = null;
                            if (fg)
                            {
                                try
                                {
                                    fgBuf = BuildForeground(eye - headLocal, sep * unitsPerMetre, headUnits, view, dz, n, f, halfH, aspect, dist, eyeDist, planeZ, eyeView, eyeProj);
                                    cam.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardAlpha, fgBuf);
                                    HideTail(cam);
                                }
                                catch (System.Exception ex) { ShowTail(); if (fgBuf != null) cam.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardAlpha, fgBuf); fgBuf = null; LogFgError(ex); }
                            }
                            try { cam.Render(); }
                            finally
                            {
                                ShowTail();
                                if (fgBuf != null) cam.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardAlpha, fgBuf);
                            }
                            cam.targetTexture = savedTarget;
                        }
                        else
                        {
                            cam.Render();  // a su propia RT, que la principal pega a continuación
                        }
                        cam.ResetCullingMatrix();
                        cam.ResetWorldToCameraMatrix();
                        cam.ResetProjectionMatrix();
                        cam.nearClipPlane = savedNear;
                        cam.farClipPlane = savedFar;
                    }

                    if (FloatingWindow > 0f && !lastFlat) DrawFloatingWindow(rt, i);
                    if (vignetteShown > 0.005f) DrawVignette(rt, vignetteShown);
                    WorldMs += Lap();

                    if (hud != null && hud.isActiveAndEnabled)
                    {
                        // Profundidad del plano jugable (z = 0) en la escala de HudLayers: separación cruzada / IPD.
                        HudLayers.PlayPlane = hudIpd > 0.001f && lastEyeX[1] != lastEyeX[0]
                            ? (PlaneX(0, 0f) - PlaneX(1, 0f)) / (2f * lastHalfW) * stageWidth / hudIpd : 0f;
                        // El HUD y la UI se dibujan al tamaño de la pantalla, el mismo que usa el juego para el monitor.
                        // Si HudCamera cambia de tamaño de imagen, los canvas se reconstruyen enteros dos veces por frame
                        // (muy caro en el menú de título). Se dibuja sobre una copia del ojo a ese tamaño y se devuelve.
                        var big = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, rt.format);
                        Graphics.Blit(rt, big);
                        RenderTexture frozenTex = frozen ? FrozenView.Apply(frozenPlane, rt, frozenBlur) : null;
                        var savedTarget = hud.targetTexture;
                        hud.targetTexture = big;
                        HudLayers.Shift(hud, i, hudIpd, stageWidth);
                        try { hud.Render(); }
                        finally { HudLayers.Restore(); }
                        hud.targetTexture = savedTarget;
                        if (frozen) FrozenView.Restore(frozenPlane, frozenTex);
                        Graphics.Blit(big, rt);
                        RenderTexture.ReleaseTemporary(big);
                    }
                    HudMs += Lap();
                }
            }
            finally { InEyeRender = false; }
            return true;
        }

        // Ventana flotante (como en el cine 3D): lo que sale de la pantalla hacia ti y queda cortado por el borde confunde al
        // cerebro (el borde está detrás pero lo tapa). Tapando una franja del borde izquierdo en el ojo izquierdo y del derecho
        // en el derecho, el marco se ve tan cerca como el primer plano y deja de haber choque. El ancho es la separación del
        // primer plano más cercano de la sala (del frame anterior), con un degradado para que no sea un corte duro. Se dibuja
        // sobre el mundo y antes del HUD, así el HUD no se tapa.
        static void DrawFloatingWindow(RenderTexture rt, int eye)
        {
            if (lastWidth == 0 || lastHalfW <= 0f) return;
            float z = Near;
            float frac = (PlaneX(0, z) - PlaneX(1, z)) / (2f * lastHalfW) * FloatingWindow;
            if (frac <= 0.0005f) return;
            float w = Mathf.Min(frac, 0.08f) * rt.width;
            if (maskMat == null)
            {
                maskMat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
                maskMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                maskMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                maskMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
                maskMat.SetInt("_ZWrite", 0);
                maskMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
            }
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, rt.width, 0, rt.height);
            maskMat.SetPass(0);
            float h = rt.height, fade = w * 0.6f;
            // Ojo izquierdo: borde izquierdo; ojo derecho: borde derecho. Negro entero y luego degradado hacia dentro.
            float x0 = eye == 0 ? 0f : rt.width - w, x1 = eye == 0 ? w : rt.width;
            GL.Begin(GL.QUADS);
            GL.Color(Color.black);
            GL.Vertex3(x0, 0, 0); GL.Vertex3(x1, 0, 0); GL.Vertex3(x1, h, 0); GL.Vertex3(x0, h, 0);
            float inner = eye == 0 ? x1 : x0, outer = eye == 0 ? x1 + fade : x0 - fade;
            GL.Color(Color.black); GL.Vertex3(inner, 0, 0);
            GL.Color(new Color(0, 0, 0, 0)); GL.Vertex3(outer, 0, 0); GL.Vertex3(outer, h, 0);
            GL.Color(Color.black); GL.Vertex3(inner, h, 0);
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = old;
        }

        // Línea del HUD F10.
        public static string ComfortStatus() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Confort: cámara {0:F2} anchos/s, viñeta {1:0%}, empujón {2:0%}", camSpeed, vignetteShown, punchShown * Punch);

        // Velocidad de la cámara del juego en anchos de su encuadre por segundo. De 0,3 a 0,9 la viñeta va de nada a toda. Sube en ~0,15 s y baja en ~0,5 s. Los saltos de cámara (cambio de sala) no cuentan.
        static void UpdateVignette(Vector3 camPos, float viewWidth, float dt)
        {
            float target = 0f;
            if (haveCamPos && dt > 0.0001f && Vignette > 0f)
            {
                float moved = new Vector2(camPos.x - lastCamPos.x, camPos.y - lastCamPos.y).magnitude;
                if (moved < viewWidth * 0.3f)
                {
                    float speed = moved / dt / Mathf.Max(1f, viewWidth);
                    camSpeed = Mathf.Lerp(camSpeed, speed, 1f - Mathf.Exp(-dt / 0.1f));
                    target = Mathf.Clamp01((camSpeed - 0.3f) / 0.6f) * Vignette;
                }
            }
            lastCamPos = camPos;
            haveCamPos = true;
            target = Mathf.Max(target, TestTick());
            maxSpeed = Mathf.Max(maxSpeed, camSpeed);
            vignetteShown = Mathf.Lerp(vignetteShown, target, 1f - Mathf.Exp(-dt / (target > vignetteShown ? 0.15f : 0.5f)));
        }

        // Viñeta: degradados negros desde los cuatro bordes hacia dentro (hasta un 30 % del lado), igual en los dos ojos.
        static void DrawVignette(RenderTexture rt, float amount)
        {
            maxVignette = Mathf.Max(maxVignette, amount);
            EnsureMaskMat();
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0, rt.width, 0, rt.height);
            maskMat.SetPass(0);
            float w = rt.width, h = rt.height, a = Mathf.Sqrt(Mathf.Clamp01(amount)) * 0.95f;
            float k = Mathf.Sqrt(Mathf.Clamp01(amount)), bx = w * 0.35f * k, by = h * 0.35f * k;
            var dark = new Color(0, 0, 0, a);
            var clear = new Color(0, 0, 0, 0);
            GL.Begin(GL.QUADS);
            // izquierda, derecha, abajo, arriba
            GL.Color(dark); GL.Vertex3(0, 0, 0); GL.Color(clear); GL.Vertex3(bx, 0, 0); GL.Vertex3(bx, h, 0); GL.Color(dark); GL.Vertex3(0, h, 0);
            GL.Color(clear); GL.Vertex3(w - bx, 0, 0); GL.Color(dark); GL.Vertex3(w, 0, 0); GL.Vertex3(w, h, 0); GL.Color(clear); GL.Vertex3(w - bx, h, 0);
            GL.Color(dark); GL.Vertex3(0, 0, 0); GL.Vertex3(w, 0, 0); GL.Color(clear); GL.Vertex3(w, by, 0); GL.Vertex3(0, by, 0);
            GL.Color(clear); GL.Vertex3(0, h - by, 0); GL.Vertex3(w, h - by, 0); GL.Color(dark); GL.Vertex3(w, h, 0); GL.Vertex3(0, h, 0);
            GL.End();
            GL.PopMatrix();
            RenderTexture.active = old;
        }

        static void EnsureMaskMat()
        {
            if (maskMat != null) return;
            maskMat = new Material(Shader.Find("Hidden/Internal-Colored")) { hideFlags = HideFlags.HideAndDontSave };
            maskMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            maskMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            maskMat.SetInt("_Cull", (int)UnityEngine.Rendering.CullMode.Off);
            maskMat.SetInt("_ZWrite", 0);
            maskMat.SetInt("_ZTest", (int)UnityEngine.Rendering.CompareFunction.Always);
        }

        // Frustum descentrado para un ojo desplazado (eyeX, eyeY) y a eyeDist del plano z = 0, que hace caer el rectángulo
        // que la cámara plana ve en z = planeZ justo en los bordes de la imagen. Todo en unidades del juego.
        // Igual que RenderTests.EyeProjection de OriVR, pero con near/far de cada cámara: BlurCamera empieza donde
        // termina la principal, y los dos tienen que proyectar x/y igual para que el blit en pantalla case.
        static Matrix4x4 EyeProjection(float n, float f, float halfH0, float aspect, float dist, float eyeX, float eyeY, float eyeDist, float planeZ)
        {
            float grow = (dist + planeZ) / dist;
            float halfH = halfH0 * grow;
            float halfW = halfH * aspect;
            float scale = n / (eyeDist + planeZ);
            float l = (-halfW - eyeX) * scale, r = (halfW - eyeX) * scale;
            float b = (-halfH - eyeY) * scale, t = (halfH - eyeY) * scale;
            var m = Matrix4x4.zero;
            m[0, 0] = 2f * n / (r - l);
            m[0, 2] = (r + l) / (r - l);
            m[1, 1] = 2f * n / (t - b);
            m[1, 2] = (t + b) / (t - b);
            m[2, 2] = -(f + n) / (f - n);
            m[2, 3] = -2f * f * n / (f - n);
            m[3, 2] = -1f;
            return m;
        }
    }
}
