using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace SilksongVR
{
    // Herramientas de investigación (Fase 3):
    //  - Volcado F12: cámaras, canvas, sorting layers, distribución de Z de los renderers, tiempo y gráficos, a un
    //    archivo en SilksongVR_Debug/ (junto al ejecutable del juego).
    //  - HUD de depuración F10: FPS, escena, cámara principal, timeScale.
    //  - Prueba de paralaje: desplaza la cámara principal en X solo al renderizar (el juego no lo nota), para ver si
    //    el fondo y el primer plano se mueven de forma distinta, que es lo que el estéreo real necesita.
    internal class Diagnostics : MonoBehaviour
    {
        public BoolSetting ShowHud;
        public FloatSetting ParallaxTest;
        public BoolSetting ParallaxWobble;
        // Con VR activa, el HUD F10 se dibuja también aquí (tamaño de pantalla, fondo transparente) para llevarlo al casco.
        public RenderTexture VrTarget { get; private set; }
        public int VrTargetFrame { get; private set; } = -1;

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        float fps, fpsTimer;
        int fpsFrames;
        GUIStyle hudStyle;
        Camera shiftedCam;
        Transform rigRoot;
        Vector3 shiftedFrom;

        void OnEnable() { Camera.onPreCull += PreCull; Camera.onPostRender += PostRender; }
        void OnDisable() { Camera.onPreCull -= PreCull; Camera.onPostRender -= PostRender; }

        void Update()
        {
            fpsFrames++;
            fpsTimer += Time.unscaledDeltaTime;
            if (fpsTimer >= 0.5f) { fps = fpsFrames / fpsTimer; fpsFrames = 0; fpsTimer = 0f; }
            if (InputBridge.KeyDown(KeyCode.F12)) Dump();
            if (InputBridge.KeyDown(KeyCode.F10) && ShowHud != null) ShowHud.Value = !ShowHud.Value;
        }

        // ---------------------------------------------------------------- prueba de paralaje

        float CurrentParallaxOffset()
        {
            if (ParallaxTest == null || Mathf.Approximately(ParallaxTest.Value, 0f)) return 0f;
            // Con "Alternar" el desplazamiento cambia de lado cada medio segundo: así se ve claramente qué capas se mueven.
            if (ParallaxWobble != null && ParallaxWobble.Value)
                return ((int)(Time.unscaledTime * 2f) % 2 == 0) ? ParallaxTest.Value : -ParallaxTest.Value;
            return ParallaxTest.Value;
        }

        // Silksong dibuja el mundo con varias cámaras que cuelgan de tk2dCamera y se renderizan en este orden:
        // Darkness Camera (40), BlurCamera (45, todo lo que está a más de 57 unidades: el fondo, a una textura
        // que luego se pega en BlurPlane) y tk2dCamera (50, el plano jugable y el primer plano). Para que el fondo
        // también se desplace, se mueve tk2dCamera (y con ella sus hijas) durante el render de cada una de ellas.
        static bool IsRigCamera(Camera cam, Camera main)
            => main != null && (cam == main || cam.transform.IsChildOf(main.transform));

        void PreCull(Camera cam)
        {
            float off = CurrentParallaxOffset();
            if (off == 0f || shiftedCam != null) return;
            var main = MainGameCamera();
            if (!IsRigCamera(cam, main)) return;
            shiftedCam = cam;
            rigRoot = main.transform;
            shiftedFrom = rigRoot.position;
            rigRoot.position = shiftedFrom + rigRoot.right * off;
        }

        void PostRender(Camera cam)
        {
            if (cam != shiftedCam || shiftedCam == null) return;
            if (rigRoot != null) rigRoot.position = shiftedFrom;
            shiftedCam = null;
            rigRoot = null;
        }

        static Camera MainGameCamera()
        {
            try
            {
                var gc = GameCameras.SilentInstance;
                if (gc != null && gc.mainCamera != null) return gc.mainCamera;
            }
            catch (Exception) { }
            return Camera.main;
        }

        // ---------------------------------------------------------------- HUD F10

        void OnGUI()
        {
            if (ShowHud == null || !ShowHud.Value) return;
            if (hudStyle == null)
                hudStyle = new GUIStyle { fontSize = 16, normal = { textColor = Color.white, background = SolidTex(new Color(0, 0, 0, 0.6f)) }, padding = new RectOffset(8, 8, 6, 6) };
            var cam = MainGameCamera();
            var sb = new StringBuilder();
            sb.AppendFormat(Inv, "SilksongVR  FPS {0:F0}  vSync {1}  target {2}\n", fps, QualitySettings.vSyncCount, Application.targetFrameRate);
            sb.AppendFormat(Inv, "Escena: {0}  timeScale {1:F2}  fixedDt {2:F4}\n", SceneManager.GetActiveScene().name, Time.timeScale, Time.fixedDeltaTime);
            if (cam != null)
                sb.AppendFormat(Inv, "Cámara: {0}  {1}  fov {2:F1}  pos ({3:F2}, {4:F2}, {5:F2})\n", cam.name, cam.orthographic ? "orto " + cam.orthographicSize.ToString("F2", Inv) : "persp",
                    cam.fieldOfView, cam.transform.position.x, cam.transform.position.y, cam.transform.position.z);
            float off = CurrentParallaxOffset();
            if (off != 0f) sb.AppendFormat(Inv, "Prueba de paralaje: {0:+0.00;-0.00} unidades\n", off);
            var rig = Plugin.Rig;
            bool vr = rig != null && rig.Active;
            if (vr) sb.AppendFormat("VR: {0}\nRendimiento: {1}\n", rig.Status, rig.PerfText);
            if (vr) sb.Append(HudLayers.TextStatus()).Append('\n').Append(EyeRenderer.ComfortStatus()).Append('\n').Append(EyeRenderer.ForegroundStatus()).Append('\n');
            sb.Append("F10 ocultar   F12 volcado");
            var content = new GUIContent(sb.ToString());
            var size = hudStyle.CalcSize(content);
            var rect = new Rect(10, 10, size.x, size.y);
            if (vr && Event.current.type == EventType.Repaint)
            {
                if (VrTarget == null || VrTarget.width != Screen.width || VrTarget.height != Screen.height)
                {
                    if (VrTarget != null) { VrTarget.Release(); Destroy(VrTarget); }
                    VrTarget = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32)
                        { name = "SilksongVR debug HUD", hideFlags = HideFlags.HideAndDontSave };
                    VrTarget.Create();
                }
                var prev = RenderTexture.active;
                RenderTexture.active = VrTarget;
                GL.Clear(false, true, new Color(0f, 0f, 0f, 0f));
                // En el casco, un poco más hacia dentro: las esquinas del stage quedan fuera de la vista al mirar al centro.
                float s = Screen.height / 1080f * 1.3f;
                var old = GUI.matrix;
                GUI.matrix = Matrix4x4.TRS(new Vector3(Screen.width * 0.06f, Screen.height * 0.08f, 0f), Quaternion.identity, new Vector3(s, s, 1f));
                GUI.Label(new Rect(0, 0, size.x, size.y), content, hudStyle);
                GUI.matrix = old;
                RenderTexture.active = prev;
                VrTargetFrame = Time.frameCount;
            }
            GUI.Label(rect, content, hudStyle);
        }

        static Texture2D SolidTex(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c); t.Apply();
            return t;
        }

        // ---------------------------------------------------------------- volcado F12

        public static void Dump()
        {
            try
            {
                string dir = Path.Combine(Paths.GameRootPath, "SilksongVR_Debug");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, "dump_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", Inv) + ".txt");
                File.WriteAllText(file, BuildDump(), Encoding.UTF8);
                Plugin.Log.LogInfo("Volcado de diagnóstico escrito en " + file);
            }
            catch (Exception e) { Plugin.Log.LogError("Falló el volcado de diagnóstico: " + e); }
        }

        static string V3(Vector3 v) => string.Format(Inv, "({0:F2}, {1:F2}, {2:F2})", v.x, v.y, v.z);

        static string Path0(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }

        static string Layers(int mask)
        {
            var names = new List<string>();
            for (int i = 0; i < 32; i++)
                if ((mask & (1 << i)) != 0) { string n = LayerMask.LayerToName(i); names.Add(string.IsNullOrEmpty(n) ? i.ToString(Inv) : n); }
            return names.Count == 32 ? "Everything" : string.Join(",", names);
        }

        static void Section(StringBuilder sb, string name, Action body)
        {
            sb.AppendLine().AppendLine("=== " + name + " ===");
            try { body(); }
            catch (Exception e) { sb.AppendLine("  (error: " + e.GetType().Name + ": " + e.Message + ")"); }
        }

        static string BuildDump()
        {
            var sb = new StringBuilder();
            sb.AppendLine("SilksongVR " + Plugin.Version + " — volcado de diagnóstico " + DateTime.Now.ToString("u", Inv));

            Section(sb, "Escena y tiempo", () =>
            {
                for (int i = 0; i < SceneManager.sceneCount; i++)
                {
                    var s = SceneManager.GetSceneAt(i);
                    sb.AppendFormat(Inv, "  escena[{0}] {1} cargada={2}{3}\n", i, s.name, s.isLoaded, s == SceneManager.GetActiveScene() ? " (activa)" : "");
                }
                sb.AppendFormat(Inv, "  timeScale={0} fixedDeltaTime={1} maxDeltaTime={2} frame={3} time={4:F1} unscaled={5:F1}\n",
                    Time.timeScale, Time.fixedDeltaTime, Time.maximumDeltaTime, Time.frameCount, Time.time, Time.unscaledTime);
                sb.AppendFormat(Inv, "  vSyncCount={0} targetFrameRate={1}\n", QualitySettings.vSyncCount, Application.targetFrameRate);
                var gm = GameManager.SilentInstance;
                if (gm != null) sb.AppendFormat(Inv, "  GameManager: estado={0} pausado={1}\n", gm.GameState, gm.IsGamePaused());
                var gc = GameCameras.SilentInstance;
                if (gc != null) sb.AppendFormat(Inv, "  GameCameras: enCinematica={0} hudVisible={1}\n", gc.IsInCinematic, gc.IsHudVisible);
            });

            Section(sb, "Gráficos", () =>
            {
                sb.AppendFormat(Inv, "  API={0} ({1})\n  GPU={2} VRAM={3} MB\n", SystemInfo.graphicsDeviceType, SystemInfo.graphicsDeviceVersion,
                    SystemInfo.graphicsDeviceName, SystemInfo.graphicsMemorySize);
                sb.AppendFormat(Inv, "  pantalla={0}x{1} @ {2:F2} Hz  modo={3}  Unity={4}\n", Screen.width, Screen.height,
                    Screen.currentResolution.refreshRateRatio.value, Screen.fullScreenMode, Application.unityVersion);
                sb.AppendFormat(Inv, "  pipeline={0}\n", UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null ? "Built-in" : UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.name);
            });

            Section(sb, "ForceCameraAspect", () =>
            {
                sb.AppendFormat(Inv, "  CurrentMainCamFov={0} CurrentMainCamHeightMult={1} CurrentViewportAspect={2}\n",
                    ForceCameraAspect.CurrentMainCamFov, ForceCameraAspect.CurrentMainCamHeightMult, ForceCameraAspect.CurrentViewportAspect);
            });

            Section(sb, "Cámaras (por depth)", () =>
            {
                foreach (var c in Camera.allCameras.Concat(Resources.FindObjectsOfTypeAll<Camera>().Where(c => !c.isActiveAndEnabled && c.gameObject.scene.IsValid()))
                             .Distinct().OrderBy(c => c.depth))
                {
                    sb.AppendFormat(Inv, "--- {0} depth={1} activa={2}\n", Path0(c.transform), c.depth, c.isActiveAndEnabled);
                    sb.AppendFormat(Inv, "    {0} fov={1:F2} orthoSize={2:F2} near={3} far={4} aspect={5:F3}\n",
                        c.orthographic ? "ORTOGRÁFICA" : "perspectiva", c.fieldOfView, c.orthographicSize, c.nearClipPlane, c.farClipPlane, c.aspect);
                    sb.AppendFormat(Inv, "    pos={0} rot={1} rect={2} pixelRect={3}\n", V3(c.transform.position), V3(c.transform.eulerAngles), c.rect, c.pixelRect);
                    sb.AppendFormat(Inv, "    clear={0} culling={1}\n", c.clearFlags, Layers(c.cullingMask));
                    sb.AppendFormat(Inv, "    targetTexture={0} componentes={1}\n", c.targetTexture == null ? "(pantalla)" : c.targetTexture.name,
                        string.Join(",", c.GetComponents<Component>().Select(x => x == null ? "null" : x.GetType().Name)));
                }
            });

            Section(sb, "Fondo difuminado (BlurCamera / BlurPlane)", () =>
            {
                var main = MainGameCamera();
                foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                             .Where(r => r.name.Contains("BlurPlane")))
                {
                    var t = r.transform;
                    sb.AppendFormat(Inv, "  {0} activo={1} pos={2} escala={3} capa={4} sorting={5}/{6}\n", Path0(t), r.enabled && r.gameObject.activeInHierarchy,
                        V3(t.position), V3(t.lossyScale), LayerMask.LayerToName(r.gameObject.layer), r.sortingLayerName, r.sortingOrder);
                    if (main != null)
                        sb.AppendFormat(Inv, "    relativo a la cámara principal={0} hijoDeLaCámara={1} material={2} textura={3}\n",
                            V3(main.transform.InverseTransformPoint(t.position)), t.IsChildOf(main.transform),
                            r.sharedMaterial == null ? "-" : r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name,
                            r.sharedMaterial == null || r.sharedMaterial.mainTexture == null ? "-" : r.sharedMaterial.mainTexture.name);
                }
                if (main != null)
                    foreach (var c in main.GetComponents<MonoBehaviour>().Where(c => c != null && c.GetType().Name.Contains("Blur")))
                        sb.AppendLine("  componente en la cámara principal: " + c.GetType().FullName + " activo=" + c.enabled);
            });

            Section(sb, "Canvas", () =>
            {
                foreach (var cv in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                             .Where(c => c.isRootCanvas).OrderBy(c => c.sortingOrder))
                {
                    sb.AppendFormat(Inv, "  {0}  modo={1} cámara={2} orden={3} capa={4} planeDist={5}\n", Path0(cv.transform), cv.renderMode,
                        cv.worldCamera == null ? "-" : cv.worldCamera.name, cv.sortingOrder, cv.sortingLayerName, cv.planeDistance);
                }
            });

            // Para revisar dónde se dibujan los textos del juego (diálogos, avisos, títulos de zona, indicaciones): ruta, capa,
            // posición, qué cámaras los dibujan y qué profundidad del mod les toca (HudLayers).
            Section(sb, "Textos, diálogos y avisos", () =>
            {
                var textTypes = new HashSet<string> { "TextMeshPro", "TextMeshProUGUI", "Text", "tk2dTextMesh", "TextMesh" };
                var boxTypes = new HashSet<string> { "DialogueBox", "DialogueYesNoBox", "NpcDialogueTitle", "AreaTitle", "AreaTitleController",
                    "PromptMarker", "InventoryItemButtonPromptDisplay" };
                var cams = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                string CamsFor(GameObject go)
                {
                    var names = cams.Where(c => (c.cullingMask & (1 << go.layer)) != 0).Select(c => c.name).ToArray();
                    return names.Length == 0 ? "(ninguna)" : string.Join(",", names);
                }
                sb.AppendLine("  Profundidad del mod por grupo: " + HudLayers.Describe());
                sb.AppendLine("  " + HudLayers.TextStatus());
                sb.AppendLine("  " + EyeRenderer.ForegroundStatus());
                int n = 0;
                foreach (var b in UnityEngine.Object.FindObjectsByType<MonoBehaviour>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                {
                    if (b == null) continue;
                    string tn = b.GetType().Name;
                    bool box = boxTypes.Contains(tn), text = textTypes.Contains(tn);
                    if (!box && !(text && b.isActiveAndEnabled)) continue;
                    if (text && ++n > 120) continue;
                    var t = b.transform;
                    string content = "";
                    if (text)
                    {
                        var p = b.GetType().GetProperty("text");
                        try { content = (p?.GetValue(b, null) as string ?? "").Replace("\n", " "); } catch { }
                        if (content.Length > 40) content = content.Substring(0, 40) + "…";
                    }
                    sb.AppendFormat(Inv, "  [{0}{1}] {2}  capa={3} pos=({4:F2},{5:F2},{6:F2}) escala={7:F3} cámaras={8}{9}\n",
                        tn, box ? (b.isActiveAndEnabled ? " activo" : " inactivo") : "", Path0(t), LayerMask.LayerToName(b.gameObject.layer),
                        t.position.x, t.position.y, t.position.z, t.lossyScale.x, CamsFor(b.gameObject),
                        content.Length > 0 ? "  «" + content + "»" : "");
                }
                if (n > 120) sb.AppendLine("  (" + (n - 120) + " textos más sin listar)");
            });

            Section(sb, "Sorting layers", () =>
            {
                foreach (var l in SortingLayer.layers) sb.AppendFormat(Inv, "  [{0}] {1} (id={2})\n", l.value, l.name, l.id);
            });

            Section(sb, "Renderers por sorting layer y capa (Z relativa a la cámara principal)", () =>
            {
                var cam = MainGameCamera();
                float camZ = cam != null ? cam.transform.position.z : 0f;
                sb.AppendFormat(Inv, "  cámara principal z={0:F2}\n", camZ);
                var groups = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(r => r.enabled && r.isVisible)
                    .GroupBy(r => r.sortingLayerName + " | " + LayerMask.LayerToName(r.gameObject.layer));
                foreach (var g in groups.OrderBy(g => g.Key))
                {
                    var zs = g.Select(r => r.bounds.center.z).OrderBy(z => z).ToList();
                    sb.AppendFormat(Inv, "  {0,-40} n={1,4}  z min={2,7:F2} mediana={3,7:F2} max={4,7:F2}  ejemplo={5}\n", g.Key, zs.Count,
                        zs.First(), zs[zs.Count / 2], zs.Last(), Path0(g.First().transform));
                }
            });

            Section(sb, "Histograma de Z (renderers visibles)", () =>
            {
                var zs = UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                    .Where(r => r.enabled && r.isVisible).Select(r => r.bounds.center.z).ToList();
                if (zs.Count == 0) { sb.AppendLine("  (ninguno)"); return; }
                foreach (var bucket in zs.GroupBy(z => Mathf.Floor(z / 2f) * 2f).OrderBy(b => b.Key))
                    sb.AppendFormat(Inv, "  z [{0,6:F0}, {1,6:F0})  {2,5}  {3}\n", bucket.Key, bucket.Key + 2, bucket.Count(), new string('#', Math.Min(60, bucket.Count())));
            });

            Section(sb, "Entrada", () =>
            {
                var pad = InputBridge.Pad;
                sb.AppendFormat(Inv, "  mando activo: {0}\n", pad == null ? "(ninguno)" : pad.Name + " / " + pad.DeviceClass);
            });

            return sb.ToString();
        }
    }
}
