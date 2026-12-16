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
        // Fase 10 (Steam Frame sin PC, donde manda la CPU): el fondo difuminado (BlurCamera) y la oscuridad (Darkness Camera)
        // se dibujan una sola vez, desde el punto medio entre los ojos y un poco más anchos, y a cada ojo se le pega desplazado
        // lo que le toca por su paralaje a una profundidad representativa (la del fondo lejano, o la del plano jugable para la
        // oscuridad). Ahorra dos renders de cámara por frame; el fondo pierde el relieve interno (queda como una lámina a su
        // profundidad), que difuminado apenas se nota. En 2D (F6) los dos ojos son iguales: se dibuja uno y se copia.
        public static bool ShareFarLayers;
        // Fase 10: HUD compartido. En partida (sin menús, inventario ni mapa) HudCamera dibuja una sola vez por frame, sin
        // mover nada, en una textura transparente, y el nativo la pega sobre cada ojo desplazada a la profundidad del HUD.
        // En el Frame el HUD por ojo costaba 5-9 ms por frame (dos dibujos y mover y devolver sus piezas en cada ojo).
        // Todo el HUD queda a una profundidad (sin capas ni relieve) y el monitor, si copia el casco, lo enseña sin HUD.
        public static bool SharedHud;
        public static bool SharedHudUsed;
        public static float SharedHudOffL, SharedHudOffR;  // desplazamiento en u del stage, ojo izquierdo y derecho
        public static System.IntPtr SharedHudTex;
        static RenderTexture sharedHudRt;
        const float ShareWiden = 1.12f;  // margen para poder desplazar la imagen compartida sin que falten bordes
        static readonly Dictionary<Camera, RenderTexture> sharedRt = new Dictionary<Camera, RenderTexture>();
        public static int SharedRenders, CopiedEyes;  // para el registro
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
        // Ideas 6: perspectiva. Los ojos se acercan al plano jugable Perspective veces sin cambiar el encuadre (el campo de
        // visión se abre): lo cercano gana tamaño y separación y el fondo se aleja, como al acercar la cámara y abrir el
        // objetivo. 1 = como ahora (Zoom aleja los ojos); con Zoom 1,3 y Perspective 1,3 los ojos quedan donde la cámara del
        // juego. Nunca más cerca que el 78 % de la distancia del juego (el corte near queda a más de 1 unidad del ojo).
        public static float Perspective = 1f;
        // Convergencia automática: con la profundidad automática, además de la separación coloca el plano de la pantalla para
        // que lo más cercano de la sala se vea a NearTarget metros y el fondo más lejano al 90 % del límite (el par de
        // ecuaciones de abajo). StageDistance: distancia de la pantalla a los ojos, en metros (la pone XrRig).
        public static bool AutoConvergence;
        public static float NearTarget = 1f, StageDistance = 2.5f;
        static float autoPlane = float.NaN;
        public static float EffectivePlaneZ;
        // Profundidad de lo cercano (curva en la GPU, ver DepthCurve): separación extra para lo que está delante del plano
        // jugable; 0 apagada, 1 dobla la de lo más cercano. Crece de 0 en el plano jugable al máximo a ¼ de la distancia.
        public static float NearBoost;
        // Sombra de profundidad (ver ShadowDraw en el nativo): fuerza (0 apagada), desplazamiento hacia abajo y al lado en
        // unidades del juego y a qué distancia detrás de lo que la proyecta parece estar.
        public static float Shadow, ShadowOffset = 0.15f, ShadowGap = 2f;
        // Ideas 2 (última lluvia): la sombra va hacia el lado contrario de la luz de la imagen (zona más brillante que la
        // media, ver UpdateLight en el nativo) en vez de siempre abajo a la derecha. ShadowFollow 0 = siempre la fija.
        public static float ShadowFollow = 1f;
        static readonly Vector2 ShadowDefault = new Vector2(0.6f, -1f);
        static Vector2 shadowDir = ShadowDefault;
        static float lightX, lightY, lightS, lightT;
        static bool lightAsked;

        static void UpdateShadowDir()
        {
            bool want = Shadow > 0.01f && ShadowFollow > 0.01f && NativeBridge.Light != null;
            if (want != lightAsked && NativeBridge.SetLightWanted != null) { NativeBridge.SetLightWanted(want ? 1 : 0); lightAsked = want; }
            var target = ShadowDefault;
            lightT = 0f;
            if (want)
            {
                NativeBridge.Light(out lightX, out lightY, out lightS);
                // Solo de lado: la sombra siempre cae hacia abajo (hacia arriba quedaba rara, y la medida vertical se
                // confunde con suelos claros). Cuánto se fía: la luz tiene que estar descentrada y destacar sobre la media.
                lightT = ShadowFollow * Mathf.SmoothStep(0f, 1f, (Mathf.Abs(lightX) * lightS - 0.01f) / 0.04f);
                float side = lightX > 0f ? -1f : 1f;
                target = new Vector2(Mathf.Lerp(ShadowDefault.x, side * 0.8f, lightT), ShadowDefault.y);
            }
            // Despacio (constante de 2,5 s): la luz de una sala cambia poco y los destellos no deben mover la sombra.
            shadowDir = Vector2.Lerp(shadowDir, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime / 2.5f));
        }

        public static string ShadowStatus() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "Sombra de profundidad: {0:0%}; luz de la imagen hacia ({1:F2}, {2:F2}) destaca {3:F2}, se sigue al {4:0%}; sombra hacia ({5:F2}, {6:F2})",
            Shadow, lightX, lightY, lightS, lightT, shadowDir.x, shadowDir.y);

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
        // Asomarse: el head tracking crece cuanto más te inclinas hacia la pantalla (hasta 1 + 2·Lean veces).
        public static float Lean;

        // true mientras se renderizan los ojos (para parches y diagnóstico).
        public static bool InEyeRender;

        // Tiempo de CPU acumulado (ms) en las cámaras del mundo y en el HUD; XrRig los lee y los pone a cero.
        public static float WorldMs, HudMs;
        public static float CostWorld, CostHud;  // lo mismo para CostTest, que los vacía a su ritmo
        public static bool SkipHud;              // CostTest: sin HUD, para medir cuánto cuesta

        // Geometría del último frame, para el informe de profundidad de F11.
        static readonly float[] lastEyeX = new float[2], lastEyeDist = new float[2];
        static float lastHalfW, lastPlaneZ, lastUpm, lastIpd, lastCut = 19f;
        static int lastWidth;
        static float lastStageWidth;
        static bool lastFlat;
        // Para SceneV y SceneViewport: distancia de los ojos y del encuadre al plano jugable, media altura de la ventana en el
        // plano jugable, proporción, centro de la cámara del juego y si la curva de lo cercano se aplicó en el último ojo.
        static float lastDist = 1f, lastFrameDist = 1f, lastHalfH = 1f, lastAspect = 1f;
        static Vector2 lastCamXY;
        static bool lastCurveOn;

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
                "ojos separados {0:F3} m (real), en el juego {1:F2} uds (x {2:F2} / {3:F2}), {4:F2} uds/m, separación usada {5:F2}, cabeza {6:F2} uds/m, ojos a {7:F1} uds del plano jugable, pantalla en z={8:F1}, fondo x{9:F2}:",
                lastIpd, lastEyeX[1] - lastEyeX[0], lastEyeX[0], lastEyeX[1], lastUpm, EffectiveSeparation, HeadScale < 0 ? lastUpm : HeadScale,
                (lastEyeDist[0] + lastEyeDist[1]) * 0.5f, lastPlaneZ, BackgroundDepth);
            foreach (float z in new[] { -10f, 0f, 10f, 30f, 60f, 150f })
            {
                // Detrás del corte con BlurCamera la separación va multiplicada por la profundidad del fondo.
                float k = z > lastCut ? BackgroundDepth : 1f;
                float px0 = PlaneX(0, z), px1 = PlaneX(1, z);
                float dPx = (px1 - px0) * k / (2f * lastHalfW) * lastWidth;
                float dM = (px1 - px0) * k / (2f * lastHalfW) * stageWidth;
                // Profundidad aparente: con separación d en el stage y ojos a p, el punto se ve a D·p/(p−d) de los ojos.
                string seen = lastIpd - dM > 0.0005f ? (stageDistance * lastIpd / (lastIpd - dM)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + " m" : "infinito";
                sb.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " z={0:+0;-0;0}: {1:F1} px, se ve a {2};", z, dPx, seen);
            }
            return sb.ToString();
        }

        // Profundidad con la que se ve un punto del mundo a la altura z (z = 0 el plano jugable), en la escala de HudLayers:
        // separación cruzada en la pantalla / IPD (0 sobre la pantalla, 1 a medio camino hacia ti). La misma cuenta que la
        // GPU: proyección de cada ojo, fondo de BlurCamera con su separación y la curva de lo cercano (la separación de lo
        // que está delante del plano jugable se multiplica por 1 + NearBoost · smoothstep(−z / ramp)).
        public static bool SceneDepthReady => lastWidth != 0 && lastIpd > 0.001f && lastHalfW > 0f && lastStageWidth > 0.01f && !lastFlat;
        public static float SceneV(float z)
        {
            if (!SceneDepthReady) return 0f;
            z = Mathf.Max(z, -0.95f * lastDist);
            float v = (PlaneX(0, z) - PlaneX(1, z)) / (2f * lastHalfW) * lastStageWidth / lastIpd;
            if (z > lastCut) v *= BackgroundDepth;
            if (lastCurveOn && z < 0f) v *= 1f + NearBoost * Mathf.SmoothStep(0f, 1f, -z / (0.25f * lastFrameDist));
            return v;
        }

        // Dónde cae en la imagen (0..1, como un viewport) un punto del mundo visto desde el centro de los ojos: la ventana al
        // mundo es la del juego en el plano jugable, pero con la perspectiva los ojos están más cerca y lo de delante se ve
        // más grande y más apartado del centro que en la cámara del juego.
        public static Vector2 SceneViewport(Vector3 p)
        {
            float k = lastDist / Mathf.Max(0.05f, lastDist + p.z);
            return new Vector2(0.5f + (p.x - lastCamXY.x) * k / (2f * lastHalfH * lastAspect), 0.5f + (p.y - lastCamXY.y) * k / (2f * lastHalfH));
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

            float camDist = -main.transform.position.z;  // distancia real de las cámaras del juego al plano jugable (z = 0)
            if (camDist < 1f) camDist = 38.1f;
            float frameDist = camDist * Mathf.Max(1f, Zoom);  // la del encuadre: la ventana al mundo es la de un ojo a esta distancia
            // La de los ojos: igual que la del encuadre, o más cerca con la perspectiva (el encuadre del plano jugable no cambia).
            float dist = Mathf.Max(frameDist / Mathf.Max(1f, Perspective), camDist * 0.78f);
            float aspect = rt0.width / (float)rt0.height;
            float halfH = frameDist * Mathf.Tan(main.fieldOfView * 0.5f * Mathf.Deg2Rad);  // media altura en el plano jugable
            float unitsPerMetre = 2f * halfH * aspect / Mathf.Max(0.1f, stageWidth);
            float planeZ = PopOut * frameDist;
            float bgK = Mathf.Max(0.2f, BackgroundDepth);
            // Convergencia automática (ver arriba). Separación en la pantalla, en IPD, de un punto en z por unidad de separación:
            // g(z) = D·(z − P) / ((D + z)·(D + P)). Con lo más cercano zn a NearTarget (g·sep = 1 − S/Dn) y el fondo F al 90 %
            // (g·sep·bgK = 0,9), el cociente da P sin depender de sep: (zn − P)/(F − P) = r ⇒ P = (zn − r·F)/(1 − r).
            if (AutoDepth && AutoConvergence && !Flat && Far > 5f)
            {
                float zn = Mathf.Max(Mathf.Min(Near, -10f), -(camDist - main.nearClipPlane) + 0.5f);
                float c = 1f - Mathf.Max(0.5f, StageDistance) / Mathf.Max(0.3f, NearTarget);
                float r = c * bgK * (dist + zn) / (0.9f * (dist + Far));
                float wantP = r < 0.95f ? Mathf.Clamp((zn - r * Far) / (1f - r), -0.3f * frameDist, 1.5f * frameDist) : planeZ;
                autoPlane = float.IsNaN(autoPlane) ? wantP : Mathf.MoveTowards(autoPlane, wantP, Time.unscaledDeltaTime * 0.5f * frameDist);
                planeZ = autoPlane;
            }
            else autoPlane = float.NaN;
            EffectivePlaneZ = planeZ;
            // Separación del fondo más lejano en la pantalla, en IPD, por unidad de separación (exacta; antes se usaba
            // (F − P)/(D + F), que deja fuera el factor D/(D + P) y quedaba lejos del 90 % que dice la opción).
            float gFar = dist * (Far - planeZ) / ((dist + Far) * (dist + planeZ));
            // Empujón: sube rápido (30 ms) y baja en ~0,2 s. Acerca los ojos al plano jugable, como si te inclinaras de golpe
            // hacia la pantalla: la escena crece y sale hacia ti. (Primera versión: solo se movía el plano de la pantalla; eso
            // cambia la convergencia pero no el tamaño, y en el casco no se notaba.)
            float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            punchTarget *= Mathf.Exp(-dt / 0.22f);
            punchShown = Mathf.Lerp(punchShown, punchTarget, 1f - Mathf.Exp(-dt / 0.03f));
            float punchUnits = punchShown * Punch * 0.15f * dist;
            maxPlaneShift = Mathf.Max(maxPlaneShift, punchUnits);
            maxPunch = Mathf.Max(maxPunch, punchShown * Punch);
            UpdateVignette(main.transform.position, 2f * halfH * aspect / Mathf.Max(1f, Zoom), dt);  // ancho de la vista del juego
            float sep = Separation;
            // Automática: la separación que deja el fondo más lejano de esta sala al 90 % del límite (con la profundidad del
            // fondo aplicada), entre 0,3 y 2,5, y con un paso suave de una sala a otra.
            if (AutoDepth && gFar > 0.01f)
            {
                float want = Mathf.Clamp(0.9f / (gFar * bgK), 0.3f, 2.5f);
                autoSep = autoSep < 0f ? want : Mathf.MoveTowards(autoSep, want, Time.unscaledDeltaTime * 1.5f);
                sep = autoSep;
            }
            else autoSep = -1f;
            // El fondo lejano lo dibuja BlurCamera con la separación × BackgroundDepth: el límite tiene que contar con ella
            // (antes no lo hacía: con el fondo por encima de 1 dejaba divergir y por debajo recortaba de más).
            if (LimitDivergence && gFar > 0.01f) sep = Mathf.Min(sep, 0.95f / (gFar * bgK));
            EffectiveSeparation = sep;

            lastHalfW = halfH * (dist + planeZ) / dist * aspect;
            lastPlaneZ = planeZ;
            lastCut = main.transform.position.z + main.farClipPlane;
            lastUpm = unitsPerMetre;
            lastIpd = (eyeLocal1 - eyeLocal0).magnitude;
            lastWidth = rt0.width;
            lastStageWidth = stageWidth;
            lastFlat = (MonoCinematics && gc.IsInCinematic) || Flat;
            lastDist = dist;
            lastFrameDist = frameDist;
            lastHalfH = halfH;
            lastAspect = aspect;
            lastCamXY = main.transform.position;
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
            bool share = ShareFarLayers && !frozen && !lastFlat && sep > 0.001f;
            var midEye = (eyeLocal0 + eyeLocal1) * 0.5f - headLocal;
            var cLocal = midEye * (sep * unitsPerMetre) + headUnits;
            var cBg = midEye * (sep * BackgroundDepth * unitsPerMetre) + headUnits;
            float halfWPlane = halfH * (dist + planeZ) / dist * aspect;  // media anchura de la pantalla en unidades del juego
            SharedHudUsed = false;
            bool shareHud = SharedHud && !SkipHud && !frozen && !lastFlat && hud != null && hud.isActiveAndEnabled
                && NativeBridge.HudShareReady && NativeBridge.ActiveLayer != null && NativeBridge.ActiveLayer() == 1
                && !QuickMapState.Open && !(Plugin.Rig != null && Plugin.Rig.Menu != null && Plugin.Rig.Menu.IsOpen)
                && MenuUI.InGameplay();
            try
            {
                if (shareHud)
                {
                    RenderSharedHud(hud, rt0, stageWidth, hudIpd);
                    float ms = Lap(); HudMs += ms; CostHud += ms;
                }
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

                    bool curve = NearBoost > 0.01f && DepthCurve.Ready && !lastFlat && !frozen && sep > 0.001f;
                    bool shadow = Shadow > 0.01f && DepthCurve.ShadowReady && !lastFlat && !frozen;
                    lastCurveOn = curve;
                    if (i == 0) UpdateShadowDir();
                    foreach (var cam in worldCams)
                    {
                        if (!cam.isActiveAndEnabled && !(frozen && cam == frozenCam && cam.gameObject.activeInHierarchy)) continue;
                        if (share && cam != main && cam.targetTexture != null)
                        {
                            bool isBlur = cam.name.IndexOf("Blur", System.StringComparison.OrdinalIgnoreCase) >= 0;
                            bool isDark = cam.name.IndexOf("Darkness", System.StringComparison.OrdinalIgnoreCase) >= 0;
                            if (isBlur || isDark)
                            {
                                double tS = PerfProbe.Start();
                                try
                                {
                                    var c = isBlur ? cBg : cLocal;
                                    if (!sharedRt.TryGetValue(cam, out var tex) || tex == null)
                                    {
                                        tex = RenderCentered(cam, c.x, c.y, c.z, camDist, dist, halfH, aspect, planeZ);
                                        sharedRt[cam] = tex;
                                        SharedRenders++;
                                    }
                                    // Paralaje de este ojo respecto al centro a la profundidad z (respecto al plano jugable).
                                    float Fac(float z) => 1f - (eyeDist + planeZ) / Mathf.Max(0.01f, eyeDist + z);
                                    float cut = lastCut, far = Mathf.Max(Far, cut + 1f);
                                    float fac = isBlur ? 0.5f * (Fac(cut) + Fac(far)) : Fac(0f);
                                    float ex = isBlur ? bgLocal.x : x;
                                    float sUv = (ex - c.x) * fac / (2f * halfWPlane);
                                    float inv = 1f / ShareWiden;
                                    Graphics.Blit(tex, cam.targetTexture, new Vector2(inv, inv),
                                        new Vector2(0.5f - 0.5f * inv - sUv * inv, 0.5f - 0.5f * inv));
                                }
                                finally { PerfProbe.Eye(cam.name, tS); }
                                continue;
                            }
                        }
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
                        bool camShadow = shadow && cam == main;
                        bool camCurve = curve || camShadow;
                        if (camCurve)
                        {
                            if (curve)
                            {
                                // Lo cercano se desplaza hacia los lados: se descarta con una vista un 11 % más ancha para que no
                                // desaparezca nada en los bordes.
                                var wide = eyeProj;
                                wide.m00 *= 0.9f;
                                wide.m02 *= 0.9f;
                                cam.cullingMatrix = wide * eyeView;
                            }
                            var e = (eye - headLocal) * (sep * (bg ? BackgroundDepth : 1f) * unitsPerMetre);
                            float hc = halfH * (dist + planeZ) / dist;  // media altura de la ventana en el plano de la pantalla
                            // Solo en horizontal: al dibujar en una RT Unity invierte la y de la proyección en D3D11, y un signo
                            // equivocado daría separación vertical (muy incómoda); con la cabeza recta la vertical es 0 de todos modos.
                            float ax = e.x / (hc * aspect);
                            if (camShadow)
                            {
                                // Hacia el lado contrario de la luz (o abajo a la derecha) en el mundo; la matriz de la GPU ya
                                // lleva la y invertida de la RT.
                                var gp = GL.GetGPUProjectionMatrix(eyeProj, true);
                                DepthCurve.Begin(ax, 0f, eyeDist + planeZ, eyeDist, 0.25f * frameDist, curve ? NearBoost : 0f,
                                    Shadow, ShadowOffset * shadowDir.x * gp.m00, ShadowOffset * shadowDir.y * gp.m11, ShadowGap, eyeDist + 0.3f, 1.5f);
                            }
                            else DepthCurve.Begin(ax, 0f, eyeDist + planeZ, eyeDist, 0.25f * frameDist, NearBoost);
                        }
                        double tCam = PerfProbe.Start();
                        try
                        {
                            if (cam == main)
                            {
                                var savedTarget = cam.targetTexture;
                                cam.targetTexture = rt;
                                cam.Render();
                                cam.targetTexture = savedTarget;
                            }
                            else
                            {
                                cam.Render();  // a su propia RT, que la principal pega a continuación
                            }
                        }
                        finally { if (camCurve) DepthCurve.End(); PerfProbe.Eye(cam.name, tCam); }
                        cam.ResetCullingMatrix();
                        cam.ResetWorldToCameraMatrix();
                        cam.ResetProjectionMatrix();
                        cam.nearClipPlane = savedNear;
                        cam.farClipPlane = savedFar;
                    }

                    double tWin = PerfProbe.Start();
                    if (FloatingWindow > 0f && !lastFlat) DrawFloatingWindow(rt, i);
                    if (vignetteShown > 0.005f) DrawVignette(rt, vignetteShown);
                    PerfProbe.Part("ventana y viñeta", tWin);
                    { float ms = Lap(); WorldMs += ms; CostWorld += ms; }
                    NativeBridge.Mark(2 + 2 * i);  // GPU: fin del mundo de este ojo

                    if (hud != null && hud.isActiveAndEnabled && !SkipHud && !SharedHudUsed)
                    {
                        // Profundidad del plano jugable (z = 0) en la escala de HudLayers: separación cruzada / IPD.
                        HudLayers.PlayPlane = hudIpd > 0.001f && lastEyeX[1] != lastEyeX[0]
                            ? (PlaneX(0, 0f) - PlaneX(1, 0f)) / (2f * lastHalfW) * stageWidth / hudIpd : 0f;
                        // El HUD y la UI se dibujan al tamaño de la pantalla, el mismo que usa el juego para el monitor.
                        // Si HudCamera cambia de tamaño de imagen, los canvas se reconstruyen enteros dos veces por frame
                        // (muy caro en el menú de título). Se dibuja sobre una copia del ojo a ese tamaño y se devuelve.
                        double tPart = PerfProbe.Start();
                        var big = RenderTexture.GetTemporary(Screen.width, Screen.height, 24, rt.format);
                        Graphics.Blit(rt, big);
                        RenderTexture frozenTex = frozen ? FrozenView.Apply(frozenPlane, rt, frozenBlur) : null;
                        PerfProbe.Part("HUD copia", tPart);
                        var savedTarget = hud.targetTexture;
                        hud.targetTexture = big;
                        // Relieve dentro del HUD y el inventario (curva de profundidad en modo ortográfico). La misma escala
                        // que HudLayers: separación = IPD · v; cada unidad de profundidad delante de la referencia suma
                        // 0,05 · Relief · FocusGain a v (hasta FocusRange unidades; a más del doble, nada: los demás grupos no cambian).
                        bool relief = HudLayers.Relief > 0.01f && DepthCurve.OrthoReady && !lastFlat && hudIpd > 0.001f && stageWidth > 0.01f;
                        HudLayers.ReliefOn = relief;  // con él, HudLayers lleva los textos a la profundidad de referencia, donde no los mueve
                        tPart = PerfProbe.Start();
                        MapRelief.Render(hud, i, lastFlat ? 0f : hudIpd, stageWidth);  // el mapa va en una textura que HudCamera enseña
                        PerfProbe.Part("HUD mapa", tPart);
                        tPart = PerfProbe.Start();
                        HudLayers.Shift(hud, i, hudIpd, stageWidth);
                        PerfProbe.Part("HUD capas", tPart);
                        tPart = PerfProbe.Start();
                        if (relief)
                        {
                            var gpu = GL.GetGPUProjectionMatrix(hud.projectionMatrix, true);
                            float m22 = Mathf.Abs(gpu.m22) > 1e-9f ? gpu.m22 : 1e-9f;
                            float k = (i == 0 ? 1f : -1f) * hudIpd / stageWidth * 0.05f * HudLayers.Relief * HudLayers.FocusGain;
                            DepthCurve.BeginOrtho(k, HudLayers.FocusDepth, HudLayers.FocusRange, -1f / m22, gpu.m23 / m22, 1.6f);
                        }
                        try { hud.Render(); }
                        finally
                        {
                            PerfProbe.Part("HUD dibujo", tPart); tPart = PerfProbe.Start(); HudLayers.Restore(); if (relief) DepthCurve.End();
                        }
                        hud.targetTexture = savedTarget;
                        if (frozen) FrozenView.Restore(frozenPlane, frozenTex);
                        Graphics.Blit(big, rt);
                        RenderTexture.ReleaseTemporary(big);
                        PerfProbe.Part("HUD restaurar y devolver", tPart);
                    }
                    { float ms = Lap(); HudMs += ms; CostHud += ms; }
                    NativeBridge.Mark(3 + 2 * i);  // GPU: fin del HUD de este ojo
                    // En 2D los dos ojos salen iguales (sin separación, sin cabeza, HUD sin profundidad): se copia el primero.
                    if (i == 0 && Flat && !frozen)
                    {
                        Graphics.Blit(rt0, rt1);
                        lastEyeX[1] = lastEyeX[0];
                        lastEyeDist[1] = lastEyeDist[0];
                        CopiedEyes++;
                        NativeBridge.Mark(4);
                        NativeBridge.Mark(5);
                        break;
                    }
                }
            }
            finally
            {
                InEyeRender = false;
                foreach (var tex in sharedRt.Values) if (tex != null) RenderTexture.ReleaseTemporary(tex);
                sharedRt.Clear();
            }
            return true;
        }

        // Fase 10: el HUD una sola vez, sobre negro transparente (el nativo lo mezcla con alfa premultiplicado). HudLayers sin
        // separación: solo el tamaño y la posición del HUD y de los diálogos (ojo 1: así no recalcula el relieve).
        static void RenderSharedHud(Camera hud, RenderTexture like, float stageWidth, float ipd)
        {
            double t = PerfProbe.Start();
            int w = Mathf.Max(16, Screen.width), h = Mathf.Max(16, Screen.height);
            if (sharedHudRt == null || !sharedHudRt.IsCreated() || sharedHudRt.width != w || sharedHudRt.height != h
                || sharedHudRt.format != like.format || sharedHudRt.sRGB != like.sRGB)
            {
                if (sharedHudRt != null) { sharedHudRt.Release(); Object.Destroy(sharedHudRt); }
                var d = like.descriptor;
                d.width = w; d.height = h; d.msaaSamples = 1; d.depthBufferBits = 24; d.useMipMap = false; d.autoGenerateMips = false;
                sharedHudRt = new RenderTexture(d) { name = "SilksongVR shared HUD", hideFlags = HideFlags.HideAndDontSave };
                sharedHudRt.Create();
                SharedHudTex = sharedHudRt.GetNativeTexturePtr();
                Plugin.Log.LogInfo("HUD compartido: textura " + w + "x" + h + " " + like.format + (like.sRGB ? " sRGB" : ""));
            }
            var old = RenderTexture.active;
            RenderTexture.active = sharedHudRt;
            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
            RenderTexture.active = old;
            HudLayers.PlayPlane = 0f;
            HudLayers.ReliefOn = false;
            HudLayers.Shift(hud, 1, 0f, stageWidth);
            var saved = hud.targetTexture;
            hud.targetTexture = sharedHudRt;
            try { hud.Render(); }
            finally { hud.targetTexture = saved; HudLayers.Restore(); }
            float off = ipd * Mathf.Max(-0.95f, HudLayers.Hud) * 0.5f / Mathf.Max(0.1f, stageWidth);
            SharedHudOffL = off;
            SharedHudOffR = -off;
            SharedHudUsed = true;
            PerfProbe.Part("HUD compartido", t);
        }

        // Fase 10: dibuja una cámara del mundo una vez, desde el punto medio entre los ojos (cx, cy, cz en unidades del juego,
        // como los de cada ojo) y un ShareWiden más ancha, en una RT temporal del mismo tamaño que la suya.
        static RenderTexture RenderCentered(Camera cam, float cx, float cy, float cz, float camDist, float dist, float halfH, float aspect, float planeZ)
        {
            var target = cam.targetTexture;
            var tex = RenderTexture.GetTemporary(target.descriptor);
            float eyeDist = Mathf.Max(dist - cz, dist * 0.25f);
            float dz = eyeDist - camDist;
            var view = cam.worldToCameraMatrix;
            float savedNear = cam.nearClipPlane, savedFar = cam.farClipPlane;
            float n = Mathf.Max(savedNear + dz, 0.05f);
            float f = Mathf.Max(savedFar + dz, n + 0.01f);
            cam.nearClipPlane = n;
            cam.farClipPlane = f;
            var eyeView = Matrix4x4.TRS(new Vector3(-cx, -cy, -dz), Quaternion.identity, Vector3.one) * view;
            var proj = EyeProjection(n, f, halfH, aspect, dist, cx, cy, eyeDist, planeZ);
            // Más ancha y más alta por igual: x e y de recorte entre ShareWiden (filas 0 y 1 de la matriz).
            float inv = 1f / ShareWiden;
            proj.m00 *= inv; proj.m01 *= inv; proj.m02 *= inv; proj.m03 *= inv;
            proj.m10 *= inv; proj.m11 *= inv; proj.m12 *= inv; proj.m13 *= inv;
            cam.worldToCameraMatrix = eyeView;
            cam.projectionMatrix = proj;
            cam.cullingMatrix = proj * eyeView;
            cam.targetTexture = tex;
            try { cam.Render(); }
            finally
            {
                cam.targetTexture = target;
                cam.ResetCullingMatrix();
                cam.ResetWorldToCameraMatrix();
                cam.ResetProjectionMatrix();
                cam.nearClipPlane = savedNear;
                cam.farClipPlane = savedFar;
            }
            return tex;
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
