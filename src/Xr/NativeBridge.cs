using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace SilksongVR
{
    // Acceso a SilksongVRNative.dll (el lado OpenXR, en C++).
    // El Mono de Unity no enlaza un DllImport a un DLL de la carpeta del plugin, así que las funciones se buscan a mano
    // con LoadLibrary + GetProcAddress, igual que hace OriVR.
    internal static class NativeBridge
    {
        public const string DllName = "SilksongVRNative";
        public const int EventInit = 1, EventSubmit = 2, EventShutdown = 3, EventResize = 4;
        public const int EventCurveOff = 0x5300, EventCurveOn = 0x5310;  // + hueco 0..15 (ver DepthCurve)
        public const int StateOff = 0, StateStarting = 1, StateReady = 2, StateFailed = 3;

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct EyeView { public float px, py, pz, qx, qy, qz, qw, left, right, up, down; }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        public struct FrameInfo
        {
            public int running, shouldRender, viewsValid, sessionState;
            public float periodMs;
            public EyeView eye0, eye1;
            public long displayTime;  // hora prevista en que el casco mostrará este frame (ns, XrTime)
        }

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32", CharSet = CharSet.Ansi, ExactSpelling = true)] static extern IntPtr GetProcAddress(IntPtr module, string name);

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate IntPtr GetRenderEventFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int IntFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SetIntFn(int value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SetFloatFn(float value);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SetStageFn(float cx, float cy, float cz, float width, float height, float qy, float qw);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SetSizeFn(int width, int height);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SetSizeFloatFn(float a, float b);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Float4Fn(float a, float b, float c, float d);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void Float5Fn(float a, float b, float c, float d, float e);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void StartFn(IntPtr left, IntPtr right, int width, int height);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int BeginFrameFn(out FrameInfo info, IntPtr left, IntPtr right);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int PopLogFn(StringBuilder buffer, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void StatsFn(out uint frames, out uint layers, out uint skipped);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void TextFn(StringBuilder text, int size);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void RuntimeInfoFn(StringBuilder runtime, int runtimeSize, StringBuilder system, int systemSize);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void DumpNextFn([MarshalAs(UnmanagedType.LPStr)] string basePath);

        public static GetRenderEventFn GetRenderEvent;
        public static IntFn State, RecommendedWidth, LastError, ActiveLayer, CanSeeThrough;
        public static SetStageFn SetStage;
        public static SetSizeFn SetSize;
        public static Float4Fn SetStageTilt;  // cuaternión completo del stage (x, y, z, w), después de SetStage
        public static Float5Fn SetLook;
        public static SetFloatFn SetGlowBlur;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SetRoomFn(int mode, float ox, float oy, float oz, float qy, float qw, float stageBottom, float reflection, float playerDistance);
        public static SetRoomFn SetRoom;
        public static SetFloatFn SetRoomSharpness;
        public static SetFloatFn SetParticles, SetWallGap, SetHaze;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void BurstFn(float u, float v, int kind, float strength);
        public static BurstFn Burst;                  // ráfaga de partículas en un punto de la imagen
        public static SetSizeFloatFn SetBursts;      // chispas de golpes, ráfagas del juego
        public static Float4Fn SetParticleLook;      // cantidad, tamaño, velocidad, alcance
        public static Float4Fn SetMood;              // la sala reacciona: tinte de su luz (rgb) y fuerza de la luz ambiental
        public static SetSizeFloatFn SetParticleFx;  // desenfoque cercano, destellos
        public static SetSizeFloatFn SetParticleLife;  // reacción a la cabeza, motas según la zona  // Ideas 3: polvo flotando, 0 a 1  // nitidez del reflejo del suelo, 0 a 1  // sala virtual: suelo bajo la pantalla, girado como ella  // desenfoque de la luz ambiental, 0 a 1
        public static SetSizeFloatFn SetGlow;  // luz ambiental: intensidad (0 apagada), tamaño en metros       // brillo, contraste, saturación, borde suave (m), radio de la curva (m, 0 plano)
        public static SetFloatFn SetSharpen, SetRefreshRate;
        public static SetIntFn SetLayerMode, SetSurround;
        public static StartFn Start;
        public static BeginFrameFn BeginFrame;
        public static PopLogFn PopLog;
        public static StatsFn Stats;
        public static TextFn FailedLayers, RefreshRates;
        public static RuntimeInfoFn RuntimeInfo;
        public static DumpNextFn DumpNext;
        // Ideas 6: curva de profundidad en la GPU (opcionales: un DLL sin ellas sigue valiendo para la VR).
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int CurveInstallFn(IntPtr texture);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void CurveSetFn(int slot, float ax, float ay, float wc, float w0, float ramp, float extra);
        public static CurveInstallFn CurveInstall;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void CurveSetOrthoFn(int slot, float k, float dRef, float range, float zA, float zB, float span);
        public static CurveSetOrthoFn CurveSetOrtho;  // relieve del HUD y el inventario (opcional)
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void CurveSetShadowFn(int slot, float strength, float dx, float dy, float gap, float casterW, float span, float blur);
        public static CurveSetShadowFn CurveSetShadow;  // sombra de profundidad (opcional)
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void LightFn(out float x, out float y, out float strength);
        public static LightFn Light;               // de dónde viene la luz de la imagen (opcional)
        public static SetIntFn SetLightWanted;
        public static CurveSetFn CurveSet;
        public static TextFn CurveStats;
        // Tiempos de GPU (opcional): marcas por el frame, de EventMark + 0 (inicio, antes de las cámaras del juego) a + 7 (envío).
        public const int EventMark = 0x5400;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void GpuStatsFn([Out] float[] seg, out float total, out int frames, out int dropped);
        public static GpuStatsFn GpuStats;
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate void SubmitCpuFn(out float waitImage, out float endFrame);
        public static SubmitCpuFn SubmitCpu;
        public static void Mark(int k) { if (GpuStats != null) UnityEngine.GL.IssuePluginEvent(RenderEvent, EventMark + k); }

        public static bool Loaded { get; private set; }
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] public delegate int SetFrameHudFn(IntPtr texture, float offsetLeft, float offsetRight, int flipY);
        public static SetFrameHudFn SetFrameHud;  // Fase 10: HUD compartido del frame (null con un DLL nativo antiguo)
        public static string LoadProblem { get; private set; }
        public static IntPtr RenderEvent { get; private set; }

        static T Fn<T>(IntPtr module, string name) where T : class
        {
            var p = GetProcAddress(module, name);
            if (p == IntPtr.Zero) throw new EntryPointNotFoundException(name);
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }

        // Carga el DLL nativo de la carpeta del plugin. openxr_loader.dll tiene que estar al lado: el nativo lo carga él mismo.
        public static bool Load(string pluginDir)
        {
            if (Loaded) return true;
            var path = Path.Combine(pluginDir, DllName + ".dll");
            if (!File.Exists(path)) { LoadProblem = "Falta " + path; Plugin.Log.LogError(LoadProblem); return false; }
            if (!File.Exists(Path.Combine(pluginDir, "openxr_loader.dll"))) Plugin.Log.LogWarning("Falta openxr_loader.dll junto a " + DllName + ".dll: OpenXR no podrá arrancar");
            var module = LoadLibraryW(path);
            if (module == IntPtr.Zero)
            {
                LoadProblem = "No se pudo cargar " + path + " (error " + Marshal.GetLastWin32Error() + ")";
                Plugin.Log.LogError(LoadProblem);
                return false;
            }
            try
            {
                GetRenderEvent = Fn<GetRenderEventFn>(module, "SVR_GetRenderEvent");
                State = Fn<IntFn>(module, "SVR_State");
                SetStage = Fn<SetStageFn>(module, "SVR_SetStage");
                SetSize = Fn<SetSizeFn>(module, "SVR_SetSize");
                SetSharpen = Fn<SetFloatFn>(module, "SVR_SetSharpen");
                DumpNext = Fn<DumpNextFn>(module, "SVR_DumpNext");
                RecommendedWidth = Fn<IntFn>(module, "SVR_RecommendedWidth");
                Start = Fn<StartFn>(module, "SVR_Start");
                BeginFrame = Fn<BeginFrameFn>(module, "SVR_BeginFrame");
                PopLog = Fn<PopLogFn>(module, "SVR_PopLog");
                Stats = Fn<StatsFn>(module, "SVR_Stats");
                SetLayerMode = Fn<SetIntFn>(module, "SVR_SetLayerMode");
                ActiveLayer = Fn<IntFn>(module, "SVR_ActiveLayer");
                RuntimeInfo = Fn<RuntimeInfoFn>(module, "SVR_RuntimeInfo");
                LastError = Fn<IntFn>(module, "SVR_LastError");
                FailedLayers = Fn<TextFn>(module, "SVR_FailedLayers");
                SetSurround = Fn<SetIntFn>(module, "SVR_SetSurround");
                CanSeeThrough = Fn<IntFn>(module, "SVR_CanSeeThrough");
                SetRefreshRate = Fn<SetFloatFn>(module, "SVR_SetRefreshRate");
                RefreshRates = Fn<TextFn>(module, "SVR_RefreshRates");
                SetStageTilt = Fn<Float4Fn>(module, "SVR_SetStageTilt");
                SetLook = Fn<Float5Fn>(module, "SVR_SetLook");
                SetGlow = Fn<SetSizeFloatFn>(module, "SVR_SetGlow");
                SetGlowBlur = Fn<SetFloatFn>(module, "SVR_SetGlowBlur");
                SetRoom = Fn<SetRoomFn>(module, "SVR_SetRoom");
                SetRoomSharpness = Fn<SetFloatFn>(module, "SVR_SetRoomSharpness");
                SetParticles = Fn<SetFloatFn>(module, "SVR_SetParticles");
                SetWallGap = Fn<SetFloatFn>(module, "SVR_SetWallGap");
                SetHaze = Fn<SetFloatFn>(module, "SVR_SetHaze");
                Burst = Fn<BurstFn>(module, "SVR_Burst");
                SetBursts = Fn<SetSizeFloatFn>(module, "SVR_SetBursts");
                SetParticleLook = Fn<Float4Fn>(module, "SVR_SetParticleLook");
                SetMood = Fn<Float4Fn>(module, "SVR_SetMood");
                SetParticleFx = Fn<SetSizeFloatFn>(module, "SVR_SetParticleFx");
                SetParticleLife = Fn<SetSizeFloatFn>(module, "SVR_SetParticleLife");
            }
            catch (EntryPointNotFoundException e)
            {
                LoadProblem = "Al DLL nativo le falta la función " + e.Message + " (¿versión antigua?)";
                Plugin.Log.LogError(LoadProblem);
                return false;
            }
            var pi = GetProcAddress(module, "SVR_CurveInstall");
            var ps = GetProcAddress(module, "SVR_CurveSet");
            var pt = GetProcAddress(module, "SVR_CurveStats");
            if (pi != IntPtr.Zero && ps != IntPtr.Zero && pt != IntPtr.Zero)
            {
                CurveInstall = (CurveInstallFn)Marshal.GetDelegateForFunctionPointer(pi, typeof(CurveInstallFn));
                CurveSet = (CurveSetFn)Marshal.GetDelegateForFunctionPointer(ps, typeof(CurveSetFn));
                CurveStats = (TextFn)Marshal.GetDelegateForFunctionPointer(pt, typeof(TextFn));
            }
            var po = GetProcAddress(module, "SVR_CurveSetOrtho");
            if (po != IntPtr.Zero) CurveSetOrtho = (CurveSetOrthoFn)Marshal.GetDelegateForFunctionPointer(po, typeof(CurveSetOrthoFn));
            var psh = GetProcAddress(module, "SVR_CurveSetShadow");
            if (psh != IntPtr.Zero) CurveSetShadow = (CurveSetShadowFn)Marshal.GetDelegateForFunctionPointer(psh, typeof(CurveSetShadowFn));
            var pl = GetProcAddress(module, "SVR_Light");
            var plw = GetProcAddress(module, "SVR_SetLightWanted");
            if (pl != IntPtr.Zero && plw != IntPtr.Zero)
            {
                Light = (LightFn)Marshal.GetDelegateForFunctionPointer(pl, typeof(LightFn));
                SetLightWanted = (SetIntFn)Marshal.GetDelegateForFunctionPointer(plw, typeof(SetIntFn));
            }
            var pg = GetProcAddress(module, "SVR_GpuStats");
            if (pg != IntPtr.Zero) GpuStats = (GpuStatsFn)Marshal.GetDelegateForFunctionPointer(pg, typeof(GpuStatsFn));
            var pc = GetProcAddress(module, "SVR_SubmitCpu");
            if (pc != IntPtr.Zero) SubmitCpu = (SubmitCpuFn)Marshal.GetDelegateForFunctionPointer(pc, typeof(SubmitCpuFn));
            var ph = GetProcAddress(module, "SVR_SetFrameHud");
            var pch = GetProcAddress(module, "SVR_CanShareHud");
            if (ph != IntPtr.Zero && pch != IntPtr.Zero)
            {
                SetFrameHud = (SetFrameHudFn)Marshal.GetDelegateForFunctionPointer(ph, typeof(SetFrameHudFn));
                canShareHudFn = (IntFn)Marshal.GetDelegateForFunctionPointer(pch, typeof(IntFn));
            }
            RenderEvent = GetRenderEvent();
            Loaded = true;
            LoadProblem = null;
            Plugin.Log.LogInfo("DLL nativo cargado: " + path);
            return true;
        }

        static IntFn canShareHudFn;
        // El sombreador del HUD compartido se compila al crear el paso en los ojos (con la sesión ya en marcha).
        public static bool HudShareReady => canShareHudFn != null && SetFrameHud != null && canShareHudFn() != 0;

        static readonly StringBuilder logBuf = new StringBuilder(512);

        // Pasa al log de BepInEx los mensajes que el nativo ha ido acumulando.
        public static void DrainLog()
        {
            if (!Loaded) return;
            while (PopLog(logBuf, logBuf.Capacity) != 0)
            {
                Plugin.Log.LogInfo("XR: " + logBuf);
                logBuf.Length = 0;
            }
            logBuf.Length = 0;
        }
    }
}
