# Notas del juego (Fase 3)

Lo que sabemos de Silksong para el mod de VR. **Estático** = sacado de los metadatos de los DLL con `tools/TypeDump` (sin ejecutar nada). **En vivo** = confirmado en el juego con el volcado F12 o con UnityExplorer.

## Instalación y motor *(en vivo)*

| Dato | Valor |
|---|---|
| Carpeta | `E:\SteamLibrary\steamapps\common\Hollow Knight Silksong` |
| Steam AppID | 1030300 |
| Unity | 6000.0.50f1 (rama `uum-100966-branch1`), **Mono**, 64 bits |
| BepInEx | 5.4.23.6 x64: carga bien y no hace falta tocar `BepInEx.cfg` |
| Input clásico de Unity | Disponible (UniverseLib inicia "Legacy Input support") |
| Ensamblados | Código del juego en `Assembly-CSharp.dll`; **InControl va dentro de `Assembly-CSharp.dll`**; tk2d en `TeamCherry.TK2D.dll`; vídeos en `TeamCherry.Cinematics.dll` |
| Pipeline | Built-in (no hay DLL de URP/HDRP) *(estático; confirmar con F12)* |
| API gráfica | Hay una carpeta `D3D12/` (D3D12Core.dll), pero `boot.config` no fuerza ninguna API. **Pendiente: confirmar con F12** si se usa D3D11 o D3D12 |
| Otros | Hay un `openvr_api.dll` 2.5.1 con un `openvr_api.dll.x86.bak` al lado: parece que otro mod o herramienta lo sustituyó. No lo tocamos |

## Cámaras *(estático)*

- `GameCameras` (singleton: `GameCameras.instance` / `SilentInstance`):
  - `mainCamera`, `hudCamera`, `tk2dCam`, `cameraController`, `forceCameraAspect`, `cameraParent`, `canvasScaler`.
  - `IsInCinematic`, `OnCinematicBegin()` / `OnCinematicEnd()`: punto de enganche para las cinemáticas.
  - `MoveMenuToHUDCamera()` / `MoveMenuToMainCamera()`: los menús cambian de cámara (importante para la Fase 7).
  - **`SetOverscan(float)`**: el juego ya tiene overscan propio, que podemos aprovechar para el marco ampliado (Fase 8).
  - `HUDIn()` / `HUDOut()`, `IsHudVisible`.
- `ForceCameraAspect`: estáticos `CurrentMainCamFov`, `CurrentMainCamHeightMult` y `CurrentViewportAspect`; `SetOverscanViewport`, `SetFovOffset`, `SetExtraFovOffset`. La cámara principal es **en perspectiva con FOV**, lo que apunta a que el paralaje es real (**confirmar con la prueba de paralaje**).
- `CameraController`: sigue al personaje con `dampTime`, `destination`, `xLimit`/`yLimit` y `sceneWidth`/`sceneHeight`. Esos límites sirven para el "Limitar a la sala" del head tracking (Fase 6).

## Entrada *(estático)*

- `InputHandler`: campo `inputActions` (`HeroActions : InControl.PlayerActionSet`). Métodos `StopAcceptingInput` / `StartAcceptingInput`, `StopUIInput` / `StartUIInput`, `PreventPause` / `AllowPause`.
- `InControl.InputManager.ActiveDevice` → `InputDevice` con `LeftStickButton`, `RightStickButton`, `DPad*`, `Action1/2`, `LeftBumper` / `RightBumper`, `LeftTrigger` / `RightTrigger`.
- La UI usa `InControl.HollowKnightInputModule` (`UIManager.inputModule`).
- **Bloqueo actual del menú del mod:** `HeroActions.Enabled = false` y `ClearInputState()`; se reactiva cuando se sueltan todos los botones. **Pendiente comprobar** que bloquea también la navegación de los menús del juego.

## Pausa y tiempo *(estático)*

- `GameManager` (singleton `instance` / `SilentInstance`): `GameState`, `isPaused`, `IsGamePaused()`, `SetPausedState`, `SetTimeScale(...)` (varias sobrecargas, también corrutinas).
- El menú del mod pausa con `Time.timeScale = 0` y solo lo restaura si sigue en 0 (por si el juego lo ha cambiado entretanto).

## Cinemáticas *(estático)*

- `CinematicPlayer`: `myRenderer` (MeshRenderer donde se ve el vídeo), `autoScaleToHUDCamera`, `disableGameCam`, `videoType`, `cinematicVideoPlayer`.
- `TeamCherry.Cinematics.DesktopCinematicVideoPlayer` / `EmbeddedCinematicVideoPlayer`.

## Pendiente de completar con el volcado F12 *(en vivo)*

1. API gráfica (D3D11 / D3D12) y pipeline.
2. Lista de cámaras con depth, culling masks, FOV y Z.
3. Distribución de Z de los renderers (fondo / jugable / primer plano) en 2 o 3 zonas distintas.
4. Canvas y sus modos (`ScreenSpaceOverlay` / `ScreenSpaceCamera`) en el juego, la pausa, el inventario y el mapa.
5. Resultado de la prueba de paralaje: ¿se mueven el fondo y el primer plano de forma distinta?
