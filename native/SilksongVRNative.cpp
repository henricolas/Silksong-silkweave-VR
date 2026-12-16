// SilksongVRNative: el lado OpenXR de SilksongVR. 64 bits, lo carga el plugin de C#.
//
// Basado en OriVRNative.cpp de OriVR (https://github.com/scubasteve2365/OriVR), Copyright (c) 2026 scubasteve2365,
// licencia MIT (ver THIRD-PARTY-NOTICES.txt). Cambios para SilksongVR: 64 bits, sin lector HID de mandos PlayStation,
// comprobación de capas y del runtime para 64 bits, prefijo SVR_ en las funciones exportadas.
//
// Threads:
//   Main thread   SVR_BeginFrame: poll events, xrWaitFrame (paces the game), xrLocateViews.
//   Render thread render events from GL.IssuePluginEvent: create the session, then begin, copy, end each frame.
//
// Each eye image shows the game's flat rectangle seen from that eye, placed at a fixed spot in the room: the "stage".
// By default each eye image is drawn onto the stage's rectangle inside that eye's full view, with the eye pose and lens
// it was rendered from, and sent as one projection layer. The original path sends it as a quad layer visible to one
// eye only; under Virtual Desktop those quads squash and shear when the head moves. Errors are logged, never fatal: a
// failed OpenXR start leaves the game running flat.
#include <windows.h>
#include <d3d11_4.h>
#include <d3dcompiler.h>
#include <cmath>
#include <cstdarg>
#include <cstdio>
#include <cstring>
#include <deque>
#include <mutex>
#include <string>
#include <vector>
#include <unordered_map>
#include <d3d11shader.h>
#define XR_NO_PROTOTYPES
#define XR_USE_PLATFORM_WIN32
#define XR_USE_GRAPHICS_API_D3D11
#include <openxr/openxr.h>
#include <openxr/openxr_platform.h>

#define API extern "C" __declspec(dllexport)

enum State { StateOff = 0, StateStarting = 1, StateReady = 2, StateFailed = 3 };
enum Event { EventInit = 1, EventSubmit = 2, EventShutdown = 3, EventResize = 4 };

#pragma pack(push, 4)
struct EyeView { float px, py, pz, qx, qy, qz, qw, left, right, up, down; };
struct FrameInfo {
    int running;        // session is running, so a submit must follow this call
    int shouldRender;   // the runtime wants images
    int viewsValid;     // positions and orientations are usable
    int sessionState;   // XrSessionState
    float periodMs;     // the runtime's frame period
    EyeView eye[2];
    long long displayTime;  // predicted display time of this frame, in ns (XrTime)
};
#pragma pack(pop)

// The eye textures travel with each frame, each holding a reference: Unity can recreate its textures at any time,
// for example when the game changes resolution, so a pointer saved earlier can go stale.
struct PendingFrame { XrTime displayTime; XrDuration period; bool shouldRender; ID3D11Texture2D* src[2]; bool viewsValid; XrPosef pose[2]; XrFovf fov[2];
                      ID3D11Texture2D* hud; float hudOff[2]; bool hudFlip; };  // Phase 10: the shared HUD (once per frame) and its shift per eye

static std::mutex g_logLock;
static std::deque<std::string> g_log;
static void Log(const char* fmt, ...) {
    char buf[512];
    va_list a;
    va_start(a, fmt);
    vsnprintf(buf, sizeof(buf), fmt, a);
    va_end(a);
    std::lock_guard<std::mutex> l(g_logLock);
    if (g_log.size() < 2000) g_log.push_back(buf);
}

static HMODULE g_loader;
static PFN_xrGetInstanceProcAddr g_gipa;
static XrInstance g_inst = XR_NULL_HANDLE;
static XrSystemId g_sys = 0;
static XrSession g_sess = XR_NULL_HANDLE;
static XrSpace g_space = XR_NULL_HANDLE;
static volatile LONG g_state = StateOff;
static volatile LONG g_running = 0;
static volatile LONG g_xrState = 0;
static ID3D11Device* g_dev;
static ID3D11DeviceContext* g_ctx;
static void GpuMark(int k);  // GPU timing (see SVR_GpuStats)
// Render-thread time blocked in xrWaitSwapchainImage and xrEndFrame, summed until SVR_GpuStats reads it.
static double g_cpuWaitImageMs, g_cpuEndFrameMs;
static long g_cpuFrames;
static double QpcMs() { LARGE_INTEGER c, f; QueryPerformanceCounter(&c); QueryPerformanceFrequency(&f); return c.QuadPart * 1000.0 / f.QuadPart; }
static ID3D11Texture2D* g_src[2];
static int g_w, g_h;
static float g_stage[7] = {0, 0, -2, 2, 1.125f, 0, 1};  // centre x, y, z, width, height in metres, turn as quaternion y, w
static float g_stageQx, g_stageQz;                       // the rest of the stage quaternion (tilt), 0 without tilt
// Picture options for the in-eye stage (Steady): brightness, contrast, saturation, soft edge width and curve radius in metres.
static volatile float g_bright = 1, g_contrast = 1, g_saturation = 1, g_feather = 0, g_curve = 0;
// Ambient light: a soft glow around the stage in the colours of its edges (strength 0 = off, size in metres).
static volatile float g_glow = 0, g_glowSize = 0.5f, g_glowBlur = 0.5f;  // blur 0..1
static ID3D11PixelShader* g_glowPs;
static ID3D11BlendState* g_blendOver;   // the stage over the glow and the surround (soft edges)
static ID3D11BlendState* g_blendAdd;    // the glow over the surround
static ID3D11BlendState* g_blendPremul; // the shared HUD (premultiplied alpha) over the stage
static ID3D11PixelShader* g_hudPs;
static ID3D11Texture2D* g_glowTex[2];   // copy of the eye image with all its mip levels (the small ones are the blur)
static ID3D11ShaderResourceView* g_glowSrv[2];
static int g_glowMips;
// Virtual room (Phase 9): a dark glossy floor under the stage that reflects it, very blurred. The floor frame: origin on
// the floor under the stage centre, turned like the stage (yaw only), x right, z towards the player.
static volatile LONG g_room = 0;
static volatile float g_floor[6] = {0, -1.2f, -2, 0, 1, 1.0f};  // origin x, y, z, turn y, w, stage bottom height above floor
static volatile float g_roomReflect = 0.6f, g_roomDist = 2;      // reflection strength, distance from the player to the stage
static volatile float g_roomSharp = 0.6f;                         // reflection sharpness 0..1 (which mip level it reads)
static ID3D11PixelShader* g_floorPs;
// Ideas 3: walls (room mode 2) and floating dust lit by the picture.
static ID3D11PixelShader* g_wallPs;
static ID3D11VertexShader* g_partVs;
static ID3D11PixelShader* g_partPs;
static ID3D11Buffer* g_partCb;
static volatile float g_particles = 0;  // 0 off .. 1
static volatile float g_wallGap = 1.5f;  // metres from the stage edge to the side walls
static volatile float g_haze = 0;        // low mist over the floor, 0 off .. 1
static volatile bool g_sparksPending;     // bursts alive or queued: the picture copy is needed for their light
static ID3D11PixelShader* g_hazePs;
static const int kParts = 400, kPartsPerDraw = 20;
static const int kExtra = 12;
static volatile float g_mood[4] = {1, 1, 1, 1};  // the room reacting to the game (see SVR_SetMood)           // float4 values after vert[] in the stage constant buffer
static const float kFloorW = 16, kFloorBack = 8;                 // floor width, and how far it goes behind the stage
static const int kCols = 64;                             // columns of the stage mesh (straight lines when flat)
static int g_recW, g_recH, g_newW, g_newH;
static int64_t g_format;
static PFN_xrCreateSwapchain p_createSwap;
static PFN_xrEnumerateSwapchainImages p_enumImages;
static PFN_xrDestroySwapchain p_destroySwap;
static volatile float g_sharpen = 0.0f;
static char g_dumpPath[MAX_PATH];
static volatile LONG g_dumpWanted = 0;
static ID3D11DeviceContext1* g_ctx1;
static ID3DDeviceContextState* g_passState;
static ID3D11VertexShader* g_vs;
static ID3D11PixelShader* g_ps;
static ID3D11Buffer* g_cb;
static ID3D11SamplerState* g_sampler;
static ID3D11Texture2D* g_passTex[2];
static ID3D11RenderTargetView* g_passRtv[2];
static pD3DCompile g_compile;
// In-eye stage pass: the eye image drawn onto the stage rectangle in each eye's full view (projection layer).
static volatile LONG g_layerMode = 1;  // 1 = projection layer drawn in the eyes, 0 = the original per-eye quads
static volatile LONG g_activeLayer = -1;  // what the last rendered frame really used: 1 projection, 0 quads, -1 none yet
static int g_projState;  // 0 not tried yet, 1 ready, -1 failed. Built on first use, so the panel path pays nothing for it.
static char g_runtimeName[128], g_systemName[256];
static LONG g_loggedMode = -1;
static ID3D11VertexShader* g_stageVs;
static ID3D11PixelShader* g_stagePs;
static ID3D11Buffer* g_stageCb;
static ID3D11SamplerState* g_linear;
static ID3D11SamplerState* g_wrap;             // the mist's noise
static ID3D11ShaderResourceView* g_noiseSrv;   // 64x64 random values, read with bilinear filtering as value noise
static ID3D11RasterizerState* g_noCull;
static std::mutex g_frameLock;
static std::deque<PendingFrame> g_frames;
static unsigned long long g_submitted, g_submittedLayers, g_skippedAcquire;

// Phase 8: headset refresh rate (XR_FB_display_refresh_rate, offered by SteamVR among others).
static bool g_offersRefresh, g_hasRefresh;
static PFN_xrEnumerateDisplayRefreshRatesFB p_enumRates;
static PFN_xrGetDisplayRefreshRateFB p_getRate;
static PFN_xrRequestDisplayRefreshRateFB p_requestRate;
static std::vector<float> g_rates;
static volatile LONG g_wantRateX100 = 0, g_appliedRateX100 = -1;  // 0: leave the runtime's choice

struct Swap { XrSwapchain handle; std::vector<XrSwapchainImageD3D11KHR> images; };
static Swap g_swap[2];
static Swap g_proj[2];
// Surround: what the player sees around the stage. Ported from CupheadVR 1.03 (same author).
static Swap g_backdrop;                      // 16x16 image in the surround colour, a projection layer behind the panels (Green only)
static volatile LONG g_surround = 0;         // 0 black, 1 green (Virtual Desktop chroma-key passthrough), 2 transparent (runtime alpha blend)
static bool g_canAlphaBlend;                 // the runtime offers XR_ENVIRONMENT_BLEND_MODE_ALPHA_BLEND
static bool g_canAdditive;                   // the runtime offers XR_ENVIRONMENT_BLEND_MODE_ADDITIVE
static LONG g_loggedSurround = -1;
static std::vector<ID3D11RenderTargetView*> g_projRtv[2];
static int g_projW, g_projH;

static PFN_xrPollEvent p_poll;
static PFN_xrBeginSession p_beginSession;
static PFN_xrEndSession p_endSession;
static PFN_xrWaitFrame p_waitFrame;
static PFN_xrBeginFrame p_beginFrame;
static PFN_xrEndFrame p_endFrame;
static PFN_xrLocateViews p_locate;
static PFN_xrAcquireSwapchainImage p_acquire;
static PFN_xrWaitSwapchainImage p_waitImage;
static PFN_xrReleaseSwapchainImage p_release;

template <class T> static bool GetFn(const char* name, T& out) {
    PFN_xrVoidFunction f = nullptr;
    XrResult r = g_gipa(g_inst, name, &f);
    if (XR_FAILED(r) || !f) { Log("missing OpenXR function %s (%d)", name, (int)r); return false; }
    out = (T)f;
    return true;
}

static volatile LONG g_lastXrError = 0;  // the OpenXR error that stopped the start, for the menu
static volatile LONG g_noFallback = 0;   // lab test only: do not fall back to SteamVR

#define XRCHECK(call) do { XrResult r_ = (call); if (XR_FAILED(r_)) { g_lastXrError = (LONG)r_; Log("%s failed: %d", #call, (int)r_); return false; } } while (0)

static void HereDir(char* path, DWORD size) {
    HMODULE self = nullptr;
    GetModuleHandleExA(GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT, (LPCSTR)&HereDir, &self);
    GetModuleFileNameA(self, path, size);
    char* slash = strrchr(path, '\\');
    if (slash) slash[1] = 0;
}

// Contrast adaptive sharpening, after the idea of AMD FidelityFX CAS (MIT licence): each pixel is pushed away from its
// neighbours, less where local contrast is already high, so edges do not ring.
static const char* g_shader = R"(
Texture2D src : register(t0);
SamplerState pointClamp : register(s0);
cbuffer Params : register(b0) { float amount; float texelX; float texelY; float pad; };
void vs(uint id : SV_VertexID, out float4 pos : SV_Position, out float2 uv : TEXCOORD0) {
    uv = float2((id << 1) & 2, id & 2);
    pos = float4(uv.x * 2 - 1, 1 - uv.y * 2, 0, 1);
}
float4 ps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float3 c = src.Sample(pointClamp, uv).rgb;
    float3 n = src.Sample(pointClamp, uv + float2(0, -texelY)).rgb;
    float3 s = src.Sample(pointClamp, uv + float2(0, texelY)).rgb;
    float3 e = src.Sample(pointClamp, uv + float2(texelX, 0)).rgb;
    float3 w = src.Sample(pointClamp, uv + float2(-texelX, 0)).rgb;
    float3 lo = min(c, min(n, min(s, min(e, w))));
    float3 hi = max(c, max(n, max(s, max(e, w))));
    float3 room = saturate(min(lo, 1 - hi) / max(hi, 0.0001));
    float3 weight = sqrt(room) * (-1.0 / lerp(8.0, 5.0, amount));
    float3 result = (c + (n + s + e + w) * weight) / (1 + 4 * weight);
    return float4(saturate(result), 1);
}
)";

static bool CreateSharpenPass() {
    HMODULE compilerDll = LoadLibraryA("d3dcompiler_47.dll");
    if (!compilerDll) { Log("sharpen off: no d3dcompiler_47.dll"); return false; }
    auto compile = (pD3DCompile)GetProcAddress(compilerDll, "D3DCompile");
    if (!compile) return false;
    g_compile = compile;
    ID3DBlob* vsBlob = nullptr; ID3DBlob* psBlob = nullptr; ID3DBlob* err = nullptr;
    size_t len = strlen(g_shader);
    if (FAILED(compile(g_shader, len, "sharpen", nullptr, nullptr, "vs", "vs_5_0", 0, 0, &vsBlob, &err)) ||
        FAILED(compile(g_shader, len, "sharpen", nullptr, nullptr, "ps", "ps_5_0", 0, 0, &psBlob, &err))) {
        Log("sharpen off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
        return false;
    }
    g_dev->CreateVertexShader(vsBlob->GetBufferPointer(), vsBlob->GetBufferSize(), nullptr, &g_vs);
    g_dev->CreatePixelShader(psBlob->GetBufferPointer(), psBlob->GetBufferSize(), nullptr, &g_ps);
    D3D11_BUFFER_DESC cb{};
    cb.ByteWidth = 16;
    cb.Usage = D3D11_USAGE_DEFAULT;
    cb.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
    g_dev->CreateBuffer(&cb, nullptr, &g_cb);
    D3D11_SAMPLER_DESC sd{};
    sd.Filter = D3D11_FILTER_MIN_MAG_MIP_POINT;
    sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
    sd.MaxLOD = D3D11_FLOAT32_MAX;
    g_dev->CreateSamplerState(&sd, &g_sampler);
    // Our own pipeline state object: Unity's state is swapped out for the pass and put back untouched.
    ID3D11Device1* dev1 = nullptr;
    if (FAILED(g_dev->QueryInterface(__uuidof(ID3D11Device1), (void**)&dev1))) { Log("sharpen off: no D3D 11.1"); return false; }
    g_ctx->QueryInterface(__uuidof(ID3D11DeviceContext1), (void**)&g_ctx1);
    D3D_FEATURE_LEVEL level = g_dev->GetFeatureLevel();
    UINT stateFlags = (g_dev->GetCreationFlags() & D3D11_CREATE_DEVICE_SINGLETHREADED) ? D3D11_1_CREATE_DEVICE_CONTEXT_STATE_SINGLETHREADED : 0;
    HRESULT hr = dev1->CreateDeviceContextState(stateFlags, &level, 1, D3D11_SDK_VERSION, __uuidof(ID3D11Device), nullptr, &g_passState);
    dev1->Release();
    if (FAILED(hr) || !g_ctx1) { Log("sharpen off: no context state, %08lx", (unsigned long)hr); return false; }
    Log("sharpen pass ready");
    return g_vs && g_ps && g_cb && g_sampler;
}

static void CreateGlowTargets() {
    g_glowMips = 0;
    for (int e = 0; e < 2; e++) {
        if (g_glowSrv[e]) { g_glowSrv[e]->Release(); g_glowSrv[e] = nullptr; }
        if (g_glowTex[e]) { g_glowTex[e]->Release(); g_glowTex[e] = nullptr; }
        D3D11_TEXTURE2D_DESC td{};
        td.Width = g_w;
        td.Height = g_h;
        td.MipLevels = 0;  // all of them
        td.ArraySize = 1;
        td.Format = DXGI_FORMAT_R8G8B8A8_TYPELESS;
        td.SampleDesc.Count = 1;
        td.Usage = D3D11_USAGE_DEFAULT;
        td.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;
        td.MiscFlags = D3D11_RESOURCE_MISC_GENERATE_MIPS;
        if (FAILED(g_dev->CreateTexture2D(&td, nullptr, &g_glowTex[e]))) { Log("ambient light off: no texture"); return; }
        D3D11_SHADER_RESOURCE_VIEW_DESC sv{};
        sv.Format = g_format == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM;
        sv.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D;
        sv.Texture2D.MipLevels = (UINT)-1;
        if (FAILED(g_dev->CreateShaderResourceView(g_glowTex[e], &sv, &g_glowSrv[e]))) { Log("ambient light off: no view"); return; }
    }
    int m = 0;
    for (int w = g_w; w > 1; w >>= 1) m++;
    g_glowMips = m;
}

static void CreatePassTargets() {
    CreateGlowTargets();
    for (int e = 0; e < 2; e++) {
        if (g_passRtv[e]) { g_passRtv[e]->Release(); g_passRtv[e] = nullptr; }
        if (g_passTex[e]) { g_passTex[e]->Release(); g_passTex[e] = nullptr; }
        D3D11_TEXTURE2D_DESC td{};
        td.Width = g_w;
        td.Height = g_h;
        td.MipLevels = td.ArraySize = 1;
        td.Format = DXGI_FORMAT_R8G8B8A8_TYPELESS;
        td.SampleDesc.Count = 1;
        td.Usage = D3D11_USAGE_DEFAULT;
        td.BindFlags = D3D11_BIND_RENDER_TARGET | D3D11_BIND_SHADER_RESOURCE;  // the in-eye stage pass samples it
        if (FAILED(g_dev->CreateTexture2D(&td, nullptr, &g_passTex[e]))) continue;
        D3D11_RENDER_TARGET_VIEW_DESC rv{};
        rv.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
        rv.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D;
        g_dev->CreateRenderTargetView(g_passTex[e], &rv, &g_passRtv[e]);
    }
}

// SilksongVR: a shader view of a Unity texture. Unity may hand over typeless or typed textures; a typed one refuses a
// view in another format, so on failure the texture's own format is used.
static HRESULT MakeSrv(ID3D11Texture2D* tex, DXGI_FORMAT wanted, ID3D11ShaderResourceView** out) {
    D3D11_SHADER_RESOURCE_VIEW_DESC sv{};
    sv.Format = wanted;
    sv.ViewDimension = D3D11_SRV_DIMENSION_TEXTURE2D;
    sv.Texture2D.MipLevels = 1;
    HRESULT hr = g_dev->CreateShaderResourceView(tex, &sv, out);
    if (FAILED(hr)) {
        static bool logged = false;
        if (!logged) { logged = true; Log("eye texture refuses a view in format %d (%08lx), its own format is used", (int)wanted, (unsigned long)hr); }
        hr = g_dev->CreateShaderResourceView(tex, nullptr, out);
    }
    return hr;
}

// Returns the sharpened texture, or the source when sharpening is off or cannot run.
static ID3D11Texture2D* Sharpen(int e, ID3D11Texture2D* src) {
    float amount = g_sharpen;
    if (amount <= 0.0f || !g_passState || !g_passRtv[e]) return src;
    ID3D11ShaderResourceView* srv = nullptr;
    if (FAILED(MakeSrv(src, DXGI_FORMAT_R8G8B8A8_UNORM, &srv))) return src;
    ID3DDeviceContextState* unityState = nullptr;
    g_ctx1->SwapDeviceContextState(g_passState, &unityState);
    float params[4] = {amount, 1.0f / g_w, 1.0f / g_h, 0};
    g_ctx->UpdateSubresource(g_cb, 0, nullptr, params, 0, 0);
    D3D11_VIEWPORT vp{0, 0, (float)g_w, (float)g_h, 0, 1};
    g_ctx->RSSetViewports(1, &vp);
    g_ctx->OMSetRenderTargets(1, &g_passRtv[e], nullptr);
    g_ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
    // The private state is shared with the stage pass: without this it kept the additive blend of the dust, and each frame
    // was added onto the last one until the picture went white.
    g_ctx->OMSetBlendState(nullptr, nullptr, 0xffffffff);
    g_ctx->VSSetShader(g_vs, nullptr, 0);
    g_ctx->PSSetShader(g_ps, nullptr, 0);
    g_ctx->PSSetConstantBuffers(0, 1, &g_cb);
    g_ctx->PSSetSamplers(0, 1, &g_sampler);
    g_ctx->PSSetShaderResources(0, 1, &srv);
    g_ctx->Draw(3, 0);
    ID3D11ShaderResourceView* noSrv = nullptr;
    ID3D11RenderTargetView* noRtv = nullptr;
    g_ctx->PSSetShaderResources(0, 1, &noSrv);
    g_ctx->OMSetRenderTargets(1, &noRtv, nullptr);
    g_ctx1->SwapDeviceContextState(unityState, nullptr);
    if (unityState) unityState->Release();
    srv->Release();
    return g_passTex[e];
}

// Lab: writes the exact pixels going to the headset as a BMP, so the sharpen pass can be measured.
static void DumpImage(const char* tag, int e, ID3D11Texture2D* tex) {
    D3D11_TEXTURE2D_DESC td;
    tex->GetDesc(&td);
    td.Usage = D3D11_USAGE_STAGING;
    td.BindFlags = 0;
    td.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
    td.MiscFlags = 0;
    ID3D11Texture2D* staging = nullptr;
    if (FAILED(g_dev->CreateTexture2D(&td, nullptr, &staging))) return;
    g_ctx->CopyResource(staging, tex);
    D3D11_MAPPED_SUBRESOURCE map;
    if (SUCCEEDED(g_ctx->Map(staging, 0, D3D11_MAP_READ, 0, &map))) {
        char path[MAX_PATH + 16];
        sprintf_s(path, "%s%s_%d.bmp", g_dumpPath, tag, e);
        FILE* f = nullptr;
        if (fopen_s(&f, path, "wb") == 0 && f) {
            BITMAPFILEHEADER fh{};
            BITMAPINFOHEADER ih{};
            fh.bfType = 0x4D42;
            fh.bfOffBits = sizeof(fh) + sizeof(ih);
            fh.bfSize = fh.bfOffBits + td.Width * td.Height * 3;
            ih.biSize = sizeof(ih);
            ih.biWidth = td.Width;
            ih.biHeight = -(LONG)td.Height;  // first row is the top of the image
            ih.biPlanes = 1;
            ih.biBitCount = 24;
            fwrite(&fh, sizeof(fh), 1, f);
            fwrite(&ih, sizeof(ih), 1, f);
            int pad = (4 - (td.Width * 3) % 4) % 4;
            std::vector<unsigned char> row(td.Width * 3 + pad);
            for (UINT y = 0; y < td.Height; y++) {
                const unsigned char* in = (const unsigned char*)map.pData + y * map.RowPitch;
                for (UINT x = 0; x < td.Width; x++) {
                    row[x * 3] = in[x * 4 + 2];
                    row[x * 3 + 1] = in[x * 4 + 1];
                    row[x * 3 + 2] = in[x * 4];
                }
                fwrite(row.data(), 1, row.size(), f);
            }
            fclose(f);
            Log("DUMP%s eye %d written, %ux%u, sharpen %.2f", tag, e, td.Width, td.Height, (float)g_sharpen);
        }
        g_ctx->Unmap(staging, 0);
    }
    staging->Release();
}

static bool CreateSwapchains() {
    for (int e = 0; e < 2; e++) {
        XrSwapchainCreateInfo c{XR_TYPE_SWAPCHAIN_CREATE_INFO};
        c.usageFlags = XR_SWAPCHAIN_USAGE_COLOR_ATTACHMENT_BIT | XR_SWAPCHAIN_USAGE_TRANSFER_DST_BIT;
        c.format = g_format;
        c.sampleCount = 1;
        c.width = g_w;
        c.height = g_h;
        c.faceCount = c.arraySize = c.mipCount = 1;
        XRCHECK(p_createSwap(g_sess, &c, &g_swap[e].handle));
        uint32_t ic = 0;
        XRCHECK(p_enumImages(g_swap[e].handle, 0, &ic, nullptr));
        g_swap[e].images.assign(ic, XrSwapchainImageD3D11KHR{XR_TYPE_SWAPCHAIN_IMAGE_D3D11_KHR});
        XRCHECK(p_enumImages(g_swap[e].handle, ic, &ic, (XrSwapchainImageBaseHeader*)g_swap[e].images.data()));
    }
    Log("swapchains %dx%d, %zu images per eye", g_w, g_h, g_swap[0].images.size());
    CreatePassTargets();
    return true;
}

// Draws the eye image on the stage as a strip of 64 columns, given by their clip-space top and bottom points (flat or
// bent into a cylinder). The hardware interpolates the texture coordinates with perspective, so the picture lies on the
// stage. Phase 9 extras: brightness, contrast and saturation (in gamma space) and soft rounded edges that fade into the
// surround colour.
static const char* g_stageShader = R"(
Texture2D src : register(t0);
SamplerState linearClamp : register(s0);
Texture2D glowSrc : register(t1);
cbuffer Stage : register(b0) {
    float4 vert[130];  // column c: top 2c, bottom 2c+1
    float4 look;       // brightness, contrast, saturation, soft edge (metres)
    float4 size;       // width, height (metres), 1 if the views read sRGB, columns
    float4 surround;   // colour around the stage
    float4 glow;       // extra size around the stage as a fraction of its width and height, strength, blur mip level
    float4 glow2;      // glow size in metres, spread of the samples in x and y
    float4 room;       // floor width, how far behind the stage, how far in front (towards and past the player), stage bottom height
    float4 room2;      // reflection strength, reflection mip level, ambient light strength, blur mip level for the light
    float4 wo;         // a wall: corner (floor frame, metres), w = 1 to fade towards the end of u
    float4 wu;         // the wall's horizontal side (corner to corner)
    float4 wv;         // the wall's vertical side (floor to top)
    float4 mood;       // the room reacting to the game: tint of its light (rgb), extra strength of the ambient light (w)
    float4 hud;        // the shared HUD: horizontal shift in stage u for this eye, 1 to read it upside down
};
cbuffer Parts : register(b1) {
    float4 pvert[120]; // 20 dust motes, 6 corners each, in clip space
    float4 pinfo[20];  // stage u, v where its light comes from, brightness, out of focus 0..1
    float4 pcolor[20]; // own glow colour (embers, sparks...), how much of the picture's light it takes
    float4 pglobal;    // mip level of the light
};
void vs(uint id : SV_VertexID, out float4 pos : SV_Position, out float2 uv : TEXCOORD0) {
    uv = float2((id >> 1) / size.w, id & 1);
    uv = uv * (1 + 2 * glow.xy) - glow.xy;  // the glow mesh is larger; the stage itself has glow.xy = 0
    pos = vert[id];
}
// Ambient light: the edge colours, very blurred (small mip levels), fading out with the distance to the stage.
float4 glowps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    // Under the opaque part of the stage the light is never seen (the stage is drawn over it): skip the 15 samples there.
    float2 inside = min(uv, 1 - uv) * size.xy;
    if (min(inside.x, inside.y) > look.w + 0.02) return 0;
    float2 c = saturate(uv);
    float3 g = 0;
    [unroll] for (int i = -2; i <= 2; i++)
        [unroll] for (int j = -1; j <= 1; j++)
            g += glowSrc.SampleLevel(linearClamp, saturate(c + float2(i, j) * glow2.yz), glow.w).rgb;
    g /= 15;
    float2 outside = (max(-uv, 0) + max(uv - 1, 0)) * size.xy;
    float d = saturate(length(outside) / max(glow2.x, 0.001));
    float k = glow.z * (1 - d) * (1 - d);
    return float4(g * mood.rgb * mood.w * k, k);
}
// The floor: uv.x across, uv.y from the far end (0) to the near end (1). It reflects the bottom of the stage (mirrored and
// blurred, fading with the distance) and catches the ambient light. It fades out at its edges.
float4 floorps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float2 p = float2((uv.x - 0.5) * room.x, lerp(-room.y, room.z, uv.y));  // metres; the stage stands at p.y = 0
    float3 col = float3(0.012, 0.012, 0.016);
    float d = max(p.y, 0);                                                  // distance in front of the stage
    float u = p.x / size.x + 0.5;
    float across = saturate(1 - max(abs(u - 0.5) - 0.5, 0) * size.x / max(0.35 * size.x, 0.1));
    float v = saturate(1 - (d + room.w) / size.y);                           // mirrored: further away shows higher up
    float3 refl = glowSrc.SampleLevel(linearClamp, float2(saturate(u), v), room2.y).rgb;
    col += refl * room2.x * across * exp(-d / max(0.5 * size.y, 0.1));
    float3 edge = glowSrc.SampleLevel(linearClamp, float2(saturate(u), 1), room2.w).rgb;
    col += edge * room2.z * 0.6 * exp(-length(float2(max(abs(p.x) - size.x * 0.5, 0), d)) / max(glow2.x, 0.2));
    col *= mood.rgb;
    float fade = saturate(1 - length(p / float2(room.x * 0.5, p.y < 0 ? room.y : room.z)));
    return float4(col, fade * fade * (3 - 2 * fade));
}

// Walls: dark, lit by the picture like the ambient light (each point takes the colour of the nearest point of the stage,
// very blurred, fading with the distance to it). They fade out towards the top (and the side walls towards the player).
float4 wallps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float3 p = wo.xyz + wu.xyz * uv.x + wv.xyz * uv.y;  // floor frame: x right, y up from the floor, z towards the player
    float bottom = room.w;
    float3 q = float3(clamp(p.x, -size.x * 0.5, size.x * 0.5), clamp(p.y, bottom, bottom + size.y), 0);
    float dist = length(p - q);
    float2 suv = float2(q.x / size.x + 0.5, 1 - (q.y - bottom) / size.y);
    float3 light = glowSrc.SampleLevel(linearClamp, saturate(suv), room2.w).rgb;
    float lit = (0.12 + 0.5 * room2.z) * exp(-dist / max(1.5 * glow2.x + 0.5, 0.3));
    light *= mood.rgb;
    float3 col = float3(0.004, 0.004, 0.005) + light * lit;
    // Only the lit part shows: the wall is where the light falls and fades into the dark elsewhere (no visible box).
    float a = saturate((1 - uv.y) / 0.6);
    if (wo.w > 0.5) a *= saturate((1 - uv.x) / 0.55);
    a = a * a * (3 - 2 * a);
    a *= saturate(0.25 + 4 * lit * dot(light, float3(0.3, 0.6, 0.1)) + 0.5 * exp(-dist / 1.5));
    return float4(col, a);
}
// Low mist: three thin layers over the floor with slowly moving noise, lit by the picture like the walls. wo.w is the layer,
// wu.w the time, wv.w the density.
// Value noise from a small random texture (one random value per whole unit, bilinear in between): one sample instead of
// four sines per octave.
Texture2D noiseTex : register(t2);
SamplerState wrapLinear : register(s1);
float vnoise(float2 p) { return noiseTex.SampleLevel(wrapLinear, (p + 0.5) / 64.0, 0).r; }
float4 hazeps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float3 p = wo.xyz + wu.xyz * uv.x + wv.xyz * uv.y;
    float time = wu.w, layer = wo.w;
    // Fades towards the edges of the mist (an ellipse around the stage and the player); nothing to draw past it.
    float2 e = float2(p.x / max(room.x * 0.5, 0.5), (p.z - (room.z - room.y) * 0.5) / max((room.z + room.y) * 0.5, 0.5));
    float edge = saturate(1 - length(e));
    edge = edge * edge * (3 - 2 * edge);
    float weight = wv.w * edge * (0.35 - 0.08 * layer);
    if (weight < 0.001) return 0;
    float2 q = p.xz * 0.6 + layer * 7.3;
    float n = 0.55 * vnoise(q + float2(time * 0.05, time * 0.03))
            + 0.30 * vnoise(q * 2.1 - float2(time * 0.08, -time * 0.04))
            + 0.15 * vnoise(q * 4.3 + float2(time * 0.11, time * 0.07));
    n = saturate((n - 0.3) * 1.8);
    float bottom = room.w;
    float3 s = float3(clamp(p.x, -size.x * 0.5, size.x * 0.5), clamp(p.y, bottom, bottom + size.y), 0);
    float dist = length(p - s);
    float2 suv = float2(s.x / size.x + 0.5, 1 - (s.y - bottom) / size.y);
    float3 light = glowSrc.SampleLevel(linearClamp, saturate(suv), room2.w).rgb;
    float lit = exp(-dist / max(1.5 * glow2.x + 0.8, 0.5));
    float3 col = (float3(0.02, 0.02, 0.025) + light * (0.25 + 0.6 * lit)) * mood.rgb;
    return float4(col, weight * n);
}

// Dust: a soft round mote, additive, with the colour of the picture behind it.
void pvs(uint id : SV_VertexID, out float4 pos : SV_Position, out float3 t : TEXCOORD0) {
    pos = pvert[id];
    uint k = id % 6;
    float2 c = float2(k == 1 || k == 3 || k == 4 ? 1 : 0, k == 2 || k == 4 || k == 5 ? 1 : 0);
    t = float3(c * 2 - 1, id / 6);
}
float4 pps(float4 pos : SV_Position, float3 t : TEXCOORD0) : SV_Target {
    uint idx = (uint)(t.z + 0.5);
    float4 info = pinfo[idx];
    float3 col = glowSrc.SampleLevel(linearClamp, info.xy, pglobal.x).rgb * pcolor[idx].w + pcolor[idx].rgb;
    float r = length(t.xy);
    float sharp = saturate(1 - r);
    float disc = saturate((1 - r) / 0.25) * (0.8 + 0.2 * r);  // out of focus: a flat disc with a soft, slightly bright rim
    float k = lerp(sharp * sharp, disc, info.w) * info.z;
    return float4(col * k * 2, k);
}

float3 Look(float3 c) {
    if (size.z > 0.5) c = pow(max(c, 0), 1.0 / 2.2);
    c *= look.x;
    c = (c - 0.5) * look.y + 0.5;
    float l = dot(c, float3(0.299, 0.587, 0.114));
    c = saturate(lerp(l.xxx, c, look.z));
    if (size.z > 0.5) c = pow(c, 2.2);
    return c;
}
float EdgeAlpha(float2 uv) {
    float a = 1;
    if (look.w > 0) {
        float2 e = min(uv, 1 - uv) * size.xy;
        a = saturate(1 - length(max(look.w - e, 0)) / look.w);
        a = a * a * (3 - 2 * a);
    }
    return a;
}
float4 ps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float3 c = Look(src.Sample(linearClamp, uv).rgb);
    return float4(c, EdgeAlpha(uv));  // blended over the surround (and the glow) by the blend state
}
// Phase 10: the HUD drawn once per frame (premultiplied alpha, over transparent black), shifted sideways for each eye to
// put it at its depth, with the same picture options and soft edges as the stage.
Texture2D hudTex : register(t3);
float4 hudps(float4 pos : SV_Position, float2 uv : TEXCOORD0) : SV_Target {
    float2 h = float2(uv.x - hud.x, hud.y > 0.5 ? 1 - uv.y : uv.y);  // the eyes arrive flipped (FlipY), the HUD not
    if (h.x < 0 || h.x > 1) return 0;
    float4 c = hudTex.Sample(linearClamp, h);
    if (c.a < 0.002) return 0;
    float3 straight = Look(saturate(c.rgb / c.a));
    float k = EdgeAlpha(uv);
    return float4(straight * c.a * k, c.a * k);
}
)";

static bool CreateStagePass() {
    if (g_stageVs) return true;  // kept across VR off and on
    if (!g_compile || !g_passState) { Log("in-eye stage off: no shader compiler or context state, quads are used"); return false; }
    ID3DBlob* vsBlob = nullptr; ID3DBlob* psBlob = nullptr; ID3DBlob* err = nullptr;
    size_t len = strlen(g_stageShader);
    if (FAILED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "vs", "vs_5_0", 0, 0, &vsBlob, &err)) ||
        FAILED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "ps", "ps_5_0", 0, 0, &psBlob, &err))) {
        Log("in-eye stage off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
        return false;
    }
    g_dev->CreateVertexShader(vsBlob->GetBufferPointer(), vsBlob->GetBufferSize(), nullptr, &g_stageVs);
    g_dev->CreatePixelShader(psBlob->GetBufferPointer(), psBlob->GetBufferSize(), nullptr, &g_stagePs);
    ID3DBlob* floorBlob = nullptr;
    if (SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "floorps", "ps_5_0", 0, 0, &floorBlob, &err)))
        g_dev->CreatePixelShader(floorBlob->GetBufferPointer(), floorBlob->GetBufferSize(), nullptr, &g_floorPs);
    else Log("virtual room off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
    ID3DBlob* wallBlob = nullptr; ID3DBlob* pvsBlob = nullptr; ID3DBlob* ppsBlob = nullptr; ID3DBlob* hazeBlob = nullptr;
    if (SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "hazeps", "ps_5_0", 0, 0, &hazeBlob, &err)))
        g_dev->CreatePixelShader(hazeBlob->GetBufferPointer(), hazeBlob->GetBufferSize(), nullptr, &g_hazePs);
    else Log("mist off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
    if (SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "wallps", "ps_5_0", 0, 0, &wallBlob, &err)))
        g_dev->CreatePixelShader(wallBlob->GetBufferPointer(), wallBlob->GetBufferSize(), nullptr, &g_wallPs);
    else Log("room walls off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
    if (SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "pvs", "vs_5_0", 0, 0, &pvsBlob, &err)) &&
        SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "pps", "ps_5_0", 0, 0, &ppsBlob, &err))) {
        g_dev->CreateVertexShader(pvsBlob->GetBufferPointer(), pvsBlob->GetBufferSize(), nullptr, &g_partVs);
        g_dev->CreatePixelShader(ppsBlob->GetBufferPointer(), ppsBlob->GetBufferSize(), nullptr, &g_partPs);
        D3D11_BUFFER_DESC pb{};
        pb.ByteWidth = sizeof(float) * 4 * (6 * kPartsPerDraw + 2 * kPartsPerDraw + 1);
        pb.Usage = D3D11_USAGE_DEFAULT;
        pb.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        g_dev->CreateBuffer(&pb, nullptr, &g_partCb);
    }
    else Log("dust off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
    ID3DBlob* glowBlob = nullptr;
    if (SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "glowps", "ps_5_0", 0, 0, &glowBlob, &err)))
        g_dev->CreatePixelShader(glowBlob->GetBufferPointer(), glowBlob->GetBufferSize(), nullptr, &g_glowPs);
    else Log("ambient light off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
    D3D11_BLEND_DESC bd{};
    bd.RenderTarget[0].BlendEnable = TRUE;
    bd.RenderTarget[0].SrcBlend = D3D11_BLEND_SRC_ALPHA;
    bd.RenderTarget[0].DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
    bd.RenderTarget[0].BlendOp = D3D11_BLEND_OP_ADD;
    bd.RenderTarget[0].SrcBlendAlpha = D3D11_BLEND_ONE;
    bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA;
    bd.RenderTarget[0].BlendOpAlpha = D3D11_BLEND_OP_ADD;
    bd.RenderTarget[0].RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_ALL;
    g_dev->CreateBlendState(&bd, &g_blendOver);
    bd.RenderTarget[0].SrcBlend = D3D11_BLEND_ONE;
    bd.RenderTarget[0].DestBlend = D3D11_BLEND_ONE;
    bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_ONE;
    g_dev->CreateBlendState(&bd, &g_blendAdd);
    bd.RenderTarget[0].SrcBlend = D3D11_BLEND_ONE;
    bd.RenderTarget[0].DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
    bd.RenderTarget[0].DestBlendAlpha = D3D11_BLEND_INV_SRC_ALPHA;
    g_dev->CreateBlendState(&bd, &g_blendPremul);
    ID3DBlob* hudBlob = nullptr;
    if (SUCCEEDED(g_compile(g_stageShader, len, "stage", nullptr, nullptr, "hudps", "ps_5_0", 0, 0, &hudBlob, &err)))
        g_dev->CreatePixelShader(hudBlob->GetBufferPointer(), hudBlob->GetBufferSize(), nullptr, &g_hudPs);
    else Log("shared HUD off: shader error %s", err ? (const char*)err->GetBufferPointer() : "unknown");
    D3D11_BUFFER_DESC cb{};
    cb.ByteWidth = sizeof(float) * 4 * (2 * (kCols + 1) + kExtra);
    cb.Usage = D3D11_USAGE_DEFAULT;
    cb.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
    g_dev->CreateBuffer(&cb, nullptr, &g_stageCb);
    D3D11_SAMPLER_DESC sd{};
    sd.Filter = D3D11_FILTER_MIN_MAG_MIP_LINEAR;
    sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_CLAMP;
    sd.MaxLOD = D3D11_FLOAT32_MAX;
    g_dev->CreateSamplerState(&sd, &g_linear);
    sd.AddressU = sd.AddressV = sd.AddressW = D3D11_TEXTURE_ADDRESS_WRAP;
    g_dev->CreateSamplerState(&sd, &g_wrap);
    {
        // The mist's noise: fixed random bytes (same every run).
        unsigned char noise[64 * 64];
        unsigned int seed = 12345;
        for (auto& v : noise) { seed = seed * 1664525u + 1013904223u; v = (unsigned char)(seed >> 24); }
        D3D11_TEXTURE2D_DESC nd{};
        nd.Width = nd.Height = 64;
        nd.MipLevels = nd.ArraySize = 1;
        nd.Format = DXGI_FORMAT_R8_UNORM;
        nd.SampleDesc.Count = 1;
        nd.Usage = D3D11_USAGE_IMMUTABLE;
        nd.BindFlags = D3D11_BIND_SHADER_RESOURCE;
        D3D11_SUBRESOURCE_DATA init{noise, 64, 0};
        ID3D11Texture2D* nt = nullptr;
        if (SUCCEEDED(g_dev->CreateTexture2D(&nd, &init, &nt))) { g_dev->CreateShaderResourceView(nt, nullptr, &g_noiseSrv); nt->Release(); }
        if (!g_noiseSrv || !g_wrap) Log("mist off: no noise texture");
    }
    D3D11_RASTERIZER_DESC rd{};
    rd.FillMode = D3D11_FILL_SOLID;
    rd.CullMode = D3D11_CULL_NONE;
    rd.DepthClipEnable = TRUE;
    g_dev->CreateRasterizerState(&rd, &g_noCull);
    return g_stageVs && g_stagePs && g_stageCb && g_linear && g_noCull && g_blendOver;
}

static bool CreateProjectionSwapchains() {
    if (g_recW <= 0 || g_recH <= 0) { Log("in-eye stage off: the runtime gave no eye size, quads are used"); return false; }
    g_projW = g_recW;
    g_projH = g_recH;
    for (int e = 0; e < 2; e++) {
        XrSwapchainCreateInfo c{XR_TYPE_SWAPCHAIN_CREATE_INFO};
        c.usageFlags = XR_SWAPCHAIN_USAGE_COLOR_ATTACHMENT_BIT;
        c.format = g_format;
        c.sampleCount = 1;
        c.width = g_projW;
        c.height = g_projH;
        c.faceCount = c.arraySize = c.mipCount = 1;
        XRCHECK(p_createSwap(g_sess, &c, &g_proj[e].handle));
        uint32_t ic = 0;
        XRCHECK(p_enumImages(g_proj[e].handle, 0, &ic, nullptr));
        g_proj[e].images.assign(ic, XrSwapchainImageD3D11KHR{XR_TYPE_SWAPCHAIN_IMAGE_D3D11_KHR});
        XRCHECK(p_enumImages(g_proj[e].handle, ic, &ic, (XrSwapchainImageBaseHeader*)g_proj[e].images.data()));
        g_projRtv[e].assign(ic, nullptr);
    }
    Log("in-eye stage ready: eye views %dx%d, %zu images per eye", g_projW, g_projH, g_proj[0].images.size());
    return true;
}

static bool SeeThrough() { return g_surround == 2 && (g_canAlphaBlend || g_canAdditive); }
static void SurroundColour(float out[4]) {
    out[0] = 0; out[1] = g_surround == 1 ? 1.0f : 0; out[2] = 0; out[3] = SeeThrough() ? 0 : 1.0f;
}

// The 16x16 backdrop, made on first use. It is cleared every frame, so a change of Surround shows at once.
static bool EnsureBackdrop() {
    if (g_backdrop.handle) return true;
    XrSwapchainCreateInfo c{XR_TYPE_SWAPCHAIN_CREATE_INFO};
    c.usageFlags = XR_SWAPCHAIN_USAGE_COLOR_ATTACHMENT_BIT | XR_SWAPCHAIN_USAGE_TRANSFER_DST_BIT;
    c.format = g_format;
    c.sampleCount = 1;
    c.width = c.height = 16;
    c.faceCount = c.arraySize = c.mipCount = 1;
    uint32_t ic = 0;
    if (XR_SUCCEEDED(p_createSwap(g_sess, &c, &g_backdrop.handle)) && XR_SUCCEEDED(p_enumImages(g_backdrop.handle, 0, &ic, nullptr))) {
        g_backdrop.images.assign(ic, XrSwapchainImageD3D11KHR{XR_TYPE_SWAPCHAIN_IMAGE_D3D11_KHR});
        p_enumImages(g_backdrop.handle, ic, &ic, (XrSwapchainImageBaseHeader*)g_backdrop.images.data());
        Log("surround backdrop ready, %u images", ic);
        return true;
    }
    Log("no surround backdrop: Green around the panels is not available");
    g_backdrop.handle = XR_NULL_HANDLE;
    return false;
}

static bool EnsureProjection() {
    if (g_projState == 0) {
        g_projState = (CreateStagePass() && CreateProjectionSwapchains()) ? 1 : -1;
        if (g_projState < 0) g_projW = 0;
    }
    return g_projState == 1;
}

struct V3 { float x, y, z; };
static V3 Rotate(const XrQuaternionf& q, V3 v) {
    // v + w t + u x t, with t = 2 (u x v) and u = (x, y, z)
    V3 t{2 * (q.y * v.z - q.z * v.y), 2 * (q.z * v.x - q.x * v.z), 2 * (q.x * v.y - q.y * v.x)};
    return {v.x + q.w * t.x + (q.y * t.z - q.z * t.y), v.y + q.w * t.y + (q.z * t.x - q.x * t.z), v.z + q.w * t.z + (q.x * t.y - q.y * t.x)};
}

// The stage mesh in the eye's clip space: room -> eye (inverse of the located eye pose) -> the eye's lens.
// Column c has its top point at out[8c] and its bottom one at out[8c + 4]. With curvature the columns lie on a cylinder
// around a vertical axis in front of the stage (radius given by the plugin), so the sides come towards the player.
static void StageMesh(const XrPosef& eye, const XrFovf& fov, float* out, float scaleX, float scaleY) {
    XrQuaternionf stageTurn{g_stageQx, g_stage[5], g_stageQz, g_stage[6]};
    XrQuaternionf inv{-eye.orientation.x, -eye.orientation.y, -eye.orientation.z, eye.orientation.w};
    float hw = g_stage[3] * 0.5f * scaleX, hh = g_stage[4] * 0.5f * scaleY;
    float radius = g_curve;  // metres, 0 = flat (the same for both eyes)
    float l = tanf(fov.angleLeft), r = tanf(fov.angleRight), u = tanf(fov.angleUp), d = tanf(fov.angleDown);
    const float n = 0.05f, f = 100.0f;
    for (int i = 0; i < 2 * (kCols + 1); i++) {
        int col = i >> 1;
        float x = -hw + 2 * hw * col / kCols, z = 0;
        if (radius > 0) {
            float phi = x / radius;  // arc length stays the width, so the picture keeps its size
            x = radius * sinf(phi);
            z = radius * (1 - cosf(phi));
        }
        V3 local{x, (i & 1) ? -hh : hh, z};
        V3 w = Rotate(stageTurn, local);
        V3 rel{g_stage[0] + w.x - eye.position.x, g_stage[1] + w.y - eye.position.y, g_stage[2] + w.z - eye.position.z};
        V3 v = Rotate(inv, rel);  // eye space: x right, y up, looking down -z
        out[i * 4 + 0] = (2 * v.x + (l + r) * v.z) / (r - l);
        out[i * 4 + 1] = (2 * v.y + (u + d) * v.z) / (u - d);
        out[i * 4 + 2] = (f / (f - n)) * -v.z - f * n / (f - n);
        out[i * 4 + 3] = -v.z;
    }
}

// A flat surface of the room in the eye's clip space, as a strip of columns like the stage: point = o + U * column + V * row
// (floor frame). Row 0 / column 0 is the corner o.
static void Project(const XrPosef& eye, const XrFovf& fov, V3 local, float* out);
static void SurfaceMesh(const XrPosef& eye, const XrFovf& fov, float* out, V3 o, V3 U, V3 V) {
    for (int i = 0; i < 2 * (kCols + 1); i++) {
        float c = (float)(i >> 1) / kCols, rw = (float)(i & 1);
        Project(eye, fov, V3{o.x + U.x * c + V.x * rw, o.y + U.y * c + V.y * rw, o.z + U.z * c + V.z * rw}, out + i * 4);
    }
}

// The floor in the eye's clip space, as a strip of columns like the stage (row 0 the far end, row 1 the near end).
static void FloorMesh(const XrPosef& eye, const XrFovf& fov, float* out) {
    float front = g_roomDist + 3;
    SurfaceMesh(eye, fov, out, V3{-kFloorW * 0.5f, 0, -kFloorBack}, V3{kFloorW, 0, 0}, V3{0, 0, front + kFloorBack});
}

// A point of the room (floor frame) in eye space: x right, y up, looking down -z.
static V3 ToEye(const XrPosef& eye, V3 local) {
    XrQuaternionf turn{0, g_floor[3], 0, g_floor[4]};
    XrQuaternionf inv{-eye.orientation.x, -eye.orientation.y, -eye.orientation.z, eye.orientation.w};
    V3 w = Rotate(turn, local);
    V3 rel{g_floor[0] + w.x - eye.position.x, g_floor[1] + w.y - eye.position.y, g_floor[2] + w.z - eye.position.z};
    return Rotate(inv, rel);
}

// An eye-space point through the eye's lens into clip space.
static void Lens(const XrFovf& fov, V3 v, float* out) {
    float l = tanf(fov.angleLeft), r = tanf(fov.angleRight), u = tanf(fov.angleUp), d = tanf(fov.angleDown);
    const float n = 0.05f, f = 100.0f;
    out[0] = (2 * v.x + (l + r) * v.z) / (r - l);
    out[1] = (2 * v.y + (u + d) * v.z) / (u - d);
    out[2] = (f / (f - n)) * -v.z - f * n / (f - n);
    out[3] = -v.z;
}

static void Project(const XrPosef& eye, const XrFovf& fov, V3 local, float* out) { Lens(fov, ToEye(eye, local), out); }

// Dust motes floating in the room. Positions are fractions of a volume plus a slow drift, so they follow the stage size and
// distance. They rise slowly and come back from below, fading in and out. Each mote takes the light of the nearest point of
// the picture, fading with its distance to the stage; the ones very close to the eye are drawn larger and dimmer, as if out
// of focus (bokeh). A sudden brightening of the picture makes them flare for a moment.
static float g_partBase[kParts][4];
static bool g_partInit;
static double g_partTime;
static float g_partSize = 1, g_partSpeed = 1, g_partSpread = 0, g_bokeh = 0.6f, g_flashAmount = 0.5f;
static int g_partCount = 60;
static float g_pulse, g_lumSlow = -1;
static float g_avg[3] = {0.2f, 0.2f, 0.2f};  // average colour of the picture (for the themes)
static ID3D11Texture2D* g_lumStaging[2];
static unsigned g_lumFrame;
static float Fract(float x) { return x - floorf(x); }

// Average brightness of the picture: its 1x1 mip level, read back one frame late (two staging textures, never waits).
static void UpdatePulse(int topMip, float dt) {
    for (int i = 0; i < 2; i++)
        if (!g_lumStaging[i]) {
            D3D11_TEXTURE2D_DESC td{};
            td.Width = td.Height = 1; td.MipLevels = 1; td.ArraySize = 1;
            td.Format = DXGI_FORMAT_R8G8B8A8_TYPELESS; td.SampleDesc.Count = 1;
            td.Usage = D3D11_USAGE_STAGING; td.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
            if (FAILED(g_dev->CreateTexture2D(&td, nullptr, &g_lumStaging[i]))) return;
        }
    int w = g_lumFrame & 1;
    g_lumFrame++;
    g_ctx->CopySubresourceRegion(g_lumStaging[w], 0, 0, 0, 0, g_glowTex[0], topMip, nullptr);
    D3D11_MAPPED_SUBRESOURCE m{};
    float target = 0;
    if (g_lumFrame > 1 && SUCCEEDED(g_ctx->Map(g_lumStaging[w ^ 1], 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &m))) {
        const unsigned char* p = (const unsigned char*)m.pData;
        float lum = (0.3f * p[0] + 0.6f * p[1] + 0.1f * p[2]) / 255.0f;
        for (int k = 0; k < 3; k++) g_avg[k] = p[k] / 255.0f;
        g_ctx->Unmap(g_lumStaging[w ^ 1], 0);
        if (g_lumSlow < 0) g_lumSlow = lum;
        target = fminf(fmaxf((lum - g_lumSlow - 0.02f) / fmaxf(g_lumSlow, 0.08f) * 1.5f, 0.0f), 1.0f);
        g_lumSlow += (lum - g_lumSlow) * fminf(1.0f, dt / 1.2f);
    }
    g_pulse = fmaxf(target, g_pulse - dt * 2.5f);
}

// Where the light of the picture comes from, for the depth shadow: a small mip level of the left eye (16 pixels across at
// most), read back one frame late like the brightness. The pixels brighter than the average pull the centre: its offset
// from the middle of the picture (x to the right, y up, -0.5 to 0.5) and how much brighter they are than the average.
static volatile bool g_lightWanted;
static float g_light[3];
static ID3D11Texture2D* g_lightStaging[2];
static int g_lightW, g_lightH;
static unsigned g_lightFrame;

static void UpdateLight() {
    if (!g_glowTex[0] || g_glowMips <= 0) return;
    int mip = 0;
    while ((g_w >> mip) > 16 && mip < g_glowMips) mip++;
    int w = g_w >> mip, h = g_h >> mip;
    if (w < 1) w = 1;
    if (h < 1) h = 1;
    if (w != g_lightW || h != g_lightH || !g_lightStaging[0] || !g_lightStaging[1]) {
        for (auto& t : g_lightStaging) if (t) { t->Release(); t = nullptr; }
        D3D11_TEXTURE2D_DESC td{};
        td.Width = (UINT)w; td.Height = (UINT)h; td.MipLevels = 1; td.ArraySize = 1;
        td.Format = DXGI_FORMAT_R8G8B8A8_TYPELESS; td.SampleDesc.Count = 1;
        td.Usage = D3D11_USAGE_STAGING; td.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        for (auto& t : g_lightStaging)
            if (FAILED(g_dev->CreateTexture2D(&td, nullptr, &t))) { t = nullptr; return; }
        g_lightW = w; g_lightH = h; g_lightFrame = 0;
    }
    int k = g_lightFrame & 1;
    g_lightFrame++;
    g_ctx->CopySubresourceRegion(g_lightStaging[k], 0, 0, 0, 0, g_glowTex[0], (UINT)mip, nullptr);
    D3D11_MAPPED_SUBRESOURCE m{};
    if (g_lightFrame < 2 || FAILED(g_ctx->Map(g_lightStaging[k ^ 1], 0, D3D11_MAP_READ, D3D11_MAP_FLAG_DO_NOT_WAIT, &m))) return;
    static float lum[64 * 64];
    int n = w * h;
    if (n > 64 * 64) { g_ctx->Unmap(g_lightStaging[k ^ 1], 0); return; }
    float mean = 0;
    for (int y = 0; y < h; y++) {
        const unsigned char* row = (const unsigned char*)m.pData + (size_t)y * m.RowPitch;
        for (int x = 0; x < w; x++) {
            const unsigned char* p = row + 4 * x;
            float l = (0.3f * p[0] + 0.6f * p[1] + 0.1f * p[2]) / 255.0f;
            lum[y * w + x] = l;
            mean += l;
        }
    }
    g_ctx->Unmap(g_lightStaging[k ^ 1], 0);
    mean /= (float)n;
    float sum = 0, sx = 0, sy = 0;
    for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++) {
            float wgt = lum[y * w + x] - mean;
            if (wgt <= 0) continue;
            if (x < 0.35f * w && y < 0.3f * h) continue;  // the HUD corner (masks and silk are bright but give no light)
            sum += wgt;
            sx += wgt * ((x + 0.5f) / w - 0.5f);
            sy += wgt * (0.5f - (y + 0.5f) / h);  // row 0 is the top of the picture
        }
    if (sum < 1e-5f) { g_light[0] = g_light[1] = g_light[2] = 0; return; }
    g_light[0] = sx / sum;
    g_light[1] = sy / sum;
    g_light[2] = sum / n / fmaxf(mean, 0.05f);
}

// Ideas 3: the motes move once per frame (not per eye). Each one keeps its rise phase and a push from the head, so speeds
// and themes can change without the motes jumping.
static float g_pY[kParts], g_pOff[kParts][3], g_pPos[kParts][3], g_pBright[kParts];
static float g_theme[4] = {1, 0, 0, 0};  // dust, embers, snow or ash, spores
static float g_themed = 0, g_headReact = 0;
static float g_emissive[3];
static V3 g_lastHead;
static bool g_haveHead;

static void SimulateDust(const PendingFrame& f, float dt) {
    if (!g_partInit) {
        unsigned s = 12345;
        for (int i = 0; i < kParts; i++) {
            for (int k = 0; k < 4; k++) { s = s * 1664525u + 1013904223u; g_partBase[i][k] = (s >> 8) / 16777216.0f; }
            g_pY[i] = g_partBase[i][1];
        }
        g_partInit = true;
    }
    if (dt <= 0 || dt > 0.25f) dt = 1.0f / 90;
    float W = g_stage[3], H = g_stage[4], bottom = g_floor[5], t = (float)g_partTime * g_partSpeed, sp = g_partSpread;
    // The volume: in front of the stage, or (reach 100%) the whole room: 4 m to the sides, 1.5 m above the stage and 3 m
    // behind the player.
    float x0 = -W * 0.55f - sp * 4.0f, x1 = W * 0.55f + sp * 4.0f;
    float y0 = (bottom - 0.2f) * (1 - sp) + 0.1f * sp, y1 = bottom + H + 0.2f + sp * 1.5f;
    float z0 = 0.15f, z1 = fmaxf(0.35f, g_roomDist - 0.4f + sp * 3.0f);

    // Theme from the average colour of the picture: warm and saturated -> embers, cold or pale -> snow/ash, green -> spores.
    float r = g_avg[0], g = g_avg[1], b = g_avg[2];
    float mx = fmaxf(r, fmaxf(g, b)), mn = fminf(r, fminf(g, b)), sat = (mx - mn) / fmaxf(mx, 0.01f), lum = 0.3f * r + 0.6f * g + 0.1f * b;
    float want[4] = {0, 0, 0, 0};
    if (r >= mx && r > g * 1.15f && sat > 0.25f) want[1] = fminf(1.0f, sat * 1.5f);
    else if (g >= mx && sat > 0.2f) want[3] = fminf(1.0f, sat * 1.5f);
    else if ((b >= mx && sat > 0.15f) || (lum > 0.5f && sat < 0.2f)) want[2] = fminf(1.0f, 0.5f + sat);
    for (int k = 1; k < 4; k++) want[k] *= g_themed;
    want[0] = fmaxf(0.0f, 1 - want[1] - want[2] - want[3]);
    float follow = fminf(1.0f, dt / 3.0f);
    for (int k = 0; k < 4; k++) g_theme[k] += (want[k] - g_theme[k]) * follow;
    const float* w = g_theme;
    g_emissive[0] = 0.25f * w[1] + 0.05f * w[2] + 0.04f * w[3];
    g_emissive[1] = 0.10f * w[1] + 0.055f * w[2] + 0.08f * w[3];
    g_emissive[2] = 0.02f * w[1] + 0.06f * w[2] + 0.03f * w[3];

    // The head in the floor frame and its speed.
    XrQuaternionf invTurn{0, -g_floor[3], 0, g_floor[4]};
    V3 hw{(f.pose[0].position.x + f.pose[1].position.x) * 0.5f - g_floor[0], (f.pose[0].position.y + f.pose[1].position.y) * 0.5f - g_floor[1],
          (f.pose[0].position.z + f.pose[1].position.z) * 0.5f - g_floor[2]};
    V3 head = Rotate(invTurn, hw), vel{0, 0, 0};
    if (g_haveHead && f.viewsValid) vel = V3{(head.x - g_lastHead.x) / dt, (head.y - g_lastHead.y) / dt, (head.z - g_lastHead.z) / dt};
    float speed = sqrtf(vel.x * vel.x + vel.y * vel.y + vel.z * vel.z);
    if (speed > 5) { vel = V3{0, 0, 0}; speed = 0; }  // a recentre or a lost frame, not a movement
    g_lastHead = head; g_haveHead = f.viewsValid;
    float relax = expf(-dt / 2.5f);

    for (int i = 0; i < kParts; i++) {
        const float* bb = g_partBase[i];
        float seed = bb[3];
        float vy = g_partSpeed * (w[0] * 0.006f * (0.5f + seed) + w[1] * 0.05f * (0.6f + seed) - w[2] * 0.02f * (0.6f + seed) + w[3] * 0.002f);
        g_pY[i] = Fract(g_pY[i] + dt * vy);
        float fy = g_pY[i];
        float wob = 0.012f + 0.03f * w[3] + 0.02f * w[2];
        V3 p{x0 + (x1 - x0) * Fract(bb[0] + wob * sinf(t * 0.13f + seed * 6.0f)),
             y0 + (y1 - y0) * fy,
             z0 + (z1 - z0) * Fract(bb[2] + wob * sinf(t * 0.11f + seed * 9.0f))};
        float* o = g_pOff[i];
        if (g_headReact > 0 && speed > 0.15f) {
            // Pushed away from the head and dragged along with it, only close to it.
            float dx = p.x + o[0] - head.x, dy = p.y + o[1] - head.y, dz = p.z + o[2] - head.z;
            float d = sqrtf(dx * dx + dy * dy + dz * dz) + 0.001f;
            float k = g_headReact * expf(-d / 0.4f) * dt;
            o[0] += (dx / d * speed * 1.2f + vel.x * 0.6f) * k;
            o[1] += (dy / d * speed * 1.2f + vel.y * 0.6f) * k;
            o[2] += (dz / d * speed * 1.2f + vel.z * 0.6f) * k;
        }
        for (int k = 0; k < 3; k++) o[k] *= relax;
        g_pPos[i][0] = p.x + o[0]; g_pPos[i][1] = p.y + o[1]; g_pPos[i][2] = p.z + o[2];
        float flicker = 1 + w[1] * 0.6f * sinf((float)g_partTime * 7.0f + seed * 40.0f);
        g_pBright[i] = (0.5f + 0.5f * seed) * sinf(3.14159f * fy) * flicker;
    }
}

static void DustBatch(const XrPosef& eye, const XrFovf& fov, int first, float* out) {
    float W = g_stage[3], H = g_stage[4], bottom = g_floor[5];
    float falloff = 1.2f + 2.5f * g_partSpread;
    float flare = 1 + g_pulse * 3 * g_flashAmount;
    float* info = out + 4 * 6 * kPartsPerDraw;
    for (int j = 0; j < kPartsPerDraw; j++) {
        int i = first + j;
        float seed = g_partBase[i][3];
        V3 p{g_pPos[i][0], g_pPos[i][1], g_pPos[i][2]};
        V3 v = ToEye(eye, p);
        float dEye = sqrtf(v.x * v.x + v.y * v.y + v.z * v.z);
        // Out of focus when closer than 60 cm: up to 4 times larger and dimmer (the same light spread over more area).
        float blur = fminf(fmaxf((0.6f - dEye) / 0.45f, 0.0f), 1.0f) * g_bokeh;
        float grow = 1 + 3 * blur;
        float s = (0.006f + 0.008f * seed) * g_partSize * grow;
        for (int k = 0; k < 6; k++) {
            float cx = (k == 1 || k == 3 || k == 4) ? 1.0f : -1.0f, cy = (k == 2 || k == 4 || k == 5) ? 1.0f : -1.0f;
            float* o = out + 4 * (6 * j + k);
            if (v.z > -0.1f) { o[0] = o[1] = o[2] = o[3] = 0; continue; }  // behind or at the eye
            Lens(fov, V3{v.x + cx * s, v.y + cy * s, v.z}, o);
        }
        // Light from the nearest point of the picture, weaker the further the mote is from the stage.
        float qx = fminf(fmaxf(p.x, -W * 0.5f), W * 0.5f), qy = fminf(fmaxf(p.y, bottom), bottom + H);
        float dx = p.x - qx, dy = p.y - qy, dStage = sqrtf(dx * dx + dy * dy + p.z * p.z * 0.25f);
        info[4 * j + 0] = qx / W + 0.5f;
        info[4 * j + 1] = 1 - (qy - bottom) / H;
        info[4 * j + 2] = g_particles * g_pBright[i] * expf(-dStage / falloff) * flare / (grow * sqrtf(grow));
        info[4 * j + 3] = blur;
        float* pc = info + 4 * kPartsPerDraw + 4 * j;
        pc[0] = g_emissive[0]; pc[1] = g_emissive[1]; pc[2] = g_emissive[2]; pc[3] = 1;
    }
}

// Ideas 3: bursts from game events (a hit, damage, healing, an item, a bench). They start on the stage where it happened and
// fly out towards the player: sparks fast and falling, the others slow and rising. Each has its own glow colour.
static const int kBursts = 160;
struct Spark { float p[3], v[3], age, life, size, bright, u, v2, col[3], take; bool alive; };
static Spark g_sparks[kBursts];
static int g_nextSpark;
static volatile float g_sparkAmount = 0.6f, g_burstAmount = 0.6f;
static unsigned g_sparkRand = 777;
static float Rnd() { g_sparkRand = g_sparkRand * 1664525u + 1013904223u; return (g_sparkRand >> 8) / 16777216.0f; }
static CRITICAL_SECTION g_sparkLock;
static bool g_sparkLockInit;
struct BurstReq { float u, v, strength; int kind; };
static BurstReq g_burstQueue[32];
static int g_burstQueued;

// kind: 0 hit on an enemy, 1 damage to the player, 2 healing, 3 item, 4 bench.
static void SpawnBurst(const BurstReq& r) {
    float amount = r.kind <= 1 ? g_sparkAmount : g_burstAmount;
    if (amount <= 0.001f) return;
    static const float colours[5][3] = {{1.0f, 0.85f, 0.6f}, {1.0f, 0.25f, 0.18f}, {0.85f, 0.9f, 1.0f}, {1.0f, 0.8f, 0.3f}, {1.0f, 0.6f, 0.3f}};
    int count = r.kind == 0 ? 20 : r.kind == 1 ? 32 : r.kind == 4 ? 36 : 28;
    static int logged;
    if (logged < 5) { logged++; Log("burst %d at %.2f, %.2f (x%.1f)", r.kind, r.u, r.v, amount); }
    float W = g_stage[3], H = g_stage[4], bottom = g_floor[5];
    bool fast = r.kind <= 1;
    for (int n = 0; n < count; n++) {
        Spark& s = g_sparks[g_nextSpark];
        g_nextSpark = (g_nextSpark + 1) % kBursts;
        s.p[0] = (r.u - 0.5f) * W; s.p[1] = bottom + (1 - r.v) * H; s.p[2] = 0.03f;
        if (fast) {
            s.v[0] = (Rnd() - 0.5f) * 1.8f; s.v[1] = (Rnd() - 0.3f) * 1.6f; s.v[2] = 0.8f + Rnd() * 1.2f;
            s.life = 0.6f + Rnd() * 0.6f; s.size = 0.010f + Rnd() * 0.010f;
        } else {
            s.v[0] = (Rnd() - 0.5f) * 0.5f; s.v[1] = 0.25f + Rnd() * 0.5f; s.v[2] = 0.2f + Rnd() * 0.45f;
            s.life = 1.4f + Rnd() * 1.0f; s.size = 0.012f + Rnd() * 0.012f;
        }
        s.age = 0; s.bright = amount * r.strength * (0.7f + 0.3f * Rnd());
        s.u = r.u; s.v2 = r.v;
        for (int k = 0; k < 3; k++) s.col[k] = colours[r.kind][k] * (fast ? 0.9f : 0.6f);
        s.take = fast ? 0.4f : 0.2f;
        s.alive = true;
    }
}

static bool SimulateSparks(float dt) {
    if (g_sparkLockInit) {
        EnterCriticalSection(&g_sparkLock);
        for (int i = 0; i < g_burstQueued; i++) SpawnBurst(g_burstQueue[i]);
        g_burstQueued = 0;
        LeaveCriticalSection(&g_sparkLock);
    }
    bool any = false;
    float drag = expf(-dt * 1.2f);
    for (Spark& s : g_sparks) {
        if (!s.alive) continue;
        s.age += dt;
        if (s.age >= s.life) { s.alive = false; continue; }
        bool fast = s.take > 0.3f;
        s.v[1] += (fast ? -1.5f : 0.15f) * dt;
        for (int k = 0; k < 3; k++) { s.v[k] *= drag; s.p[k] += s.v[k] * dt; }
        any = true;
    }
    return any;
}

// Fills one batch of 20 sparks (alive or not: the dead ones are left empty). Returns how many were alive.
static int SparkBatch(const XrPosef& eye, const XrFovf& fov, int first, float* out) {
    float* info = out + 4 * 6 * kPartsPerDraw;
    float* pcol = info + 4 * kPartsPerDraw;
    int alive = 0;
    for (int j = 0; j < kPartsPerDraw; j++) {
        Spark& s = g_sparks[first + j];
        float* o0 = out + 4 * 6 * j;
        V3 v = ToEye(eye, V3{s.p[0], s.p[1], s.p[2]});
        if (!s.alive || v.z > -0.1f) { for (int k = 0; k < 24; k++) o0[k] = 0; info[4 * j + 2] = 0; continue; }
        alive++;
        float dEye = sqrtf(v.x * v.x + v.y * v.y + v.z * v.z);
        float blur = fminf(fmaxf((0.6f - dEye) / 0.45f, 0.0f), 1.0f) * g_bokeh;
        float grow = 1 + 3 * blur, sz = s.size * grow;
        for (int k = 0; k < 6; k++) {
            float cx = (k == 1 || k == 3 || k == 4) ? 1.0f : -1.0f, cy = (k == 2 || k == 4 || k == 5) ? 1.0f : -1.0f;
            Lens(fov, V3{v.x + cx * sz, v.y + cy * sz, v.z}, o0 + 4 * k);
        }
        float left = 1 - s.age / s.life;
        info[4 * j + 0] = s.u; info[4 * j + 1] = s.v2;
        info[4 * j + 2] = s.bright * left * sqrtf(left) / (grow * sqrtf(grow));
        info[4 * j + 3] = blur;
        pcol[4 * j + 0] = s.col[0]; pcol[4 * j + 1] = s.col[1]; pcol[4 * j + 2] = s.col[2]; pcol[4 * j + 3] = s.take;
    }
    return alive;
}

// Draws the eye image onto the stage inside the eye's full view and fills one projection view. The pose and lens are
// the ones this eye image was rendered from, so the runtime's correction for late head motion matches the picture.
static bool DrawEye(int e, ID3D11Texture2D* src, const PendingFrame& f, XrCompositionLayerProjectionView& view) {
    D3D11_TEXTURE2D_DESC td;
    if (!src) { Log("eye %d has no texture this frame", e); return false; }
    src->GetDesc(&td);
    if ((int)td.Width != g_w || (int)td.Height != g_h) { Log("eye %d texture is %ux%u, expected %dx%d", e, td.Width, td.Height, g_w, g_h); return false; }
    uint32_t idx = 0;
    XrResult r = p_acquire(g_proj[e].handle, nullptr, &idx);
    if (XR_FAILED(r)) { Log("acquire failed: %d", (int)r); return false; }
    XrSwapchainImageWaitInfo wi{XR_TYPE_SWAPCHAIN_IMAGE_WAIT_INFO};
    wi.timeout = 100000000;  // 100 ms
    double w0 = QpcMs();
    r = p_waitImage(g_proj[e].handle, &wi);
    g_cpuWaitImageMs += QpcMs() - w0;
    if (r != XR_SUCCESS) { Log("wait image: %d", (int)r); if (XR_FAILED(r)) { p_release(g_proj[e].handle, nullptr); return false; } }
    const int mk = 10 + e * 10;
    GpuMark(mk);

    ID3D11Texture2D* image = Sharpen(e, src);
    GpuMark(mk + 1);
    bool srgb = g_format == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB;
    // Read and written with the same encoding, so the bytes reaching the headset are the ones the quads carried.
    ID3D11RenderTargetView*& rtv = g_projRtv[e][idx];
    if (!rtv) {
        D3D11_RENDER_TARGET_VIEW_DESC rv{};
        rv.Format = srgb ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM;
        rv.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D;
        HRESULT hr = g_dev->CreateRenderTargetView(g_proj[e].images[idx].texture, &rv, &rtv);
        if (FAILED(hr)) Log("eye %d view target failed: %08lx", e, (unsigned long)hr);
    }
    ID3D11ShaderResourceView* srv = nullptr;
    bool ok = rtv && SUCCEEDED(MakeSrv(image, srgb ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM, &srv));
    if (ok) {
        static float cb[4 * (2 * (kCols + 1) + kExtra)];
        float* extra = cb + 4 * 2 * (kCols + 1);
        memset(extra, 0, sizeof(float) * 4 * kExtra);
        extra[0] = g_bright; extra[1] = g_contrast; extra[2] = g_saturation; extra[3] = g_feather;
        extra[4] = g_stage[3]; extra[5] = g_stage[4]; extra[6] = srgb ? 1.0f : 0.0f; extra[7] = (float)kCols;
        extra[40] = g_mood[0]; extra[41] = g_mood[1]; extra[42] = g_mood[2]; extra[43] = g_mood[3];
        ID3DDeviceContextState* unityState = nullptr;
        g_ctx1->SwapDeviceContextState(g_passState, &unityState);
        // Every piece of state is set here: the private state keeps whatever the last pass left in it.
        // The view outside the stage takes the Surround colour (and the ambient light, if on). The stage is blended over
        // it only where the soft edges fade; without them its edge is hard, so no pixel at its border mixes with green.
        float surround[4];
        SurroundColour(surround);
        memcpy(extra + 8, surround, sizeof(surround));
        g_ctx->ClearRenderTargetView(rtv, surround);
        // Ambient light: copy the eye image, make its small mip levels (the blur) and draw a larger mesh behind the stage.
        bool haveGlowTex = g_glowSrv[e] && g_glowMips > 0;
        bool glow = g_glow > 0.001f && g_glowPs && g_blendAdd && haveGlowTex;
        bool room = g_room != 0 && g_floorPs && haveGlowTex;
        bool dust = g_particles > 0.001f && g_partVs && g_partPs && g_partCb && g_blendAdd && haveGlowTex;
        bool haze = g_haze > 0.001f && g_hazePs && g_noiseSrv && g_wrap && haveGlowTex;
        // The mist in two halves: the part behind the stage before it, the part in front of it after it (no depth buffer).
        auto drawHaze = [&](bool front) {
            static float hcb[4 * (2 * (kCols + 1) + kExtra)];
            memcpy(hcb, cb, sizeof(hcb));
            float* hx = hcb + 4 * 2 * (kCols + 1);
            hx[12] = hx[13] = 0;
            hx[16] = g_glowSize;
            hx[20] = 2 * (g_stage[3] * 0.5f + 4.0f); hx[21] = 3.0f; hx[22] = g_roomDist + 2;  // the whole mist, for its fade
            hx[23] = g_floor[5]; hx[26] = g_glow; hx[27] = fmaxf(0.0f, (float)g_glowMips - 5.0f);
            float W = g_stage[3], halfX = W * 0.5f + 4.0f, z0 = front ? 0.0f : -3.0f, z1 = front ? g_roomDist + 2 : 0.0f;
            g_ctx->PSSetShader(g_hazePs, nullptr, 0);
            g_ctx->PSSetShaderResources(1, 1, &g_glowSrv[e]);
            g_ctx->PSSetShaderResources(2, 1, &g_noiseSrv);
            g_ctx->PSSetSamplers(1, 1, &g_wrap);
            g_ctx->OMSetBlendState(g_blendOver, nullptr, 0xffffffff);
            for (int layer = 0; layer < 3; layer++) {
                float y = 0.06f + 0.13f * layer;
                V3 o{-halfX, y, z0}, U{2 * halfX, 0, 0}, V{0, 0, z1 - z0};
                hx[28] = o.x; hx[29] = o.y; hx[30] = o.z; hx[31] = (float)layer;
                hx[32] = U.x; hx[33] = U.y; hx[34] = U.z; hx[35] = (float)g_partTime;
                hx[36] = V.x; hx[37] = V.y; hx[38] = V.z; hx[39] = g_haze;
                SurfaceMesh(f.pose[e], f.fov[e], hcb, o, U, V);
                g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, hcb, 0, 0);
                g_ctx->Draw(2 * (kCols + 1), 0);
            }
            g_ctx->PSSetShader(g_stagePs, nullptr, 0);
        };
        if (e == 0) g_partTime += f.period / 1e9;
        bool sparkTex = g_partVs && g_sparksPending;
        bool light = e == 0 && g_lightWanted && haveGlowTex;
        if (glow || room || dust || haze || sparkTex || light) {
            g_ctx->CopySubresourceRegion(g_glowTex[e], 0, 0, 0, 0, image, 0, nullptr);
            g_ctx->GenerateMips(g_glowSrv[e]);
            if (light) UpdateLight();
        }
        GpuMark(mk + 2);
        if (glow) {
            float gm = g_glowSize;
            // cbuffer after vert[]: look 0-3, size 4-7, surround 8-11, glow 12-15, glow2 16-19.
            extra[12] = gm / fmaxf(g_stage[3], 0.01f);
            extra[13] = gm / fmaxf(g_stage[4], 0.01f);
            extra[14] = g_glow;
            // Blur: a smaller mip level (from about 100 down to about 7 pixels across) and samples further apart.
            float b = fminf(fmaxf(g_glowBlur, 0.0f), 1.0f);
            extra[15] = fmaxf(0.0f, (float)g_glowMips - (5.0f + 4.0f * b));
            extra[16] = gm;
            extra[17] = 0.03f + 0.07f * b;
            extra[18] = 0.045f + 0.105f * b;
            StageMesh(f.pose[e], f.fov[e], cb, 1 + 2 * extra[12], 1 + 2 * extra[13]);
            g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, cb, 0, 0);
        }
        D3D11_VIEWPORT vp{0, 0, (float)g_projW, (float)g_projH, 0, 1};
        g_ctx->RSSetViewports(1, &vp);
        g_ctx->RSSetState(g_noCull);
        g_ctx->OMSetDepthStencilState(nullptr, 0);
        g_ctx->OMSetRenderTargets(1, &rtv, nullptr);
        g_ctx->IASetInputLayout(nullptr);
        g_ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP);
        g_ctx->VSSetShader(g_stageVs, nullptr, 0);
        g_ctx->VSSetConstantBuffers(0, 1, &g_stageCb);
        g_ctx->PSSetShader(g_stagePs, nullptr, 0);
        g_ctx->PSSetConstantBuffers(0, 1, &g_stageCb);  // the picture options and the stage size are read per pixel
        g_ctx->PSSetSamplers(0, 1, &g_linear);
        g_ctx->PSSetShaderResources(0, 1, &srv);
        if (room) {
            // The floor first (the glow and the stage go over it). Its own mesh and values in the same constant buffer.
            static float fcb[4 * (2 * (kCols + 1) + kExtra)];
            memcpy(fcb, cb, sizeof(fcb));
            float* fx = fcb + 4 * 2 * (kCols + 1);
            fx[12] = fx[13] = 0;  // glow.xy: the floor mesh is not scaled in the vertex shader
            fx[16] = g_glowSize;
            fx[20] = kFloorW; fx[21] = kFloorBack; fx[22] = g_roomDist + 3; fx[23] = g_floor[5];
            // Sharpness 0: about 50 pixels across (very blurred); 1: about 1000.
            float sharp = fminf(fmaxf(g_roomSharp, 0.0f), 1.0f);
            fx[24] = g_roomReflect; fx[25] = fmaxf(0.0f, (float)g_glowMips - (6.0f + 4.5f * sharp)); fx[26] = g_glow;
            fx[27] = fmaxf(0.0f, (float)g_glowMips - 5.0f);
            FloorMesh(f.pose[e], f.fov[e], fcb);
            g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, fcb, 0, 0);
            g_ctx->PSSetShader(g_floorPs, nullptr, 0);
            g_ctx->PSSetShaderResources(1, 1, &g_glowSrv[e]);
            g_ctx->OMSetBlendState(g_blendOver, nullptr, 0xffffffff);
            g_ctx->Draw(2 * (kCols + 1), 0);
            if (g_room == 2 && g_wallPs) {
                // Walls: behind the stage and at both sides, from the floor to a bit above the stage, lit by the picture.
                float W = g_stage[3], H = g_stage[4], bottom = g_floor[5];
                float hx = W * 0.5f + g_wallGap, back = fminf(0.8f, g_wallGap), front = g_roomDist + 1, top = fmaxf(bottom + H + 1.0f, 2.6f);
                struct Wall { V3 o, U, V; float fade; } walls[3] = {
                    {{-hx, 0, -back}, {2 * hx, 0, 0}, {0, top, 0}, 0},
                    {{-hx, 0, -back}, {0, 0, front + back}, {0, top, 0}, 1},
                    {{hx, 0, -back}, {0, 0, front + back}, {0, top, 0}, 1}};
                g_ctx->PSSetShader(g_wallPs, nullptr, 0);
                for (const Wall& w : walls) {
                    fx[28] = w.o.x; fx[29] = w.o.y; fx[30] = w.o.z; fx[31] = w.fade;
                    fx[32] = w.U.x; fx[33] = w.U.y; fx[34] = w.U.z;
                    fx[36] = w.V.x; fx[37] = w.V.y; fx[38] = w.V.z;
                    SurfaceMesh(f.pose[e], f.fov[e], fcb, w.o, w.U, w.V);
                    g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, fcb, 0, 0);
                    g_ctx->Draw(2 * (kCols + 1), 0);
                }
            }
            g_ctx->PSSetShader(g_stagePs, nullptr, 0);
            if (glow) g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, cb, 0, 0);  // the glow mesh again
        }
        GpuMark(mk + 3);
        if (haze) {
            drawHaze(false);
            if (glow) g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, cb, 0, 0);
        }
        GpuMark(mk + 4);
        if (glow) {
            g_ctx->PSSetShader(g_glowPs, nullptr, 0);
            g_ctx->PSSetShaderResources(1, 1, &g_glowSrv[e]);
            g_ctx->OMSetBlendState(g_blendAdd, nullptr, 0xffffffff);
            g_ctx->Draw(2 * (kCols + 1), 0);
            ID3D11ShaderResourceView* none = nullptr;
            g_ctx->PSSetShaderResources(1, 1, &none);
            g_ctx->PSSetShader(g_stagePs, nullptr, 0);
            extra[12] = extra[13] = extra[14] = 0;
        }
        GpuMark(mk + 5);
        StageMesh(f.pose[e], f.fov[e], cb, 1, 1);
        g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, cb, 0, 0);
        g_ctx->OMSetBlendState(g_blendOver, nullptr, 0xffffffff);
        g_ctx->Draw(2 * (kCols + 1), 0);
        if (f.hud && g_hudPs && g_blendPremul) {
            // The shared HUD over the stage, shifted for this eye (same mesh, so it follows the curve and the soft edges).
            ID3D11ShaderResourceView* hsrv = nullptr;
            if (SUCCEEDED(MakeSrv(f.hud, srgb ? DXGI_FORMAT_R8G8B8A8_UNORM_SRGB : DXGI_FORMAT_R8G8B8A8_UNORM, &hsrv))) {
                extra[44] = f.hudOff[e];
                extra[45] = f.hudFlip ? 1.0f : 0.0f;
                g_ctx->UpdateSubresource(g_stageCb, 0, nullptr, cb, 0, 0);
                g_ctx->PSSetShader(g_hudPs, nullptr, 0);
                g_ctx->PSSetShaderResources(3, 1, &hsrv);
                g_ctx->OMSetBlendState(g_blendPremul, nullptr, 0xffffffff);
                g_ctx->Draw(2 * (kCols + 1), 0);
                ID3D11ShaderResourceView* none = nullptr;
                g_ctx->PSSetShaderResources(3, 1, &none);
                g_ctx->PSSetShader(g_stagePs, nullptr, 0);
                g_ctx->OMSetBlendState(g_blendOver, nullptr, 0xffffffff);
                extra[44] = extra[45] = 0;
                hsrv->Release();
            }
        }
        GpuMark(mk + 6);
        if (haze) drawHaze(true);
        GpuMark(mk + 7);
        static bool sparksAlive;
        if (e == 0) {
            sparksAlive = SimulateSparks((float)(f.period / 1e9));
            if (!sparksAlive && g_burstQueued == 0) g_sparksPending = false;
        }
        bool sparks = sparksAlive && g_partVs && g_partPs && g_partCb && g_blendAdd && haveGlowTex;
        if (dust || sparks) {
            // Dust over the stage (it floats between the player and the stage), additive, in batches of 20.
            static float pcb[4 * (6 * kPartsPerDraw + 2 * kPartsPerDraw + 1)];
            if (e == 0) {
                float dt = (float)(f.period / 1e9);
                if (dust && (g_flashAmount > 0.001f || g_themed > 0.001f)) UpdatePulse(g_glowMips, dt);
                if (dust) SimulateDust(f, dt);
            }
            float* pg = pcb + 4 * (6 * kPartsPerDraw + 2 * kPartsPerDraw);
            pg[0] = fmaxf(0.0f, (float)g_glowMips - 6.0f);
            g_ctx->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
            g_ctx->VSSetShader(g_partVs, nullptr, 0);
            g_ctx->VSSetConstantBuffers(1, 1, &g_partCb);
            g_ctx->PSSetConstantBuffers(1, 1, &g_partCb);
            g_ctx->PSSetShader(g_partPs, nullptr, 0);
            g_ctx->PSSetShaderResources(1, 1, &g_glowSrv[e]);
            g_ctx->OMSetBlendState(g_blendAdd, nullptr, 0xffffffff);
            if (dust)
                for (int first = 0; first < g_partCount && first < kParts; first += kPartsPerDraw) {
                    DustBatch(f.pose[e], f.fov[e], first, pcb);
                    g_ctx->UpdateSubresource(g_partCb, 0, nullptr, pcb, 0, 0);
                    g_ctx->Draw(6 * kPartsPerDraw, 0);
                }
            if (sparks)
                for (int first = 0; first < kBursts; first += kPartsPerDraw) {
                    if (SparkBatch(f.pose[e], f.fov[e], first, pcb) == 0) continue;
                    g_ctx->UpdateSubresource(g_partCb, 0, nullptr, pcb, 0, 0);
                    g_ctx->Draw(6 * kPartsPerDraw, 0);
                }
            ID3D11ShaderResourceView* none = nullptr;
            g_ctx->PSSetShaderResources(1, 1, &none);
        }
        GpuMark(mk + 8);
        g_ctx->OMSetBlendState(nullptr, nullptr, 0xffffffff);
        ID3D11ShaderResourceView* noSrv = nullptr;
        ID3D11RenderTargetView* noRtv = nullptr;
        g_ctx->PSSetShaderResources(0, 1, &noSrv);
        g_ctx->OMSetRenderTargets(1, &noRtv, nullptr);
        g_ctx1->SwapDeviceContextState(unityState, nullptr);
        if (unityState) unityState->Release();
        srv->Release();
        if (g_dumpWanted) {
            DumpImage("", e, image);
            DumpImage("_view", e, g_proj[e].images[idx].texture);
            if (e == 1) g_dumpWanted = 0;
        }
    }
    p_release(g_proj[e].handle, nullptr);
    if (!ok) return false;

    view = XrCompositionLayerProjectionView{XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW};
    view.pose = f.pose[e];
    view.fov = f.fov[e];
    view.subImage.swapchain = g_proj[e].handle;
    view.subImage.imageRect.extent = {g_projW, g_projH};
    return true;
}

static void DoResize() {
    for (auto& sw : g_swap) if (sw.handle) { p_destroySwap(sw.handle); sw.handle = XR_NULL_HANDLE; }
    g_w = g_newW;
    g_h = g_newH;
    if (!CreateSwapchains()) { Log("resize failed, OpenXR stops"); g_state = StateFailed; }
}

// OpenXR add-ons (implicit API layers) load into every OpenXR program. One whose DLL is missing or not 64-bit cannot
// load into this game, and the loader then fails the whole start with XR_ERROR_FILE_ACCESS_ERROR (-32). Before the
// loader starts, each implicit layer is checked, and any whose DLL is not 64-bit is switched off for this process only,
// with the variable the layer itself declares for that.
static std::string JsonString(const std::string& text, const char* key) {
    std::string k = std::string("\"") + key + "\"";
    size_t at = text.find(k);
    if (at == std::string::npos) return "";
    at = text.find(':', at + k.size());
    if (at == std::string::npos) return "";
    at = text.find('"', at);
    if (at == std::string::npos) return "";
    std::string out;
    for (size_t i = at + 1; i < text.size(); i++) {
        char c = text[i];
        if (c == '\\' && i + 1 < text.size()) { out += text[++i]; continue; }
        if (c == '"') return out;
        out += c;
    }
    return "";
}

// 0x14c for a 32-bit DLL, 0x8664 for 64-bit, 0 when the file cannot be read.
static unsigned short DllMachine(const std::string& path) {
    FILE* f = nullptr;
    if (fopen_s(&f, path.c_str(), "rb") != 0 || !f) return 0;
    unsigned char dos[64];
    unsigned short machine = 0;
    if (fread(dos, 1, 64, f) == 64 && dos[0] == 'M' && dos[1] == 'Z') {
        long pe = *(long*)(dos + 60);
        unsigned char sig[6];
        if (fseek(f, pe, SEEK_SET) == 0 && fread(sig, 1, 6, f) == 6 && sig[0] == 'P' && sig[1] == 'E')
            machine = (unsigned short)(sig[4] | (sig[5] << 8));
    }
    fclose(f);
    return machine;
}

static std::string ReadText(const char* path) {
    std::string text;
    FILE* f = nullptr;
    if (fopen_s(&f, path, "rb") == 0 && f) {
        char buf[4096];
        size_t n;
        while ((n = fread(buf, 1, sizeof(buf), f)) > 0) text.append(buf, n);
        fclose(f);
    }
    return text;
}

// A manifest's library_path can be relative to the manifest's own folder.
static std::string FullLibraryPath(const std::string& manifest, const std::string& lib) {
    bool relative = !lib.empty() && !(lib.size() > 1 && lib[1] == ':') && lib[0] != '\\' && lib[0] != '/';
    if (!relative) return lib;
    size_t slash = manifest.find_last_of("\\/");
    return (slash == std::string::npos ? std::string() : manifest.substr(0, slash + 1)) + lib;
}

// The runtime the loader will use: the variable first, then HKLM (the 64-bit view, which a 64-bit program reads).
static std::string ActiveRuntimeManifest() {
    char value[1024];
    DWORD n = GetEnvironmentVariableA("XR_RUNTIME_JSON", value, sizeof(value));
    if (n > 0 && n < sizeof(value)) return value;
    DWORD size = sizeof(value);
    if (RegGetValueA(HKEY_LOCAL_MACHINE, "SOFTWARE\\Khronos\\OpenXR\\1", "ActiveRuntime", RRF_RT_REG_SZ, nullptr, value, &size) == ERROR_SUCCESS) return value;
    return "";
}

// Empty when the manifest looks loadable by this 64-bit game, otherwise what is wrong with it.
static std::string RuntimeProblem(const std::string& manifest) {
    if (manifest.empty()) return "no OpenXR runtime is set";
    std::string text = ReadText(manifest.c_str());
    if (text.empty()) return "its manifest file is missing or empty";
    std::string lib = JsonString(text, "library_path");
    if (lib.empty()) return "its manifest names no DLL";
    unsigned short machine = DllMachine(FullLibraryPath(manifest, lib));
    if (machine == 0) return "its DLL is missing or unreadable";
    if (machine != 0x8664) return "its DLL is not 64-bit";
    return "";
}

// SteamVR's 64-bit runtime, wherever SteamVR is installed. Empty if there is none that looks usable.
static std::string FindSteamVr64() {
    const char* file = "\\steamxr_win64.json";
    char base[MAX_PATH];
    DWORD n = GetEnvironmentVariableA("LOCALAPPDATA", base, sizeof(base));
    if (n > 0 && n < sizeof(base)) {
        std::string root = JsonString(ReadText((std::string(base) + "\\openvr\\openvrpaths.vrpath").c_str()), "runtime");
        if (!root.empty() && RuntimeProblem(root + file).empty()) return root + file;
    }
    DWORD size = sizeof(base);
    if (RegGetValueA(HKEY_CURRENT_USER, "Software\\Valve\\Steam", "SteamPath", RRF_RT_REG_SZ, nullptr, base, &size) == ERROR_SUCCESS) {
        std::string path = std::string(base) + "\\steamapps\\common\\SteamVR" + file;
        for (auto& c : path) if (c == '/') c = '\\';
        if (RuntimeProblem(path).empty()) return path;
    }
    return "";
}

// Add-ons kept for this game, in case OpenXR fails with -32 and they have to be switched off after all.
static std::vector<std::string> g_keptOffSwitches;  // their disable_environment variables
static std::string g_keptNames;                     // names with an off switch
static std::string g_stuckNames;                    // names without one
static char g_failedLayers[512];                    // for the menu when VR did not start

static void CheckLayers(HKEY root, const char* rootName) {
    HKEY key;
    if (RegOpenKeyExA(root, "SOFTWARE\\Khronos\\OpenXR\\1\\ApiLayers\\Implicit", 0, KEY_READ, &key) != ERROR_SUCCESS) return;
    for (DWORD i = 0;; i++) {
        char manifest[1024];
        DWORD nameLen = sizeof(manifest), type = 0, data = 0, dataLen = sizeof(data);
        LONG r = RegEnumValueA(key, i, manifest, &nameLen, nullptr, &type, (BYTE*)&data, &dataLen);
        if (r == ERROR_NO_MORE_ITEMS) break;
        if (r != ERROR_SUCCESS) continue;
        if (type == REG_DWORD && data != 0) { Log("OpenXR layer %s (%s): switched off in Windows, skipped", manifest, rootName); continue; }
        std::string text = ReadText(manifest);
        std::string name = JsonString(text, "name");
        std::string lib = JsonString(text, "library_path");
        std::string off = JsonString(text, "disable_environment");
        std::string full = FullLibraryPath(manifest, lib);
        unsigned short machine = full.empty() ? 0 : DllMachine(full);
        const char* kind = machine == 0x8664 ? "64-bit" : machine == 0x14c ? "32-bit" : machine == 0 ? "unreadable" : "other";
        if (machine == 0x8664) {
            Log("OpenXR layer %s (%s): 64-bit, kept. %s", name.c_str(), rootName, full.c_str());
            if (!off.empty()) {
                g_keptOffSwitches.push_back(off);
                g_keptNames += (g_keptNames.empty() ? "" : ", ") + name;
            } else {
                g_stuckNames += (g_stuckNames.empty() ? "" : ", ") + name;
            }
        } else if (!off.empty()) {
            SetEnvironmentVariableA(off.c_str(), "1");
            Log("OpenXR layer %s (%s): DLL is %s, switched off for this game (%s=1). %s", name.c_str(), rootName, kind, off.c_str(), full.c_str());
        } else {
            Log("OpenXR layer %s (%s): DLL is %s and the layer has no off switch, OpenXR may fail. %s", name.c_str(), rootName, kind, full.c_str());
        }
    }
    RegCloseKey(key);
}

static bool StartXr() {
    char path[MAX_PATH];
    HereDir(path, MAX_PATH);
    strcat_s(path, "openxr_loader.dll");
    g_lastXrError = 0;
    g_keptOffSwitches.clear();
    g_keptNames.clear();
    g_stuckNames.clear();
    g_failedLayers[0] = 0;
    CheckLayers(HKEY_LOCAL_MACHINE, "HKLM");
    CheckLayers(HKEY_CURRENT_USER, "HKCU");
    std::string active = ActiveRuntimeManifest();
    std::string activeProblem = RuntimeProblem(active);
    Log("OpenXR runtime: %s (%s)", active.empty() ? "none" : active.c_str(), activeProblem.empty() ? "looks usable" : activeProblem.c_str());
    g_loader = LoadLibraryA(path);
    if (!g_loader) { Log("could not load %s, error %lu", path, GetLastError()); return false; }
    g_gipa = (PFN_xrGetInstanceProcAddr)GetProcAddress(g_loader, "xrGetInstanceProcAddr");
    if (!g_gipa) { Log("loader has no xrGetInstanceProcAddr"); return false; }

    // Everything the runtime offers, for reports from headsets the lab does not have.
    PFN_xrEnumerateInstanceExtensionProperties enumExt = nullptr;
    if (XR_SUCCEEDED(g_gipa(XR_NULL_HANDLE, "xrEnumerateInstanceExtensionProperties", (PFN_xrVoidFunction*)&enumExt)) && enumExt) {
        uint32_t n = 0;
        if (XR_SUCCEEDED(enumExt(nullptr, 0, &n, nullptr)) && n) {
            std::vector<XrExtensionProperties> props(n, XrExtensionProperties{XR_TYPE_EXTENSION_PROPERTIES});
            if (XR_SUCCEEDED(enumExt(nullptr, n, &n, props.data()))) {
                std::string line;
                for (uint32_t i = 0; i < n; i++) {
                    if (line.size() + strlen(props[i].extensionName) > 400) { Log("extensions: %s", line.c_str()); line.clear(); }
                    line += props[i].extensionName;
                    line += ' ';
                }
                if (!line.empty()) Log("extensions: %s", line.c_str());
                for (uint32_t i = 0; i < n; i++)
                    if (strcmp(props[i].extensionName, XR_FB_DISPLAY_REFRESH_RATE_EXTENSION_NAME) == 0) g_offersRefresh = true;
                Log("extensions offered: %u", n);
            }
        }
    }

    PFN_xrCreateInstance createInstance;
    if (!GetFn("xrCreateInstance", createInstance)) return false;
    const char* exts[] = {XR_KHR_D3D11_ENABLE_EXTENSION_NAME, XR_FB_DISPLAY_REFRESH_RATE_EXTENSION_NAME};
    XrInstanceCreateInfo ici{XR_TYPE_INSTANCE_CREATE_INFO};
    strcpy_s(ici.applicationInfo.applicationName, "SilksongVR");
    ici.applicationInfo.applicationVersion = 1;
    strcpy_s(ici.applicationInfo.engineName, "Unity 6");
    ici.applicationInfo.apiVersion = XR_MAKE_VERSION(1, 0, 0);
    ici.enabledExtensionCount = g_offersRefresh ? 2 : 1;
    ici.enabledExtensionNames = exts;
    XrResult created = createInstance(&ici, &g_inst);
    if (created == XR_ERROR_RUNTIME_UNAVAILABLE) {
        // No runtime, or a stale one: if SteamVR is installed, use it for this game only. Nothing in Windows is changed.
        // A runtime that starts normally is never overridden.
        std::string steam = g_noFallback ? std::string() : FindSteamVr64();
        if (steam.empty()) {
            Log("OpenXR runtime unavailable, and no SteamVR runtime was found to use instead");
        } else if (_stricmp(steam.c_str(), active.c_str()) == 0) {
            Log("OpenXR runtime unavailable, and it is already SteamVR's: %s", steam.c_str());
        } else {
            Log("OpenXR runtime unavailable, using SteamVR for this game only: %s", steam.c_str());
            SetEnvironmentVariableA("XR_RUNTIME_JSON", steam.c_str());
            created = createInstance(&ici, &g_inst);
        }
    }
    if (created == XR_ERROR_FILE_ACCESS_ERROR) {
        // -32: the loader could not load an add-on (API layer). An add-on can still refuse to load into this game.
        // Try again with every add-on that has an off switch switched off, for this game only. Nothing in Windows changes and the add-ons keep working in other programs.
        if (!g_keptOffSwitches.empty()) {
            Log("OpenXR could not load an add-on (-32). Trying again with these add-ons switched off for this game only: %s", g_keptNames.c_str());
            for (auto& v : g_keptOffSwitches) SetEnvironmentVariableA(v.c_str(), "1");
            created = createInstance(&ici, &g_inst);
            if (XR_SUCCEEDED(created)) Log("OpenXR started with those add-ons switched off");
            else Log("still failing with those add-ons switched off: %d", (int)created);
        }
        if (XR_FAILED(created)) {
            std::string names = g_keptNames + (g_keptNames.empty() || g_stuckNames.empty() ? "" : ", ") + g_stuckNames;
            strncpy_s(g_failedLayers, names.c_str(), _TRUNCATE);
            if (!g_stuckNames.empty()) Log("add-ons without an off switch, which the mod cannot skip: %s", g_stuckNames.c_str());
        }
    }
    XRCHECK(created);

    PFN_xrGetInstanceProperties props;
    if (GetFn("xrGetInstanceProperties", props)) {
        XrInstanceProperties ip{XR_TYPE_INSTANCE_PROPERTIES};
        if (XR_SUCCEEDED(props(g_inst, &ip))) {
            Log("runtime %s %u.%u.%u", ip.runtimeName, XR_VERSION_MAJOR(ip.runtimeVersion), XR_VERSION_MINOR(ip.runtimeVersion), XR_VERSION_PATCH(ip.runtimeVersion));
            strcpy_s(g_runtimeName, ip.runtimeName);
        }
    }

    PFN_xrGetSystem getSystem;
    if (!GetFn("xrGetSystem", getSystem)) return false;
    XrSystemGetInfo sgi{XR_TYPE_SYSTEM_GET_INFO};
    sgi.formFactor = XR_FORM_FACTOR_HEAD_MOUNTED_DISPLAY;
    XRCHECK(getSystem(g_inst, &sgi, &g_sys));

    g_canAlphaBlend = g_canAdditive = false;
    PFN_xrEnumerateEnvironmentBlendModes enumBlend;
    if (GetFn("xrEnumerateEnvironmentBlendModes", enumBlend)) {
        XrEnvironmentBlendMode modes[8];
        uint32_t n = 0;
        if (XR_SUCCEEDED(enumBlend(g_inst, g_sys, XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO, 8, &n, modes))) {
            std::string list;
            for (uint32_t i = 0; i < n; i++) {
                list += modes[i] == XR_ENVIRONMENT_BLEND_MODE_OPAQUE ? "opaque " : modes[i] == XR_ENVIRONMENT_BLEND_MODE_ADDITIVE ? "additive " :
                        modes[i] == XR_ENVIRONMENT_BLEND_MODE_ALPHA_BLEND ? "alpha_blend " : "other ";
                if (modes[i] == XR_ENVIRONMENT_BLEND_MODE_ALPHA_BLEND) g_canAlphaBlend = true;
                if (modes[i] == XR_ENVIRONMENT_BLEND_MODE_ADDITIVE) g_canAdditive = true;
            }
            Log("see-through modes: %s(Transparent surround %s)", list.c_str(),
                g_canAlphaBlend ? "uses alpha blend" : g_canAdditive ? "uses additive" : "not offered, black used");
        }
    }

    PFN_xrGetSystemProperties sysProps;
    if (GetFn("xrGetSystemProperties", sysProps)) {
        XrSystemProperties sp{XR_TYPE_SYSTEM_PROPERTIES};
        if (XR_SUCCEEDED(sysProps(g_inst, g_sys, &sp))) {
            Log("headset %s, vendor %u", sp.systemName, sp.vendorId);
            strcpy_s(g_systemName, sp.systemName);
        }
    }

    PFN_xrGetD3D11GraphicsRequirementsKHR req11;
    if (!GetFn("xrGetD3D11GraphicsRequirementsKHR", req11)) return false;
    XrGraphicsRequirementsD3D11KHR req{XR_TYPE_GRAPHICS_REQUIREMENTS_D3D11_KHR};
    XRCHECK(req11(g_inst, g_sys, &req));
    IDXGIDevice* dxgi = nullptr;
    IDXGIAdapter* adapter = nullptr;
    if (SUCCEEDED(g_dev->QueryInterface(__uuidof(IDXGIDevice), (void**)&dxgi)) && SUCCEEDED(dxgi->GetAdapter(&adapter))) {
        DXGI_ADAPTER_DESC d;
        adapter->GetDesc(&d);
        Log("game adapter %ls LUID %08lx:%08lx, runtime wants %08lx:%08lx", d.Description, (unsigned long)d.AdapterLuid.HighPart, d.AdapterLuid.LowPart,
            (unsigned long)req.adapterLuid.HighPart, req.adapterLuid.LowPart);
        bool zero = req.adapterLuid.HighPart == 0 && req.adapterLuid.LowPart == 0;  // RigB's null driver reports zero
        if (!zero && (d.AdapterLuid.HighPart != req.adapterLuid.HighPart || d.AdapterLuid.LowPart != req.adapterLuid.LowPart))
            Log("WARNING: the headset's GPU is not the one the game runs on");
        adapter->Release();
    }
    if (dxgi) dxgi->Release();

    PFN_xrCreateSession createSession;
    if (!GetFn("xrCreateSession", createSession)) return false;
    XrGraphicsBindingD3D11KHR bind{XR_TYPE_GRAPHICS_BINDING_D3D11_KHR};
    bind.device = g_dev;
    XrSessionCreateInfo sci{XR_TYPE_SESSION_CREATE_INFO};
    sci.next = &bind;
    sci.systemId = g_sys;
    XRCHECK(createSession(g_inst, &sci, &g_sess));

    g_hasRefresh = false;
    g_rates.clear();
    g_appliedRateX100 = -1;
    if (g_offersRefresh && GetFn("xrEnumerateDisplayRefreshRatesFB", p_enumRates) && GetFn("xrGetDisplayRefreshRateFB", p_getRate) &&
        GetFn("xrRequestDisplayRefreshRateFB", p_requestRate)) {
        uint32_t n = 0;
        if (XR_SUCCEEDED(p_enumRates(g_sess, 0, &n, nullptr)) && n) {
            g_rates.resize(n);
            if (XR_SUCCEEDED(p_enumRates(g_sess, n, &n, g_rates.data()))) {
                g_hasRefresh = true;
                std::string line;
                char b[32];
                for (float r : g_rates) { snprintf(b, sizeof(b), "%.1f ", r); line += b; }
                float cur = 0;
                p_getRate(g_sess, &cur);
                Log("refresh rates: %s(now %.1f Hz)", line.c_str(), cur);
            }
        }
        if (!g_hasRefresh) Log("refresh rates: the runtime lists none");
    } else {
        Log("refresh rates: XR_FB_display_refresh_rate not offered, the rate is the one set in the runtime");
    }

    PFN_xrCreateReferenceSpace createSpace;
    if (!GetFn("xrCreateReferenceSpace", createSpace)) return false;
    XrReferenceSpaceCreateInfo rsci{XR_TYPE_REFERENCE_SPACE_CREATE_INFO};
    rsci.referenceSpaceType = XR_REFERENCE_SPACE_TYPE_LOCAL;
    rsci.poseInReferenceSpace.orientation.w = 1.0f;
    XRCHECK(createSpace(g_sess, &rsci, &g_space));

    D3D11_TEXTURE2D_DESC td;
    g_src[0]->GetDesc(&td);
    Log("eye texture %ux%u format %d", td.Width, td.Height, (int)td.Format);

    PFN_xrEnumerateSwapchainFormats enumFormats;
    if (!GetFn("xrEnumerateSwapchainFormats", enumFormats)) return false;
    uint32_t n = 0;
    XRCHECK(enumFormats(g_sess, 0, &n, nullptr));
    std::vector<int64_t> formats(n);
    XRCHECK(enumFormats(g_sess, n, &n, formats.data()));
    // The game draws in gamma space. Copying those bytes into an sRGB-labelled image makes the compositor decode them
    // correctly. The two formats share one typeless family, so the copy is a plain byte copy.
    int64_t format = 0;
    for (auto f : formats) if (f == DXGI_FORMAT_R8G8B8A8_UNORM_SRGB) format = f;
    if (!format) for (auto f : formats) if (f == DXGI_FORMAT_R8G8B8A8_UNORM) format = f;
    if (!format) { Log("the runtime offers no RGBA8 swapchain format"); return false; }
    Log("swapchain format %d", (int)format);

    g_format = format;
    if (!GetFn("xrCreateSwapchain", p_createSwap) || !GetFn("xrEnumerateSwapchainImages", p_enumImages) || !GetFn("xrDestroySwapchain", p_destroySwap)) return false;

    PFN_xrEnumerateViewConfigurationViews enumViews;
    if (GetFn("xrEnumerateViewConfigurationViews", enumViews)) {
        XrViewConfigurationView v[2] = {XrViewConfigurationView{XR_TYPE_VIEW_CONFIGURATION_VIEW}, XrViewConfigurationView{XR_TYPE_VIEW_CONFIGURATION_VIEW}};
        uint32_t vc = 0;
        if (XR_SUCCEEDED(enumViews(g_inst, g_sys, XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO, 2, &vc, v))) {
            g_recW = (int)v[0].recommendedImageRectWidth;
            g_recH = (int)v[0].recommendedImageRectHeight;
            Log("headset recommends %dx%d per eye", g_recW, g_recH);
        }
    }
    CreateSharpenPass();
    if (!CreateSwapchains()) return false;

    return GetFn("xrPollEvent", p_poll) && GetFn("xrBeginSession", p_beginSession) && GetFn("xrEndSession", p_endSession) &&
           GetFn("xrWaitFrame", p_waitFrame) && GetFn("xrBeginFrame", p_beginFrame) && GetFn("xrEndFrame", p_endFrame) &&
           GetFn("xrLocateViews", p_locate) && GetFn("xrAcquireSwapchainImage", p_acquire) &&
           GetFn("xrWaitSwapchainImage", p_waitImage) && GetFn("xrReleaseSwapchainImage", p_release);
}

static void DoInit() {
    if (!g_src[0] || !g_src[1]) { Log("no eye textures set"); g_state = StateFailed; return; }
    g_src[0]->GetDevice(&g_dev);
    g_dev->GetImmediateContext(&g_ctx);
    bool ok = StartXr();
    g_state = ok ? StateReady : StateFailed;
    Log(ok ? "OpenXR ready" : "OpenXR start failed, the game stays flat");
}

static void ReleaseFrame(PendingFrame& f) {
    for (auto& t : f.src) { if (t) t->Release(); t = nullptr; }
    if (f.hud) { f.hud->Release(); f.hud = nullptr; }
}

static bool CopyEye(int e, ID3D11Texture2D* src, XrCompositionLayerQuad& quad) {
    D3D11_TEXTURE2D_DESC td;
    if (!src) { Log("eye %d has no texture this frame", e); return false; }
    src->GetDesc(&td);
    if ((int)td.Width != g_w || (int)td.Height != g_h) { Log("eye %d texture is %ux%u, expected %dx%d", e, td.Width, td.Height, g_w, g_h); return false; }
    uint32_t idx = 0;
    XrResult r = p_acquire(g_swap[e].handle, nullptr, &idx);
    if (XR_FAILED(r)) { Log("acquire failed: %d", (int)r); return false; }
    XrSwapchainImageWaitInfo wi{XR_TYPE_SWAPCHAIN_IMAGE_WAIT_INFO};
    wi.timeout = 100000000;  // 100 ms
    r = p_waitImage(g_swap[e].handle, &wi);
    if (r != XR_SUCCESS) { Log("wait image: %d", (int)r); if (XR_FAILED(r)) return false; }
    ID3D11Texture2D* finalImage = Sharpen(e, src);
    g_ctx->CopySubresourceRegion(g_swap[e].images[idx].texture, 0, 0, 0, 0, finalImage, 0, nullptr);
    if (g_dumpWanted) {
        DumpImage("", e, finalImage);
        if (e == 1) g_dumpWanted = 0;
    }
    p_release(g_swap[e].handle, nullptr);

    quad = XrCompositionLayerQuad{XR_TYPE_COMPOSITION_LAYER_QUAD};
    quad.space = g_space;
    quad.eyeVisibility = e == 0 ? XR_EYE_VISIBILITY_LEFT : XR_EYE_VISIBILITY_RIGHT;
    quad.subImage.swapchain = g_swap[e].handle;
    quad.subImage.imageRect.extent = {g_w, g_h};
    quad.pose.orientation.x = g_stageQx;
    quad.pose.orientation.y = g_stage[5];
    quad.pose.orientation.z = g_stageQz;
    quad.pose.orientation.w = g_stage[6];
    quad.pose.position = {g_stage[0], g_stage[1], g_stage[2]};
    quad.size = {g_stage[3], g_stage[4]};
    return true;
}

static void DoSubmit() {
    PendingFrame f;
    {
        std::lock_guard<std::mutex> l(g_frameLock);
        if (g_frames.empty()) return;
        f = g_frames.front();
        g_frames.pop_front();
    }
    GpuMark(8);
    XrResult r = p_beginFrame(g_sess, nullptr);
    if (XR_FAILED(r)) { Log("xrBeginFrame failed: %d", (int)r); ReleaseFrame(f); return; }
    XrCompositionLayerQuad quads[2];
    XrCompositionLayerProjectionView views[2];
    XrCompositionLayerProjection proj{XR_TYPE_COMPOSITION_LAYER_PROJECTION};
    const XrCompositionLayerBaseHeader* layers[3];
    XrCompositionLayerProjection backdrop{XR_TYPE_COMPOSITION_LAYER_PROJECTION};
    XrCompositionLayerProjectionView bviews[2] = {{XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW}, {XR_TYPE_COMPOSITION_LAYER_PROJECTION_VIEW}};
    uint32_t count = 0;
    LONG mode = (g_layerMode && f.viewsValid && EnsureProjection()) ? 1 : 0;
    if (f.shouldRender) g_activeLayer = mode;
    if (f.shouldRender && mode != g_loggedMode) {
        g_loggedMode = mode;
        if (mode) Log("LAYER projection: stage drawn in the eyes, %dx%d per eye", g_projW, g_projH);
        else Log("LAYER quads: stage as one floating panel per eye (%s)", !g_layerMode ? "chosen" : g_projState < 0 ? "in-eye pass unavailable" : "no head tracking");
    }
    if (f.shouldRender && mode) {
        if (DrawEye(0, f.src[0], f, views[0]) && DrawEye(1, f.src[1], f, views[1])) {
            proj.space = g_space;
            proj.viewCount = 2;
            proj.views = views;
            if (SeeThrough()) proj.layerFlags = XR_COMPOSITION_LAYER_BLEND_TEXTURE_SOURCE_ALPHA_BIT;
            layers[0] = (XrCompositionLayerBaseHeader*)&proj;
            count = 1;
        } else {
            g_skippedAcquire++;
        }
    } else if (f.shouldRender) {
        // Black keeps the original behaviour (nothing behind the panels). Green puts a green projection layer behind them.
        bool haveBackdrop = false;
        if (g_surround == 1 && f.viewsValid && EnsureBackdrop()) {
            uint32_t idx = 0;
            if (XR_SUCCEEDED(p_acquire(g_backdrop.handle, nullptr, &idx))) {
                XrSwapchainImageWaitInfo wi{XR_TYPE_SWAPCHAIN_IMAGE_WAIT_INFO};
                wi.timeout = 100000000;
                p_waitImage(g_backdrop.handle, &wi);
                D3D11_RENDER_TARGET_VIEW_DESC rv{};
                rv.Format = DXGI_FORMAT_R8G8B8A8_UNORM;
                rv.ViewDimension = D3D11_RTV_DIMENSION_TEXTURE2D;
                ID3D11RenderTargetView* brtv = nullptr;
                if (SUCCEEDED(g_dev->CreateRenderTargetView(g_backdrop.images[idx].texture, &rv, &brtv))) {
                    float colour[4];
                    SurroundColour(colour);
                    g_ctx->ClearRenderTargetView(brtv, colour);
                    brtv->Release();
                }
                p_release(g_backdrop.handle, nullptr);
                for (int e = 0; e < 2; e++) {
                    bviews[e].pose = f.pose[e];
                    bviews[e].fov = f.fov[e];
                    bviews[e].subImage.swapchain = g_backdrop.handle;
                    bviews[e].subImage.imageRect.extent = {16, 16};
                }
                backdrop.space = g_space;
                backdrop.viewCount = 2;
                backdrop.views = bviews;
                haveBackdrop = true;
            }
        }
        if (CopyEye(0, f.src[0], quads[0]) && CopyEye(1, f.src[1], quads[1])) {
            if (haveBackdrop) layers[count++] = (XrCompositionLayerBaseHeader*)&backdrop;
            layers[count++] = (XrCompositionLayerBaseHeader*)&quads[0];
            layers[count++] = (XrCompositionLayerBaseHeader*)&quads[1];
        } else {
            g_skippedAcquire++;
        }
    }
    XrFrameEndInfo fei{XR_TYPE_FRAME_END_INFO};
    fei.displayTime = f.displayTime;
    fei.environmentBlendMode = !SeeThrough() ? XR_ENVIRONMENT_BLEND_MODE_OPAQUE
        : g_canAlphaBlend ? XR_ENVIRONMENT_BLEND_MODE_ALPHA_BLEND : XR_ENVIRONMENT_BLEND_MODE_ADDITIVE;
    if (f.shouldRender && g_surround != g_loggedSurround) {
        g_loggedSurround = g_surround;
        Log("SURROUND %s%s", g_surround == 1 ? "green" : g_surround == 2 ? "transparent" : "black",
            g_surround == 2 && !SeeThrough() ? " asked, but the runtime offers no see-through blend mode: black used"
            : !SeeThrough() ? "" : g_canAlphaBlend ? " (alpha blend)" : " (additive)");
    }
    fei.layerCount = count;
    fei.layers = layers;
    GpuMark(30);
    double e0 = QpcMs();
    r = p_endFrame(g_sess, &fei);
    g_cpuEndFrameMs += QpcMs() - e0;
    g_cpuFrames++;
    ReleaseFrame(f);
    if (XR_FAILED(r)) { Log("xrEndFrame failed: %d", (int)r); return; }
    g_submitted++;
    if (count) g_submittedLayers++;
}

static void DoShutdown() {
    Log("shutting down, frames %llu, with images %llu, skipped %llu", g_submitted, g_submittedLayers, g_skippedAcquire);
    if (g_inst) {
        PFN_xrDestroyInstance destroy;
        if (GetFn("xrDestroyInstance", destroy)) destroy(g_inst);  // takes the session, spaces and swapchains with it
    }
    for (auto& sw : g_swap) sw.handle = XR_NULL_HANDLE;
    for (int e = 0; e < 2; e++) {
        for (auto& v : g_projRtv[e]) if (v) v->Release();
        g_projRtv[e].clear();
        g_proj[e].handle = XR_NULL_HANDLE;
        g_proj[e].images.clear();
    }
    g_projW = 0;
    g_projState = 0;
    g_backdrop.handle = XR_NULL_HANDLE;
    g_backdrop.images.clear();
    g_loggedSurround = -1;
    g_activeLayer = -1;
    g_loggedMode = -1;
    g_inst = XR_NULL_HANDLE;
    g_sess = XR_NULL_HANDLE;
    g_space = XR_NULL_HANDLE;
    g_running = 0;
    g_state = StateOff;
    std::lock_guard<std::mutex> l(g_frameLock);
    for (auto& f : g_frames) ReleaseFrame(f);
    g_frames.clear();
}

// ---------------------------------------------------------------------------------------------------------------------
// Ideas 6: depth curve on the GPU. While the world cameras draw an eye, a small geometry shader shifts every vertex that
// is nearer than the gameplay plane a little further apart between the eyes (more separation the nearer it is). Nothing
// in the game moves and the draw order is the game's own, so colours and layering stay as they are.
// How: the device's CreateVertexShader is hooked to read each vertex shader's output signature; per signature a
// pass-through geometry shader with exactly that signature is compiled (checked against the original before it is used).
// The draw calls of Unity's context are hooked; while the curve is on (render events from the managed side around each
// world camera) the matching geometry shader is bound for that draw only, with our constant buffer in slot 0.
// Vertex shaders created before the hook have no signature on record: their draws stay as they are (counted).
static const GUID kCurveTag = {0x5b1c2f7e, 0x3a41, 0x4d6b, {0x9e, 0x12, 0x7c, 0x55, 0x0a, 0xd3, 0x41, 0x8f}};
static const int kCurveOff = 0x5300, kCurveOnBase = 0x5310, kCurveSlots = 32;
struct CurveParams { float c0[4]; float c1[4]; float c2[4]; float c3[4]; };  // (eye x per unit, eye y per unit, convergence w, plane w), (ramp, gain-1),
                                                                              // shadow (strength, clip dx, clip dy, gap), (caster max w, span, blur px, -)
static CurveParams g_curveSlots[kCurveSlots];
static volatile LONG g_curveHooked = 0;
static bool g_curveOn;                      // render thread
static ID3D11Device* g_hookDev;
static ID3D11DeviceContext* g_hookCtx;
static ID3D11Buffer* g_curveCb;
typedef HRESULT(WINAPI* PFN_Reflect)(LPCVOID, SIZE_T, REFIID, void**);
static PFN_Reflect g_reflect;
static pD3DCompile g_curveCompile;
struct SigElem { std::string name; UINT index, reg, sysval, type, mask; };
struct CurveSig {  // state 0 pending, 1 ok, -1 no
    std::vector<SigElem> elems; std::string hlsl; int state; ID3D11GeometryShader* gs;
    std::string shGs, shPs; int sstate; ID3D11GeometryShader* sgs; ID3D11PixelShader* sps;  // depth shadow
};
static std::mutex g_curveLock;
static std::vector<CurveSig*> g_curveSigs;
static std::unordered_map<std::string, int> g_curveByKey;
static volatile LONG g_cTagged, g_cUnsupported;
static volatile LONG g_cApplied, g_cUnknown, g_cNoGs, g_cTopo, g_cAppGs;  // draws while the curve is on (reset by the stats)
static volatile LONG g_cShadow, g_cShadowBlend, g_cShadowNoTex, g_cShadowNoSig;  // shadow draws and why others had none
static bool g_curveMain, g_shadowOn;        // render thread: this camera moves vertices / casts shadows
static ID3D11BlendState* g_shadowBlend;
static int g_curveLogged;

static bool CurveElemDecl(const SigElem& e, int n, std::string& out) {
    int lo = 0;
    while (lo < 4 && !(e.mask & (1 << lo))) lo++;
    int hi = 3;
    while (hi >= 0 && !(e.mask & (1 << hi))) hi--;
    if (lo > hi) return false;
    int count = hi - lo + 1;
    const char* base = e.type == D3D_REGISTER_COMPONENT_UINT32 ? "uint" : e.type == D3D_REGISTER_COMPONENT_SINT32 ? "int" : "float";
    char sem[96];
    if (e.sysval == D3D_NAME_POSITION) strcpy_s(sem, "SV_Position");
    else if (e.sysval == D3D_NAME_CLIP_DISTANCE) sprintf_s(sem, "SV_ClipDistance%u", e.index);
    else if (e.sysval == D3D_NAME_CULL_DISTANCE) sprintf_s(sem, "SV_CullDistance%u", e.index);
    else if (e.sysval == D3D_NAME_UNDEFINED) sprintf_s(sem, "%s%u", e.name.c_str(), e.index);
    else return false;
    char line[160];
    if (count == 1) sprintf_s(line, "  %s m%d : %s;\n", base, n, sem);
    else sprintf_s(line, "  %s%d m%d : %s;\n", base, count, n, sem);
    out += line;
    return true;
}

// The pass-through geometry shader for one output signature, or false if it has something we do not reproduce.
static bool CurveHlsl(const std::vector<SigElem>& elems, std::string& out) {
    std::string decl;
    int pos = -1;
    for (size_t i = 0; i < elems.size(); i++) {
        if (!CurveElemDecl(elems[i], (int)i, decl)) return false;
        if (elems[i].sysval == D3D_NAME_POSITION && elems[i].mask == 0xF) pos = (int)i;
    }
    if (pos < 0) return false;
    // Effects that copy the screen and draw it again (heat haze, distortion) work out in the vertex shader where on the
    // screen copy each vertex reads: the clip position itself, or (x + w) / 2 as Unity's ComputeScreenPos/ComputeGrabScreenPos
    // give it, with the same w. When the curve moves the vertex, that read position has to move with it, or the effect
    // redraws the picture shifted and leaves a seam at its edge. Any float4 output that holds one of those, vertex by vertex,
    // is moved along.
    std::string fix;
    char line[2048];
    for (size_t i = 0; i < elems.size(); i++) {
        auto& e = elems[i];
        if ((int)i == pos || e.sysval != D3D_NAME_UNDEFINED || e.mask != 0xF || e.type != D3D_REGISTER_COMPONENT_FLOAT32) continue;
        sprintf_s(line,
            "      if (abs(v.m%zu.w - w) <= tol) {\n"
            "        if (abs(v.m%zu.x - x0) <= tol) v.m%zu.x += dx;\n"
            "        else if (abs(v.m%zu.x - 0.5 * (x0 + w)) <= tol) v.m%zu.x += 0.5 * dx;\n"
            "      }\n", i, i, i, i, i);
        fix += line;
    }
    // Two modes (c1.z). Perspective (world cameras): more separation for what is in front of the play plane, by w.
    // Orthographic (HUD camera, w = 1): relief inside the HUD and the inventory, by the depth of each element in the
    // camera, around the depth of the group in view (c0.z) and fading to nothing beyond twice the range (c0.w), so the
    // other groups keep the depth chosen for them. Triangles nearly as wide as the screen (backgrounds, fades, the frozen
    // picture) are left alone, or moving them would uncover a strip at the edge.
    std::string body = "cbuffer SVRCurve : register(b0) { float4 c0; float4 c1; };\n"
        "[maxvertexcount(3)]\n"
        "void main(triangle V i[3], inout TriangleStream<V> s) {\n";
    sprintf_s(line,
        "  float lo = min(min(i[0].m%d.x, i[1].m%d.x), i[2].m%d.x), hi = max(max(i[0].m%d.x, i[1].m%d.x), i[2].m%d.x);\n"
        "  bool ortho = c1.z > 0.5;\n"
        "  bool wide = hi - lo > c1.w;\n", pos, pos, pos, pos, pos, pos);
    body += line;
    body += "  [unroll] for (int k = 0; k < 3; k++) {\n"
        "    V v = i[k];\n";
    sprintf_s(line,
        "    float w = v.m%d.w;\n"
        "    float x0 = v.m%d.x;\n"
        "    float dx = 0;\n"
        "    if (ortho) {\n"
        "      if (!wide && abs(w - 1) < 1e-3) {\n"
        "        float r = c0.z - (v.m%d.z * c1.x + c1.y);\n"
        "        float ar = abs(r);\n"
        "        float f = ar <= c0.w ? r : sign(r) * max(0, 2 * c0.w - ar);\n"
        "        dx = c0.x * f;\n"
        "      }\n"
        "    } else if (w > 1.001 && w < c0.w) {\n"
        "      float a = c1.y * smoothstep(0, 1, (c0.w - w) / c1.x);\n"
        "      dx = a * c0.x * (w - c0.z);\n"
        "      v.m%d.y += a * c0.y * (w - c0.z);\n"
        "    }\n"
        "    if (dx != 0) {\n"
        "      float tol = 1e-3 * abs(w);\n"
        "      v.m%d.x += dx;\n", pos, pos, pos, pos, pos);
    body += line;
    body += fix;
    body += "    }\n"
        "    s.Append(v);\n"
        "  }\n"
        "}\n";
    out = "struct V {\n" + decl + "};\n" + body;
    return true;
}

static void CurveReadSig(ID3D11ShaderReflection* r, bool output, std::vector<SigElem>& out) {
    D3D11_SHADER_DESC sd;
    if (FAILED(r->GetDesc(&sd))) return;
    UINT n = output ? sd.OutputParameters : sd.InputParameters;
    for (UINT i = 0; i < n; i++) {
        D3D11_SIGNATURE_PARAMETER_DESC p;
        if (FAILED(output ? r->GetOutputParameterDesc(i, &p) : r->GetInputParameterDesc(i, &p))) continue;
        if (output && p.Stream != 0) continue;
        out.push_back({p.SemanticName ? p.SemanticName : "", p.SemanticIndex, p.Register, (UINT)p.SystemValueType, (UINT)p.ComponentType, (UINT)p.Mask});
    }
}

static bool CurveSameSig(const std::vector<SigElem>& a, const std::vector<SigElem>& b) {
    if (a.size() != b.size()) return false;
    for (auto& x : a) {
        bool found = false;
        for (auto& y : b)
            if (_stricmp(x.name.c_str(), y.name.c_str()) == 0 && x.index == y.index) {
                found = x.reg == y.reg && x.mask == y.mask && x.type == y.type && x.sysval == y.sysval;
                break;
            }
        if (!found) return false;
    }
    return true;
}

// Called with the lock held: compiles the geometry shader of a signature and checks that it links with the original.
static void CurveCompile(CurveSig* s, int index) {
    s->state = -1;
    if (!g_curveCompile || !g_hookDev) return;
    ID3DBlob* code = nullptr;
    ID3DBlob* err = nullptr;
    HRESULT hr = g_curveCompile(s->hlsl.c_str(), s->hlsl.size(), "svr_curve_gs", nullptr, nullptr, "main", "gs_5_0",
                                D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &err);
    if (FAILED(hr) || !code) {
        if (g_curveLogged++ < 20) Log("curve: signature %d does not compile: %s", index, err ? (const char*)err->GetBufferPointer() : "?");
        if (err) err->Release();
        return;
    }
    if (err) err->Release();
    std::vector<SigElem> in, out;
    ID3D11ShaderReflection* r = nullptr;
    if (SUCCEEDED(g_reflect(code->GetBufferPointer(), code->GetBufferSize(), __uuidof(ID3D11ShaderReflection), (void**)&r)) && r) {
        CurveReadSig(r, false, in);
        CurveReadSig(r, true, out);
        r->Release();
    }
    if (!CurveSameSig(s->elems, in) || !CurveSameSig(s->elems, out)) {
        if (g_curveLogged++ < 20) {
            std::string a, b;
            for (auto& e : s->elems) { char t[96]; sprintf_s(t, "%s%u r%u m%x; ", e.name.c_str(), e.index, e.reg, e.mask); a += t; }
            for (auto& e : in) { char t[96]; sprintf_s(t, "%s%u r%u m%x; ", e.name.c_str(), e.index, e.reg, e.mask); b += t; }
            Log("curve: signature %d packs differently, skipped. VS out: %s GS in: %s", index, a.c_str(), b.c_str());
        }
        code->Release();
        return;
    }
    hr = g_hookDev->CreateGeometryShader(code->GetBufferPointer(), code->GetBufferSize(), nullptr, &s->gs);
    code->Release();
    if (FAILED(hr) || !s->gs) { if (g_curveLogged++ < 20) Log("curve: CreateGeometryShader failed %08lx", (unsigned long)hr); return; }
    s->state = 1;
}

// Depth shadow: before a sprite of the gameplay plane or the foreground is drawn in the main world camera, a dark copy of
// its silhouette is drawn under it, moved a little down and to the side and placed deeper (its separation between the
// eyes is that of a point `gap` behind it), so it falls on what was drawn behind it. Nothing of the game moves and the
// draw order stays the same: what comes after covers it. The copy is made by a geometry shader (only triangles at or in
// front of the plane, not the wide ones) and a pixel shader that takes the alpha of the texture in slot 0 and of the
// vertex colour; both are made per output signature, like the curve.
static bool ShadowHlsl(const std::vector<SigElem>& elems, std::string& gs, std::string& ps) {
    std::string decl;
    int pos = -1, uv = -1, col = -1;
    for (size_t i = 0; i < elems.size(); i++) {
        auto& e = elems[i];
        if (!CurveElemDecl(e, (int)i, decl)) return false;
        if (e.sysval == D3D_NAME_POSITION && e.mask == 0xF) pos = (int)i;
        if (e.sysval != D3D_NAME_UNDEFINED || e.type != D3D_REGISTER_COMPONENT_FLOAT32 || e.index != 0) continue;
        if (uv < 0 && _stricmp(e.name.c_str(), "TEXCOORD") == 0 && (e.mask & 3) == 3) uv = (int)i;
        if (col < 0 && _stricmp(e.name.c_str(), "COLOR") == 0 && (e.mask & 8)) col = (int)i;
    }
    if (pos < 0 || uv < 0) return false;
    // A component that does not start at x is declared from its first one (see CurveElemDecl): uv must start at x, and
    // the alpha of the colour is the last component declared.
    if (!(elems[uv].mask & 1)) return false;
    const char* cb = "cbuffer SVRCurve : register(b0) { float4 c0; float4 c1; float4 c2; float4 c3; };\n";
    char line[2048];
    sprintf_s(line,
        "[maxvertexcount(3)]\n"
        "void main(triangle V i[3], inout TriangleStream<V> s) {\n"
        "  float w0 = i[0].m%d.w, w1 = i[1].m%d.w, w2 = i[2].m%d.w;\n"
        "  if (max(max(w0, w1), w2) > c3.x || min(min(w0, w1), w2) < 1.001) return;\n"
        "  float n0 = i[0].m%d.x / w0, n1 = i[1].m%d.x / w1, n2 = i[2].m%d.x / w2;\n"
        "  if (max(max(n0, n1), n2) - min(min(n0, n1), n2) > c3.y) return;\n"
        "  [unroll] for (int k = 0; k < 3; k++) {\n"
        "    V v = i[k];\n"
        "    float w = v.m%d.w;\n"
        "    float dx = 0, dy = 0;\n"
        "    if (w < c0.w) {\n"
        "      float a = c1.y * smoothstep(0, 1, (c0.w - w) / c1.x);\n"
        "      dx = a * c0.x * (w - c0.z);\n"
        "      dy = a * c0.y * (w - c0.z);\n"
        "    }\n"
        "    float g = c0.z * c2.w / (w + c2.w);\n"
        "    v.m%d.x += dx + c0.x * g + c2.y;\n"
        "    v.m%d.y += dy + c0.y * g + c2.z;\n"
        "    s.Append(v);\n"
        "  }\n"
        "}\n", pos, pos, pos, pos, pos, pos, pos, pos, pos);
    std::string head = "struct V {\n" + decl + "};\n" + cb;
    gs = head + line;
    std::string alpha = "1";
    if (col >= 0) {
        int hi = 3;
        while (hi >= 0 && !(elems[col].mask & (1 << hi))) hi--;
        int lo = 0;
        while (lo < 4 && !(elems[col].mask & (1 << lo))) lo++;
        char t[64];
        if (hi == lo) sprintf_s(t, "v.m%d", col);
        else sprintf_s(t, "v.m%d.%c", col, "xyzw"[hi - lo]);
        alpha = t;
    }
    sprintf_s(line,
        "Texture2D svrTex : register(t0);\n"
        "SamplerState svrSamp : register(s0);\n"
        "float4 main(V v) : SV_Target {\n"
        "  float2 uv = v.m%d.xy;\n"
        "  float2 ex = ddx(uv) * c3.z, ey = ddy(uv) * c3.z;\n"
        "  float a = 0.4 * svrTex.Sample(svrSamp, uv).a\n"
        "    + 0.15 * (svrTex.Sample(svrSamp, uv + ex).a + svrTex.Sample(svrSamp, uv - ex).a\n"
        "            + svrTex.Sample(svrSamp, uv + ey).a + svrTex.Sample(svrSamp, uv - ey).a);\n"
        "  return float4(0, 0, 0, saturate(a * saturate(%s) * c2.x));\n"
        "}\n", uv, alpha.c_str());
    ps = head + line;
    return true;
}

// Compiles one shader of a signature and checks that its input (and for a geometry shader its output) packs like the
// vertex shader's output. Returns the code, or null (logged).
static ID3DBlob* ShadowBuild(const std::string& src, const char* target, const std::vector<SigElem>& elems, bool gs, int index) {
    ID3DBlob* code = nullptr;
    ID3DBlob* err = nullptr;
    HRESULT hr = g_curveCompile(src.c_str(), src.size(), "svr_shadow", nullptr, nullptr, "main", target,
                                D3DCOMPILE_OPTIMIZATION_LEVEL3, 0, &code, &err);
    if (FAILED(hr) || !code) {
        if (g_curveLogged++ < 20) Log("shadow: signature %d, %s does not compile: %s", index, target, err ? (const char*)err->GetBufferPointer() : "?");
        if (err) err->Release();
        if (code) code->Release();
        return nullptr;
    }
    if (err) err->Release();
    std::vector<SigElem> in, out;
    ID3D11ShaderReflection* r = nullptr;
    if (SUCCEEDED(g_reflect(code->GetBufferPointer(), code->GetBufferSize(), __uuidof(ID3D11ShaderReflection), (void**)&r)) && r) {
        CurveReadSig(r, false, in);
        if (gs) CurveReadSig(r, true, out);
        r->Release();
    }
    if (!CurveSameSig(elems, in) || (gs && !CurveSameSig(elems, out))) {
        if (g_curveLogged++ < 20) Log("shadow: signature %d, %s packs differently, skipped", index, target);
        code->Release();
        return nullptr;
    }
    return code;
}

// Called with the lock held.
static void ShadowCompile(CurveSig* s, int index) {
    s->sstate = -1;
    if (!g_curveCompile || !g_hookDev) return;
    if (!ShadowHlsl(s->elems, s->shGs, s->shPs)) return;
    ID3DBlob* g = ShadowBuild(s->shGs, "gs_5_0", s->elems, true, index);
    if (!g) return;
    ID3DBlob* p = ShadowBuild(s->shPs, "ps_5_0", s->elems, false, index);
    if (!p) { g->Release(); return; }
    HRESULT h1 = g_hookDev->CreateGeometryShader(g->GetBufferPointer(), g->GetBufferSize(), nullptr, &s->sgs);
    HRESULT h2 = g_hookDev->CreatePixelShader(p->GetBufferPointer(), p->GetBufferSize(), nullptr, &s->sps);
    g->Release();
    p->Release();
    if (FAILED(h1) || FAILED(h2) || !s->sgs || !s->sps) {
        if (g_curveLogged++ < 20) Log("shadow: shader creation failed %08lx %08lx", (unsigned long)h1, (unsigned long)h2);
        return;
    }
    s->sstate = 1;
}

static void CurveTag(ID3D11VertexShader* vs, const void* code, SIZE_T len) {
    int index = -1;
    ID3D11ShaderReflection* r = nullptr;
    if (g_reflect && SUCCEEDED(g_reflect(code, len, __uuidof(ID3D11ShaderReflection), (void**)&r)) && r) {
        std::vector<SigElem> elems;
        CurveReadSig(r, true, elems);
        r->Release();
        std::string key;
        for (auto& e : elems) {
            char t[128];
            sprintf_s(t, "%s|%u|%u|%u|%u|%u;", e.name.c_str(), e.index, e.reg, e.sysval, e.type, e.mask);
            key += t;
        }
        std::lock_guard<std::mutex> l(g_curveLock);
        auto it = g_curveByKey.find(key);
        if (it != g_curveByKey.end()) index = it->second;
        else {
            auto s = new CurveSig{elems, std::string(), 0, nullptr};
            if (!CurveHlsl(elems, s->hlsl)) s->state = -1;
            index = (int)g_curveSigs.size();
            g_curveSigs.push_back(s);
            g_curveByKey[key] = index;
        }
        if (g_curveSigs[index]->state < 0) InterlockedIncrement(&g_cUnsupported);
    }
    vs->SetPrivateData(kCurveTag, sizeof(index), &index);
    InterlockedIncrement(&g_cTagged);
}

typedef HRESULT(STDMETHODCALLTYPE* PFN_CreateVS)(ID3D11Device*, const void*, SIZE_T, ID3D11ClassLinkage*, ID3D11VertexShader**);
static PFN_CreateVS o_CreateVS;
static HRESULT STDMETHODCALLTYPE H_CreateVS(ID3D11Device* dev, const void* code, SIZE_T len, ID3D11ClassLinkage* link, ID3D11VertexShader** out) {
    HRESULT hr = o_CreateVS(dev, code, len, link, out);
    if (SUCCEEDED(hr) && code && out && *out) CurveTag(*out, code, len);
    return hr;
}

// The signature (with its geometry shader ready) of the draw about to happen, or null to draw it as it is. With the
// shadow on, its shaders are made here too (state in sstate).
static CurveSig* CurvePick(ID3D11DeviceContext* c) {
    D3D11_PRIMITIVE_TOPOLOGY t = D3D11_PRIMITIVE_TOPOLOGY_UNDEFINED;
    c->IAGetPrimitiveTopology(&t);
    if (t != D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST && t != D3D11_PRIMITIVE_TOPOLOGY_TRIANGLESTRIP) { g_cTopo++; return nullptr; }
    ID3D11GeometryShader* appGs = nullptr;
    c->GSGetShader(&appGs, nullptr, nullptr);
    if (appGs) { appGs->Release(); g_cAppGs++; return nullptr; }
    ID3D11VertexShader* vs = nullptr;
    c->VSGetShader(&vs, nullptr, nullptr);
    if (!vs) return nullptr;
    int index = -2;
    UINT size = sizeof(index);
    if (FAILED(vs->GetPrivateData(kCurveTag, &size, &index)) || size != sizeof(index)) index = -2;
    vs->Release();
    if (index == -2) { g_cUnknown++; return nullptr; }
    if (index < 0) { g_cNoGs++; return nullptr; }
    std::lock_guard<std::mutex> l(g_curveLock);
    if (index >= (int)g_curveSigs.size()) { g_cNoGs++; return nullptr; }
    CurveSig* s = g_curveSigs[index];
    if (s->state == 0) CurveCompile(s, index);
    if (s->state != 1) { g_cNoGs++; return nullptr; }
    if (g_shadowOn && s->sstate == 0) ShadowCompile(s, index);
    g_cApplied++;
    return s;
}

// Replaces one entry of a COM vtable; the previous function is kept in *orig.
template <class T> static bool CurvePatch(void* obj, int slot, T hook, T* orig) {
    void** vt = *(void***)obj;
    if (vt[slot] == (void*)hook) return true;
    DWORD old;
    if (!VirtualProtect(&vt[slot], sizeof(void*), PAGE_EXECUTE_READWRITE, &old)) return false;
    *orig = (T)vt[slot];
    InterlockedExchangePointer(&vt[slot], (void*)hook);
    VirtualProtect(&vt[slot], sizeof(void*), old, &old);
    return true;
}

// The D3D11 runtime keeps the immediate context's function table inside the context object and rewrites its draw
// entries itself all the time: a state change puts a "validate the state first" Draw in, and that Draw puts back the fast
// one that goes straight to the driver. A hook written into that table is undone mid-frame, so only some draws got the
// curve, a different set each frame (near things shook). Instead the context's table pointer is pointed at a table of
// ours: each entry jumps to whatever the runtime's own table holds at that moment (so its switching keeps working
// untouched), and the draw entries go to the hooks, which call the runtime's current entry the same way.
static const int kDrawSlots[6] = {12, 13, 20, 21, 39, 40};  // DrawIndexed, Draw, DrawIndexedInstanced, DrawInstanced, ...Indirect
static const int kCtxSlots = 256;                           // the interface has 156; the rest only forward, like the original
static void** g_rtTable;    // the runtime's table (inside the context)
static void** g_ourTable;   // ours
static unsigned char* g_thunks;
static volatile LONG g_cEvents, g_cHookCalls, g_cAllCalls, g_cReinstall, g_cOverwritten, g_cNested;
static bool g_inDraw;  // render thread only

static inline void* CurveRt(int slot) { return g_rtTable[slot]; }

// The shadow of one draw (see ShadowHlsl), only for sprites blended by their alpha that have a texture: additive and
// multiplying effects, opaque things and untextured ones cast none. The game's pixel shader, its constant buffer 0 and
// the blend state are put back afterwards; the caller restores the geometry shader.
template <class F> static void ShadowDraw(ID3D11DeviceContext* c, CurveSig* s, int slot, F& draw) {
    if (s->sstate != 1) { g_cShadowNoSig++; return; }
    ID3D11BlendState* bs = nullptr;
    FLOAT factor[4];
    UINT mask = 0;
    c->OMGetBlendState(&bs, factor, &mask);
    bool alpha = false;
    if (bs) {
        D3D11_BLEND_DESC d;
        bs->GetDesc(&d);
        auto& t = d.RenderTarget[0];
        alpha = t.BlendEnable && t.BlendOp == D3D11_BLEND_OP_ADD && t.DestBlend == D3D11_BLEND_INV_SRC_ALPHA
             && (t.SrcBlend == D3D11_BLEND_SRC_ALPHA || t.SrcBlend == D3D11_BLEND_ONE) && (t.RenderTargetWriteMask & 7) == 7;
    }
    if (!alpha) { g_cShadowBlend++; if (bs) bs->Release(); return; }
    ID3D11ShaderResourceView* srv = nullptr;
    c->PSGetShaderResources(0, 1, &srv);
    if (!srv) { g_cShadowNoTex++; bs->Release(); return; }
    srv->Release();
    if (!g_shadowBlend) {
        D3D11_BLEND_DESC d{};
        d.IndependentBlendEnable = TRUE;  // the other targets, if any, are left untouched
        auto& t = d.RenderTarget[0];
        t.BlendEnable = TRUE;
        t.SrcBlend = D3D11_BLEND_SRC_ALPHA;
        t.DestBlend = D3D11_BLEND_INV_SRC_ALPHA;
        t.BlendOp = D3D11_BLEND_OP_ADD;
        t.SrcBlendAlpha = D3D11_BLEND_ZERO;
        t.DestBlendAlpha = D3D11_BLEND_ONE;
        t.BlendOpAlpha = D3D11_BLEND_OP_ADD;
        t.RenderTargetWriteMask = D3D11_COLOR_WRITE_ENABLE_RED | D3D11_COLOR_WRITE_ENABLE_GREEN | D3D11_COLOR_WRITE_ENABLE_BLUE;
        if (FAILED(g_hookDev->CreateBlendState(&d, &g_shadowBlend))) { g_shadowBlend = nullptr; bs->Release(); return; }
    }
    ID3D11PixelShader* ps = nullptr;
    c->PSGetShader(&ps, nullptr, nullptr);
    ID3D11Buffer* pcb = nullptr;
    c->PSGetConstantBuffers(0, 1, &pcb);
    c->GSSetShader(s->sgs, nullptr, 0);
    c->GSSetConstantBuffers(0, 1, &g_curveCb);
    c->PSSetShader(s->sps, nullptr, 0);
    c->PSSetConstantBuffers(0, 1, &g_curveCb);
    c->OMSetBlendState(g_shadowBlend, factor, 0xffffffff);
    draw(CurveRt(slot));
    g_cShadow++;
    c->PSSetShader(ps, nullptr, 0);
    c->PSSetConstantBuffers(0, 1, &pcb);
    c->OMSetBlendState(bs, factor, mask);
    if (ps) ps->Release();
    if (pcb) pcb->Release();
    bs->Release();
}

template <class F> static void CurveDraw(ID3D11DeviceContext* c, int slot, F&& draw) {
    g_cHookCalls++;
    if (g_inDraw) { g_cNested++; draw(CurveRt(slot)); return; }  // the runtime calling back through the table
    CurveSig* s = c == g_hookCtx ? CurvePick(c) : nullptr;
    if (!s) { draw(CurveRt(slot)); return; }
    g_inDraw = true;
    ID3D11Buffer* oldCb = nullptr;
    c->GSGetConstantBuffers(0, 1, &oldCb);
    if (g_shadowOn) ShadowDraw(c, s, slot, draw);
    if (!g_curveMain) {  // only the shadow for this camera: the draw itself as it is
        draw(CurveRt(slot));
        c->GSSetShader(nullptr, nullptr, 0);
        c->GSSetConstantBuffers(0, 1, &oldCb);
        if (oldCb) oldCb->Release();
        g_inDraw = false;
        return;
    }
    c->GSSetShader(s->gs, nullptr, 0);
    c->GSSetConstantBuffers(0, 1, &g_curveCb);
    draw(CurveRt(slot));  // read after the GS is set: the runtime has just switched to its validating Draw
    c->GSSetShader(nullptr, nullptr, 0);
    c->GSSetConstantBuffers(0, 1, &oldCb);
    if (oldCb) oldCb->Release();
    g_inDraw = false;
}

typedef void(STDMETHODCALLTYPE* PFN_DrawIndexed)(ID3D11DeviceContext*, UINT, UINT, INT);
typedef void(STDMETHODCALLTYPE* PFN_Draw)(ID3D11DeviceContext*, UINT, UINT);
typedef void(STDMETHODCALLTYPE* PFN_DrawIndexedInstanced)(ID3D11DeviceContext*, UINT, UINT, UINT, INT, UINT);
typedef void(STDMETHODCALLTYPE* PFN_DrawInstanced)(ID3D11DeviceContext*, UINT, UINT, UINT, UINT);
typedef void(STDMETHODCALLTYPE* PFN_DrawIndirect)(ID3D11DeviceContext*, ID3D11Buffer*, UINT);
static void STDMETHODCALLTYPE H_DrawIndexed(ID3D11DeviceContext* c, UINT a, UINT b, INT d) {
    g_cAllCalls++;
    if (!g_curveOn) { ((PFN_DrawIndexed)CurveRt(12))(c, a, b, d); return; }
    CurveDraw(c, 12, [&](void* o) { ((PFN_DrawIndexed)o)(c, a, b, d); });
}
static void STDMETHODCALLTYPE H_Draw(ID3D11DeviceContext* c, UINT a, UINT b) {
    g_cAllCalls++;
    if (!g_curveOn) { ((PFN_Draw)CurveRt(13))(c, a, b); return; }
    CurveDraw(c, 13, [&](void* o) { ((PFN_Draw)o)(c, a, b); });
}
static void STDMETHODCALLTYPE H_DrawIndexedInstanced(ID3D11DeviceContext* c, UINT a, UINT b, UINT d, INT e, UINT f) {
    g_cAllCalls++;
    if (!g_curveOn) { ((PFN_DrawIndexedInstanced)CurveRt(20))(c, a, b, d, e, f); return; }
    CurveDraw(c, 20, [&](void* o) { ((PFN_DrawIndexedInstanced)o)(c, a, b, d, e, f); });
}
static void STDMETHODCALLTYPE H_DrawInstanced(ID3D11DeviceContext* c, UINT a, UINT b, UINT d, UINT e) {
    g_cAllCalls++;
    if (!g_curveOn) { ((PFN_DrawInstanced)CurveRt(21))(c, a, b, d, e); return; }
    CurveDraw(c, 21, [&](void* o) { ((PFN_DrawInstanced)o)(c, a, b, d, e); });
}
static void STDMETHODCALLTYPE H_DrawIndexedInstancedIndirect(ID3D11DeviceContext* c, ID3D11Buffer* b, UINT off) {
    g_cAllCalls++;
    if (!g_curveOn) { ((PFN_DrawIndirect)CurveRt(39))(c, b, off); return; }
    CurveDraw(c, 39, [&](void* o) { ((PFN_DrawIndirect)o)(c, b, off); });
}
static void STDMETHODCALLTYPE H_DrawInstancedIndirect(ID3D11DeviceContext* c, ID3D11Buffer* b, UINT off) {
    g_cAllCalls++;
    if (!g_curveOn) { ((PFN_DrawIndirect)CurveRt(40))(c, b, off); return; }
    CurveDraw(c, 40, [&](void* o) { ((PFN_DrawIndirect)o)(c, b, off); });
}
static void* const kDrawHooks[6] = {(void*)H_DrawIndexed, (void*)H_Draw, (void*)H_DrawIndexedInstanced, (void*)H_DrawInstanced,
                                    (void*)H_DrawIndexedInstancedIndirect, (void*)H_DrawInstancedIndirect};

// Builds our table for the runtime table the context points at now, and points the context at it.
static bool CurveTakeTable(ID3D11DeviceContext* c) {
    void** rt = *(void***)c;
    if (!g_thunks) {
        g_thunks = (unsigned char*)VirtualAlloc(nullptr, kCtxSlots * 16, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        g_ourTable = (void**)VirtualAlloc(nullptr, kCtxSlots * sizeof(void*), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        if (!g_thunks || !g_ourTable) return false;
    }
    DWORD old;
    VirtualProtect(g_thunks, kCtxSlots * 16, PAGE_READWRITE, &old);
    for (int i = 0; i < kCtxSlots; i++) {
        unsigned char* t = g_thunks + i * 16;
        void** entry = &rt[i];
        t[0] = 0x48; t[1] = 0xB8;                      // mov rax, &runtimeTable[i]
        memcpy(t + 2, &entry, 8);
        t[10] = 0xFF; t[11] = 0x20;                    // jmp qword ptr [rax]
        t[12] = t[13] = t[14] = t[15] = 0xCC;
        g_ourTable[i] = t;
    }
    VirtualProtect(g_thunks, kCtxSlots * 16, PAGE_EXECUTE_READ, &old);
    FlushInstructionCache(GetCurrentProcess(), g_thunks, kCtxSlots * 16);
    for (int k = 0; k < 6; k++) g_ourTable[kDrawSlots[k]] = kDrawHooks[k];
    g_rtTable = rt;
    MemoryBarrier();
    InterlockedExchangePointer((void**)c, g_ourTable);  // aligned pointer write: callers see the old table or ours
    return true;
}

// Called on the render thread by the managed side's events around each world camera.
static void CurveEvent(int id) {
    if (id == kCurveOff) { g_curveOn = false; return; }
    int slot = id - kCurveOnBase;
    if (!g_curveHooked || slot < 0 || slot >= kCurveSlots || !g_hookDev) return;
    g_cEvents++;
    if (*(void***)g_hookCtx != g_ourTable) {  // something gave the context another table: take that one too
        void* other = *(void**)g_hookCtx;
        if (CurveTakeTable(g_hookCtx)) { g_cReinstall++; Log("curve: the context had another table %p, taken", other); }
    }
    for (int k = 0; k < 6; k++)  // if the runtime ever wrote into our table, put the hooks back (and count it)
        if (g_ourTable[kDrawSlots[k]] != kDrawHooks[k]) { g_ourTable[kDrawSlots[k]] = kDrawHooks[k]; g_cOverwritten++; }
    if (!g_curveCb) {
        D3D11_BUFFER_DESC bd{};
        bd.ByteWidth = sizeof(CurveParams);
        bd.Usage = D3D11_USAGE_DEFAULT;
        bd.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
        if (FAILED(g_hookDev->CreateBuffer(&bd, nullptr, &g_curveCb))) { Log("curve: no constant buffer"); return; }
    }
    CurveParams p = g_curveSlots[slot];
    g_hookCtx->UpdateSubresource(g_curveCb, 0, nullptr, &p, 0, 0);
    bool ortho = p.c1[2] > 0.5f;
    g_shadowOn = !ortho && p.c2[0] > 0.001f;
    g_curveMain = ortho || fabsf(p.c1[1]) > 1e-4f;  // with no extra separation the curve only carries the shadow
    g_curveOn = g_shadowOn || g_curveMain;
}

// Installs the hooks on the device and context of a texture of Unity's (call as early as possible: vertex shaders created
// before this have no signature on record).
API int SVR_CurveInstall(void* texture) {
    if (g_curveHooked) return 1;
    auto tex = (ID3D11Texture2D*)texture;
    if (!tex) return 0;
    ID3D11Device* dev = nullptr;
    tex->GetDevice(&dev);
    if (!dev) return 0;
    ID3D11DeviceContext* ctx = nullptr;
    dev->GetImmediateContext(&ctx);
    HMODULE comp = LoadLibraryA("d3dcompiler_47.dll");
    if (comp) {
        g_reflect = (PFN_Reflect)GetProcAddress(comp, "D3DReflect");
        g_curveCompile = (pD3DCompile)GetProcAddress(comp, "D3DCompile");
    }
    if (!ctx || !g_reflect || !g_curveCompile) {
        Log("curve: not installed (%s)", !ctx ? "no context" : "no d3dcompiler_47.dll");
        if (ctx) ctx->Release();
        dev->Release();
        return 0;
    }
    // Every interface of the context must be the same object, or Unity could call through one we do not see.
    const IID iids[4] = {__uuidof(ID3D11DeviceContext1), __uuidof(ID3D11DeviceContext2), __uuidof(ID3D11DeviceContext3), __uuidof(ID3D11DeviceContext4)};
    for (auto& iid : iids) {
        IUnknown* q = nullptr;
        if (SUCCEEDED(ctx->QueryInterface(iid, (void**)&q)) && q) {
            bool same = q == (IUnknown*)ctx;
            q->Release();
            if (!same) { Log("curve: not installed (the context has separate interfaces)"); ctx->Release(); dev->Release(); return 0; }
        }
    }
    g_hookDev = dev;   // the references are kept: the hooks live as long as the game
    g_hookCtx = ctx;
    void* rt = *(void**)ctx;
    bool ok = CurvePatch(dev, 12, (PFN_CreateVS)H_CreateVS, &o_CreateVS) && CurveTakeTable(ctx);
    if (!ok) { Log("curve: hook failed"); return 0; }
    g_curveHooked = 1;
    Log("curve: hooks installed (context %p, its table %p replaced by ours %p)", (void*)ctx, rt, (void*)g_ourTable);
    return 1;
}

API void SVR_CurveSet(int slot, float ax, float ay, float wc, float w0, float ramp, float gainMinus1) {
    if (slot < 0 || slot >= kCurveSlots) return;
    CurveParams& p = g_curveSlots[slot];
    p.c0[0] = ax; p.c0[1] = ay; p.c0[2] = wc; p.c0[3] = w0;
    p.c1[0] = ramp > 0.01f ? ramp : 0.01f; p.c1[1] = gainMinus1; p.c1[2] = 0; p.c1[3] = 100;
    for (int k = 0; k < 4; k++) p.c2[k] = p.c3[k] = 0;
}

// Depth shadow for the camera of a slot set with SVR_CurveSet (call after it): strength (0 none), offset in clip units,
// how far behind the caster it lies (world units, as w), the deepest w that casts one, the widest triangle that casts
// one (in x/w) and the softening of its edge in pixels.
API void SVR_CurveSetShadow(int slot, float strength, float dx, float dy, float gap, float casterW, float span, float blur) {
    if (slot < 0 || slot >= kCurveSlots) return;
    CurveParams& p = g_curveSlots[slot];
    p.c2[0] = strength; p.c2[1] = dx; p.c2[2] = dy; p.c2[3] = gap > 0 ? gap : 0;
    p.c3[0] = casterW; p.c3[1] = span; p.c3[2] = blur; p.c3[3] = 0;
}

// Orthographic mode (HUD camera): clip x moves by k per unit of depth in front of dRef, up to range and fading out by
// twice the range; depth = clip z * zA + zB; triangles wider than span (in clip x) stay where they are.
API void SVR_CurveSetOrtho(int slot, float k, float dRef, float range, float zA, float zB, float span) {
    if (slot < 0 || slot >= kCurveSlots) return;
    CurveParams& p = g_curveSlots[slot];
    p.c0[0] = k; p.c0[1] = 0; p.c0[2] = dRef; p.c0[3] = range > 0.01f ? range : 0.01f;
    p.c1[0] = zA; p.c1[1] = zB; p.c1[2] = 1; p.c1[3] = span;
    for (int k = 0; k < 4; k++) p.c2[k] = p.c3[k] = 0;
}

// For the log: what the hooks saw since the last call.
API void SVR_CurveStats(char* out, int size) {
    int sigs, ok = 0, bad = 0, shOk = 0, shBad = 0;
    {
        std::lock_guard<std::mutex> l(g_curveLock);
        sigs = (int)g_curveSigs.size();
        for (auto s : g_curveSigs) {
            if (s->state == 1) ok++; else if (s->state < 0) bad++;
            if (s->sstate == 1) shOk++; else if (s->sstate < 0) shBad++;
        }
    }
    bool ours = g_hookCtx && *(void***)g_hookCtx == g_ourTable;
    sprintf_s(out, size, "hooks %s (our table %s, retaken %ld, entries overwritten %ld, nested draws %ld), vertex shaders seen %ld (%ld without a usable signature), "
              "signatures %d (ready %d, not usable %d); curve events %ld, draws %ld, while on %ld: "
              "with the curve %ld, unknown shader %ld, no geometry shader %ld, other topology %ld, game geometry shader %ld; "
              "shadows %ld (none: not alpha-blended %ld, no texture %ld, signature without shadow %ld; shadow shaders ready %d, not usable %d)",
              g_curveHooked ? "on" : "off", ours ? "in place" : "NOT in place", g_cReinstall, g_cOverwritten, g_cNested,
              g_cTagged, g_cUnsupported, sigs, ok, bad, g_cEvents, g_cAllCalls, g_cHookCalls,
              g_cApplied, g_cUnknown, g_cNoGs, g_cTopo, g_cAppGs, g_cShadow, g_cShadowBlend, g_cShadowNoTex, g_cShadowNoSig, shOk, shBad);
    g_cApplied = g_cUnknown = g_cNoGs = g_cTopo = g_cAppGs = g_cEvents = g_cHookCalls = g_cAllCalls = 0;
    g_cShadow = g_cShadowBlend = g_cShadowNoTex = g_cShadowNoSig = 0;
}

// GPU timing: timestamp queries at marks the plugin issues through the frame (0 = frame start, before the game's own
// cameras; 7 = after the submit). Each frame uses one set of a ring of 4 and is read back a few frames later without
// waiting; a frame whose marks did not all arrive is dropped. SVR_GpuStats averages the time between consecutive marks.
static const int kMarkBase = 0x5400, kMarks = 32, kRing = 4;
struct GpuSet { ID3D11Query* disjoint; ID3D11Query* ts[kMarks]; bool used[kMarks]; bool open, pending; };
static GpuSet g_gpu[kRing];
static int g_gpuCur = -1;
static bool g_gpuTried, g_gpuOk;
static double g_gpuSeg[kMarks], g_gpuTotal;
static long g_gpuN, g_gpuDropped;

static bool GpuEnsure() {
    if (g_gpuTried) return g_gpuOk;
    g_gpuTried = true;
    if (!g_dev || !g_ctx) return false;
    for (auto& s : g_gpu) {
        D3D11_QUERY_DESC qd{D3D11_QUERY_TIMESTAMP_DISJOINT, 0};
        if (FAILED(g_dev->CreateQuery(&qd, &s.disjoint))) { Log("GPU timing off: no disjoint query"); return false; }
        qd.Query = D3D11_QUERY_TIMESTAMP;
        for (auto& q : s.ts) if (FAILED(g_dev->CreateQuery(&qd, &q))) { Log("GPU timing off: no timestamp query"); return false; }
    }
    g_gpuOk = true;
    return true;
}

static void GpuCollect(GpuSet& s) {
    if (!s.pending) return;
    D3D11_QUERY_DATA_TIMESTAMP_DISJOINT dj;
    if (g_ctx->GetData(s.disjoint, &dj, sizeof(dj), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK) return;  // not yet
    s.pending = false;
    if (dj.Disjoint || dj.Frequency == 0) { g_gpuDropped++; return; }
    UINT64 t[kMarks];
    for (int k = 0; k < kMarks; k++)
        if (s.used[k] && g_ctx->GetData(s.ts[k], &t[k], sizeof(UINT64), D3D11_ASYNC_GETDATA_DONOTFLUSH) != S_OK) { g_gpuDropped++; return; }
    double ms = 1000.0 / (double)dj.Frequency;
    int prev = 0;
    for (int k = 1; k < kMarks; k++)
        if (s.used[k]) { g_gpuSeg[k] += (double)(t[k] - t[prev]) * ms; prev = k; }
    g_gpuTotal += (double)(t[kMarks - 1] - t[0]) * ms;
    g_gpuN++;
}

static void GpuMark(int k) {
    if (k < 0 || k >= kMarks || g_state != StateReady || !GpuEnsure()) return;
    if (k == 0) {
        if (g_gpuCur >= 0 && g_gpu[g_gpuCur].open) { g_ctx->End(g_gpu[g_gpuCur].disjoint); g_gpu[g_gpuCur].open = false; g_gpuDropped++; }
        for (auto& s : g_gpu) GpuCollect(s);
        g_gpuCur = (g_gpuCur + 1) % kRing;
        auto& s = g_gpu[g_gpuCur];
        if (s.pending) { s.pending = false; g_gpuDropped++; }  // never came back: reuse it
        for (auto& u : s.used) u = false;
        g_ctx->Begin(s.disjoint);
        g_ctx->End(s.ts[0]);
        s.used[0] = true;
        s.open = true;
        return;
    }
    if (g_gpuCur < 0 || !g_gpu[g_gpuCur].open) return;
    auto& s = g_gpu[g_gpuCur];
    g_ctx->End(s.ts[k]);
    s.used[k] = true;
    if (k == kMarks - 1) { g_ctx->End(s.disjoint); s.open = false; s.pending = true; }
}

// Average ms between each mark and the previous one that arrived (seg[0] unused), and from mark 0 to the last mark (31).
// Marks: 0 frame start, 1 eyes start, 2-5 world and HUD of each eye, 6 menu, 8 submit start, 10-18 and 20-28 each eye's
// in-view pass (after the swapchain wait, sharpen, blur mips, floor and walls, mist behind, ambient light, stage, mist in
// front, dust and sparks), 30 before xrEndFrame, 31 after the submit. cpu: render-thread ms blocked per frame in
// xrWaitSwapchainImage (both eyes) and xrEndFrame.
API void SVR_SubmitCpu(float* waitImage, float* endFrame) {
    *waitImage = g_cpuFrames > 0 ? (float)(g_cpuWaitImageMs / g_cpuFrames) : 0.f;
    *endFrame = g_cpuFrames > 0 ? (float)(g_cpuEndFrameMs / g_cpuFrames) : 0.f;
    g_cpuWaitImageMs = g_cpuEndFrameMs = 0;
    g_cpuFrames = 0;
}

API void SVR_GpuStats(float* seg, float* total, int* frames, int* dropped) {
    for (int k = 0; k < kMarks; k++) seg[k] = g_gpuN > 0 ? (float)(g_gpuSeg[k] / g_gpuN) : 0.f;
    *total = g_gpuN > 0 ? (float)(g_gpuTotal / g_gpuN) : 0.f;
    *frames = (int)g_gpuN;
    *dropped = (int)g_gpuDropped;
    for (auto& v : g_gpuSeg) v = 0;
    g_gpuTotal = 0;
    g_gpuN = g_gpuDropped = 0;
}

static void __stdcall RenderEvent(int id) {
    if (id >= kMarkBase && id < kMarkBase + kMarks) { GpuMark(id - kMarkBase); return; }
    if (id == kCurveOff || (id >= kCurveOnBase && id < kCurveOnBase + kCurveSlots)) { CurveEvent(id); return; }
    if (id == EventInit && g_state == StateStarting) DoInit();
    else if (id == EventSubmit && g_state == StateReady) DoSubmit();
    else if (id == EventResize && g_state == StateReady) DoResize();
    else if (id == EventShutdown && g_state != StateOff) DoShutdown();
}

API void* SVR_GetRenderEvent() { return (void*)RenderEvent; }
API int SVR_State() { return (int)g_state; }

API void SVR_SetStage(float cx, float cy, float cz, float width, float height, float qy, float qw) {
    g_stage[0] = cx; g_stage[1] = cy; g_stage[2] = cz; g_stage[3] = width; g_stage[4] = height; g_stage[5] = qy; g_stage[6] = qw;
}

// Takes effect with the next resize event on the render thread.
API void SVR_SetSize(int width, int height) { g_newW = width; g_newH = height; }
API void SVR_SetSharpen(float amount) { g_sharpen = amount; }

// Phase 9: the stage's full orientation (with tilt). Call after SVR_SetStage, which sets only the turn.
API void SVR_SetStageTilt(float qx, float qy, float qz, float qw) { g_stageQx = qx; g_stage[5] = qy; g_stageQz = qz; g_stage[6] = qw; }

// Phase 9 picture options of the in-eye stage (Steady only).
API void SVR_SetGlow(float strength, float sizeMetres) { g_glow = strength; g_glowSize = sizeMetres; }
API void SVR_SetGlowBlur(float blur) { g_glowBlur = blur; }

// Virtual room: mode 0 off, 1 dark room with a glossy floor. The floor origin is on the floor under the stage centre,
// turned like the stage (quaternion y, w); stageBottom is the height of the stage's bottom edge above the floor.
API void SVR_SetRoomSharpness(float sharpness) { g_roomSharp = sharpness; }
// Ideas 3: floating dust lit by the picture, 0 off .. 1 (Steady only).
API void SVR_SetParticles(float amount) { g_particles = amount; }
API void SVR_SetWallGap(float metres) { g_wallGap = metres; }
API void SVR_SetHaze(float amount) { g_haze = amount; }
// The room reacting to the game: tint of the light on the floor, walls and mist, and extra strength of the ambient light.
API void SVR_SetMood(float r, float g, float b, float glow) { g_mood[0] = r; g_mood[1] = g; g_mood[2] = b; g_mood[3] = glow; }
API void SVR_SetBursts(float sparks, float bursts) { g_sparkAmount = sparks; g_burstAmount = bursts; }
// A game event at (u, v) of the picture (0..1, v from the top). Called from Unity's main thread; spawned on the render thread.
API void SVR_Burst(float u, float v, int kind, float strength) {
    if (kind < 0 || kind > 4) return;
    if (!g_sparkLockInit) { InitializeCriticalSection(&g_sparkLock); g_sparkLockInit = true; }
    EnterCriticalSection(&g_sparkLock);
    if (g_burstQueued < 32) g_burstQueue[g_burstQueued++] = BurstReq{u, v, strength, kind};
    LeaveCriticalSection(&g_sparkLock);
    g_sparksPending = true;
}
API void SVR_SetParticleLook(float count, float size, float speed, float spread) {
    g_partCount = (int)fminf(fmaxf(count, 0.0f), (float)kParts); g_partSize = size; g_partSpeed = speed; g_partSpread = spread;
}
API void SVR_SetParticleFx(float bokeh, float flash) { g_bokeh = bokeh; g_flashAmount = flash; }
API void SVR_SetLightWanted(int on) { g_lightWanted = on != 0; }
API void SVR_Light(float* x, float* y, float* strength) { *x = g_light[0]; *y = g_light[1]; *strength = g_light[2]; }
API void SVR_SetParticleLife(float headReact, float themed) { g_headReact = headReact; g_themed = themed; }

API void SVR_SetRoom(int mode, float ox, float oy, float oz, float qy, float qw, float stageBottom, float reflection, float playerDistance) {
    g_room = mode;
    g_floor[0] = ox; g_floor[1] = oy; g_floor[2] = oz; g_floor[3] = qy; g_floor[4] = qw; g_floor[5] = stageBottom;
    g_roomReflect = reflection;
    g_roomDist = playerDistance;
}

API void SVR_SetLook(float brightness, float contrast, float saturation, float softEdgeMetres, float curveRadiusMetres) {
    g_bright = brightness; g_contrast = contrast; g_saturation = saturation; g_feather = softEdgeMetres; g_curve = curveRadiusMetres;
}
API void SVR_DumpNext(const char* basePath) { strcpy_s(g_dumpPath, basePath); g_dumpWanted = 1; }
API int SVR_RecommendedWidth() { return g_recW; }
API void SVR_SetLayerMode(int mode) { g_layerMode = mode ? 1 : 0; }
API void SVR_SetSurround(int mode) { g_surround = mode; }
API int SVR_CanSeeThrough() { return (g_canAlphaBlend || g_canAdditive) ? 1 : 0; }
API void SVR_FailedLayers(char* out, int size) { strncpy_s(out, size, g_failedLayers, _TRUNCATE); }
API int SVR_LastError() { return (int)g_lastXrError; }
// Lab test only: name a runtime manifest ("" removes the override), and allow or block the SteamVR fallback.
API void SVR_TestRuntime(const char* manifest, int noFallback) {
    SetEnvironmentVariableA("XR_RUNTIME_JSON", manifest[0] ? manifest : nullptr);
    g_noFallback = noFallback;
}
API int SVR_ActiveLayer() { return (int)g_activeLayer; }
API void SVR_RuntimeInfo(char* runtime, int runtimeSize, char* system, int systemSize) {
    strncpy_s(runtime, runtimeSize, g_runtimeName, _TRUNCATE);
    strncpy_s(system, systemSize, g_systemName, _TRUNCATE);
}

// Call on the main thread before the init event. The textures must already exist in the Unity player.
API void SVR_Start(void* left, void* right, int width, int height) {
    if (g_state != StateOff && g_state != StateFailed) return;
    g_src[0] = (ID3D11Texture2D*)left;
    g_src[1] = (ID3D11Texture2D*)right;
    g_w = width;
    g_h = height;
    g_state = StateStarting;
}

API int SVR_BeginFrame(FrameInfo* out, void* left, void* right) {
    memset(out, 0, sizeof(*out));
    out->sessionState = (int)g_xrState;
    if (g_state != StateReady) return 0;
    XrEventDataBuffer ev{XR_TYPE_EVENT_DATA_BUFFER};
    while (p_poll(g_inst, &ev) == XR_SUCCESS) {
        if (ev.type == XR_TYPE_EVENT_DATA_SESSION_STATE_CHANGED) {
            auto* s = (XrEventDataSessionStateChanged*)&ev;
            g_xrState = (LONG)s->state;
            Log("session state %d", (int)s->state);
            if (s->state == XR_SESSION_STATE_READY) {
                XrSessionBeginInfo bi{XR_TYPE_SESSION_BEGIN_INFO};
                bi.primaryViewConfigurationType = XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
                XrResult r = p_beginSession(g_sess, &bi);
                Log("xrBeginSession: %d", (int)r);
                if (XR_SUCCEEDED(r)) g_running = 1;
            } else if (s->state == XR_SESSION_STATE_STOPPING) {
                g_running = 0;
                p_endSession(g_sess);
            }
        } else if (ev.type == XR_TYPE_EVENT_DATA_DISPLAY_REFRESH_RATE_CHANGED_FB) {
            auto* c = (XrEventDataDisplayRefreshRateChangedFB*)&ev;
            Log("refresh rate changed: %.1f -> %.1f Hz", c->fromDisplayRefreshRate, c->toDisplayRefreshRate);
        } else if (ev.type == XR_TYPE_EVENT_DATA_INSTANCE_LOSS_PENDING) {
            Log("the runtime is going away");
        }
        ev = XrEventDataBuffer{XR_TYPE_EVENT_DATA_BUFFER};
    }
    out->sessionState = (int)g_xrState;
    if (!g_running) return 0;

    LONG want = g_wantRateX100;
    if (g_hasRefresh && want != g_appliedRateX100) {
        g_appliedRateX100 = want;
        if (want > 0) {
            // The closest rate the headset offers.
            float best = 0, target = want / 100.0f;
            for (float r : g_rates) if (best == 0 || fabsf(r - target) < fabsf(best - target)) best = r;
            XrResult rr = p_requestRate(g_sess, best);
            Log("refresh rate request %.1f Hz (asked %.1f): %d", best, target, (int)rr);
        }
    }

    XrFrameState fs{XR_TYPE_FRAME_STATE};
    XrResult r = p_waitFrame(g_sess, nullptr, &fs);
    if (XR_FAILED(r)) { Log("xrWaitFrame failed: %d", (int)r); return 0; }
    out->running = 1;
    out->shouldRender = fs.shouldRender ? 1 : 0;
    out->periodMs = (float)(fs.predictedDisplayPeriod / 1e6);
    out->displayTime = fs.predictedDisplayTime;
    PendingFrame f{fs.predictedDisplayTime, fs.predictedDisplayPeriod, fs.shouldRender != 0, {(ID3D11Texture2D*)left, (ID3D11Texture2D*)right}, false};
    if (fs.shouldRender) {
        XrViewLocateInfo li{XR_TYPE_VIEW_LOCATE_INFO};
        li.viewConfigurationType = XR_VIEW_CONFIGURATION_TYPE_PRIMARY_STEREO;
        li.displayTime = fs.predictedDisplayTime;
        li.space = g_space;
        XrViewState vs{XR_TYPE_VIEW_STATE};
        XrView views[2] = {XrView{XR_TYPE_VIEW}, XrView{XR_TYPE_VIEW}};
        uint32_t vc = 0;
        r = p_locate(g_sess, &li, &vs, 2, &vc, views);
        if (XR_SUCCEEDED(r) && vc == 2 && (vs.viewStateFlags & XR_VIEW_STATE_POSITION_VALID_BIT)) {
            out->viewsValid = 1;
            f.viewsValid = (vs.viewStateFlags & XR_VIEW_STATE_ORIENTATION_VALID_BIT) != 0;
            for (int e = 0; e < 2; e++) {
                f.pose[e] = views[e].pose;
                f.fov[e] = views[e].fov;
                auto& p = views[e].pose;
                out->eye[e] = {p.position.x, p.position.y, p.position.z, p.orientation.x, p.orientation.y, p.orientation.z, p.orientation.w,
                               views[e].fov.angleLeft, views[e].fov.angleRight, views[e].fov.angleUp, views[e].fov.angleDown};
            }
        }
    }
    {
        // The eye images for this frame are rendered from these same views, so they travel together.
        std::lock_guard<std::mutex> l(g_frameLock);
        for (auto t : f.src) if (t) t->AddRef();
        g_frames.push_back(f);
    }
    return 1;
}

// Phase 10: the shared HUD of the frame begun last (call after rendering it, before the submit event). Only the in-eye
// (projection) pass draws it; with the floating panels it is ignored. Returns 0 if there is no frame waiting.
API int SVR_SetFrameHud(void* texture, float offsetLeft, float offsetRight, int flipY) {
    std::lock_guard<std::mutex> l(g_frameLock);
    if (g_frames.empty()) return 0;
    PendingFrame& f = g_frames.back();
    if (f.hud) f.hud->Release();
    f.hud = (ID3D11Texture2D*)texture;
    if (f.hud) f.hud->AddRef();
    f.hudOff[0] = offsetLeft;
    f.hudOff[1] = offsetRight;
    f.hudFlip = flipY != 0;
    return 1;
}
API int SVR_CanShareHud() { return g_hudPs && g_blendPremul ? 1 : 0; }

API int SVR_PopLog(char* buffer, int size) {
    std::lock_guard<std::mutex> l(g_logLock);
    if (g_log.empty()) return 0;
    strncpy_s(buffer, size, g_log.front().c_str(), _TRUNCATE);
    g_log.pop_front();
    return 1;
}

API void SVR_Stats(unsigned int* frames, unsigned int* layers, unsigned int* skipped) {
    *frames = (unsigned int)g_submitted;
    *layers = (unsigned int)g_submittedLayers;
    *skipped = (unsigned int)g_skippedAcquire;
}

// Phase 8: 0 leaves the rate the runtime picked; any other value asks for the closest rate the headset offers.
API void SVR_SetRefreshRate(float hz) { g_wantRateX100 = (LONG)(hz * 100.0f + 0.5f); }

// The rates the headset offers, separated by spaces ("" if the runtime cannot change them).
API void SVR_RefreshRates(char* text, int size) {
    std::string line;
    char b[32];
    if (g_hasRefresh) for (float r : g_rates) { snprintf(b, sizeof(b), "%.0f ", r); line += b; }
    strncpy_s(text, size, line.c_str(), _TRUNCATE);
}
