# Notas del juego

Lo que sabemos de Silksong para el mod de VR. **Estático** = sacado de los metadatos de los DLL con `tools/TypeDump` (sin ejecutar nada). **En vivo** = confirmado en el juego con el volcado F12 o con UnityExplorer.

## Instalación y motor *(en vivo)*

| Dato | Valor |
|---|---|
| Carpeta | `E:\SteamLibrary\steamapps\common\Hollow Knight Silksong` |
| Steam AppID | 1030300 |
| Unity | **6000.0.61f1** desde la actualización grande (antes 6000.0.50f1, rama `uum-100966-branch1`), **Mono**, 64 bits |
| BepInEx | 5.4.23.6 x64: carga bien y no hace falta tocar `BepInEx.cfg` |
| Input clásico de Unity | Disponible (UniverseLib inicia "Legacy Input support") |
| Ensamblados | Código del juego en `Assembly-CSharp.dll`; **InControl va dentro de `Assembly-CSharp.dll`**; tk2d en `TeamCherry.TK2D.dll`; vídeos en `TeamCherry.Cinematics.dll` |
| Pipeline | **Built-in** (confirmado con F12) |
| API gráfica | **Direct3D 11** (feature level 11.1), confirmado con F12. La carpeta `D3D12/` no se usa por defecto. El nativo de OriVR (D3D11) sirve tal cual |
| Otros | Hay un `openvr_api.dll` 2.5.1 con un `openvr_api.dll.x86.bak` al lado: parece que otro mod o herramienta lo sustituyó. No lo tocamos |

## Cámaras *(estático)*

- `GameCameras` (singleton: `GameCameras.instance` / `SilentInstance`; desde la actualización grande, ver al final, el mod lee el campo `_instance`):
  - `mainCamera`, `hudCamera`, `tk2dCam`, `cameraController`, `forceCameraAspect`, `cameraParent`, `canvasScaler`.
  - `IsInCinematic`, `OnCinematicBegin()` / `OnCinematicEnd()`: punto de enganche para las cinemáticas.
  - `MoveMenuToHUDCamera()` / `MoveMenuToMainCamera()`: los menús cambian de cámara (importante para la Fase 7).
  - **`SetOverscan(float)`**: el juego ya tiene overscan propio, que podemos aprovechar para el marco ampliado (Fase 8).
  - `HUDIn()` / `HUDOut()`, `IsHudVisible`.
- `ForceCameraAspect`: estáticos `CurrentMainCamFov`, `CurrentMainCamHeightMult` y `CurrentViewportAspect`; `SetOverscanViewport`, `SetFovOffset`, `SetExtraFovOffset`. La cámara principal es **en perspectiva con FOV**, y el paralaje es real (confirmado con la prueba de paralaje).
- `CameraController`: sigue al personaje con `dampTime`, `destination`, `xLimit`/`yLimit` y `sceneWidth`/`sceneHeight`. Esos límites sirven para el "Limitar a la sala" del head tracking (Fase 6).

## Entrada *(estático)*

- `InputHandler`: campo `inputActions` (`HeroActions : InControl.PlayerActionSet`). Métodos `StopAcceptingInput` / `StartAcceptingInput`, `StopUIInput` / `StartUIInput`, `PreventPause` / `AllowPause`.
- `InControl.InputManager.ActiveDevice` → `InputDevice` con `LeftStickButton`, `RightStickButton`, `DPad*`, `Action1/2`, `LeftBumper` / `RightBumper`, `LeftTrigger` / `RightTrigger`.
- La UI usa `InControl.HollowKnightInputModule` (`UIManager.inputModule`).
- **Bloqueo actual del menú del mod:** `HeroActions.Enabled = false` y `ClearInputState()`; se reactiva cuando se sueltan todos los botones. Confirmado en el juego: el menú del mod pausa y bloquea la entrada.

## Pausa y tiempo *(estático)*

- `GameManager` (singleton `instance` / `SilentInstance`): `GameState`, `isPaused`, `IsGamePaused()`, `SetPausedState`, `SetTimeScale(...)` (varias sobrecargas, también corrutinas).
- El menú del mod pausa con `Time.timeScale = 0` y solo lo restaura si sigue en 0 (por si el juego lo ha cambiado entretanto).

## Cinemáticas *(estático)*

- `CinematicPlayer`: `myRenderer` (MeshRenderer donde se ve el vídeo), `autoScaleToHUDCamera`, `disableGameCam`, `videoType`, `cinematicVideoPlayer`.
- `TeamCherry.Cinematics.DesktopCinematicVideoPlayer` / `EmbeddedCinematicVideoPlayer`.

## Resultados del volcado F12 *(en vivo, 2026-12-03)*

Equipo de pruebas: RTX 3070 8 GB, monitor 2560x1440 a 240 Hz en ventana a pantalla completa, mando Xbox. Volcados en Tut_01 (juego, pausa e inventario) y en Menu_Title.

### Cámaras del mundo: tres cámaras encadenadas, todas hijas de `tk2dCamera`

| Cámara | Depth | Proyección | Near–far | Destino | Qué dibuja |
|---|---|---|---|---|---|
| `CameraParent/tk2dCamera/Darkness Camera` | 40 | perspectiva, FOV 24 | 10–1000 | RT `DarknessCameraEffect` | Solo `TransparentFX`: máscara de oscuridad |
| `CameraParent/tk2dCamera/BlurCamera` | 45 | perspectiva, FOV 24 | **57.11–1000** | RT `LightBlurredBackground`, **640x360** | **Todo el fondo lejano** (z > ~19), difuminado |
| `CameraParent/tk2dCamera` (principal) | 50 | perspectiva, FOV 24 | **10–57.11** | pantalla | Plano jugable y primer plano; pega el fondo difuminado con `BlurPlane` |
| `HudCamera` | 100 | **ortográfica**, size 8.71 | 0.3–1000 | pantalla | HUD, inventario, mapa, menús (`UI`) |
| `Map Camera` / `Decorator Camera` | 90/91 | ortográfica | | RT | Mapa (solo activas con el mapa abierto) |

- La cámara principal está en **z = -38.10**; el plano jugable (Hornet, terreno), en **z ≈ 0**, es decir, a 38 unidades.
- Rango de Z de los renderers: de **-24** (primer plano) a **+153** (fondo lejano). La profundidad está repartida de forma continua, y en el menú de título también.
- **Consecuencia para el estéreo (Fase 5):** para cada ojo hay que renderizar las tres cámaras (Darkness → Blur → principal) desde la posición de ese ojo, no solo la principal. El fondo sale de una RT de 640x360: hará falta una RT de Blur por ojo, y quizá subir su resolución.
- **Prueba de paralaje:** la v1 solo movía la cámara principal y lo hacía después de que BlurCamera ya hubiera dibujado, así que el fondo quedaba fijo. La v2 mueve `tk2dCamera` (y sus hijas) durante el render de cada cámara del conjunto, y así el fondo y el primer plano se desplazan con su profundidad. **El paralaje es real en todas las capas del mundo.**

### HUD y menús

- `HudCamera` es **ortográfica**: el HUD y los menús no tienen paralaje propio. En la Fase 7 se necesita el enfoque por capas de Sterallax (desplazar por ojo).
- **Inventario:** la cámara principal se **desactiva** (`activa=False`) y solo quedan BlurCamera (el mundo difuminado de fondo) y HudCamera. Los renderers del inventario van en la sorting layer `Inventory`, capa `UI`.
- Canvas: `UICanvas` (ScreenSpaceCamera → HudCamera, planeDistance 20), `GenericMessageCanvas` (ScreenSpaceCamera, 10), y `LoadingCanvas` y `AchievementCanvas` (**ScreenSpaceOverlay**: no pasan por ninguna cámara; habrá que reenviarlos a mano).
- Sorting layers, de atrás adelante: `Far BG 2`, `Far BG 1`, `Mid BG`, `Immediate BG`, `Actors`, `Player`, `Tiles`, `MID Dressing`, `Immediate FG`, `Scene Border`, `Far FG`, `Vignette`, `Over`, `HUD`, `Inventory`.

### Otros

- `vSyncCount=0`, `targetFrameRate=-1`: el juego no limita los FPS. Bien para VR.
- `fixedDeltaTime = 0.02` (50 Hz de física).
- Los volcados se hicieron desde el menú del mod, por eso `timeScale=0` (la pausa del mod).

### Fondo difuminado: BlurPlane *(volcado 14:46)*

- `BlurPlane` es un objeto raíz (**no** es hijo de la cámara), en z = 19 (justo en el corte near/far de 57.1 respecto a la cámara), con una posición X/Y que no está centrada en la cámara.
- Material `ScreenSpaceBlit`, shader **`Custom/Screen-Space Blit`**, textura `LightBlurredBackground`: el plano solo sirve para que se dibuje algo, y el shader pega la RT de BlurCamera **en coordenadas de pantalla**. Su posición en el mundo no importa.
- `CameraBlurPlane` (en la cámara principal) aparece desactivado; parece que solo prepara el plano.
- **Consecuencia:** el paralaje del fondo sale entero de cómo se renderiza BlurCamera. Con la prueba corregida, el fondo se desplaza.
- **Requisitos para el estéreo (Fase 5):**
  1. Una RT de Blur **por ojo**, renderizada desde la posición de ese ojo antes que la cámara principal del mismo ojo.
  2. BlurCamera tiene que usar **la misma matriz de proyección** (off-axis) que la cámara principal de ese ojo. Si no, el blit en pantalla no casa con el primer plano.
  3. Darkness Camera igual (su RT se combina también en pantalla).
  4. Plantearse subir la RT de Blur de 640x360 a algo más alto en VR (opción de calidad).

### El corte entre fondo y primer plano cambia en cada escena

| Escena | Corte (far de la principal = near de Blur) | BlurPlane |
|---|---|---|
| Tut_01 | 57.11 | raíz, a la distancia del corte |
| Abyss_12 | 43.25 | raíz, a la distancia del corte |
| Opening_Sequence (texto del prólogo) | 36.77 | `Sequence/Excerpt/BlurPlane`, de la propia escena |
| Opening_Sequence (vídeo) | **sin corte**: principal 10–1000, Blur 1000–1000, BlurPlane desactivado | |

- **Consecuencia:** el estéreo no puede dar por hecho el valor 57.11. En cada frame hay que copiar a las cámaras de cada ojo los near/far que el juego haya puesto en sus cámaras.

### Mapa *(Abyss_12)*

- La cámara principal se **desactiva**, igual que en el inventario. Se activan `Map Camera` (depth 90, ortográfica, 42–50) y `Decorator Camera` (91, ortográfica, 30–42), que dibujan a RT (`CameraRenderToMesh`). HudCamera pega esas RT en el inventario.
- Unos 345 renderers en `HUD | UI` (el mapa en sí) y el marco en `Inventory | UI`, con z de -31 a 103.
- Canvas en modo **WorldSpace** bajo HudCamera: la leyenda del mapa (`Map Key/Backboard Canvas`, sorting `Inventory`) y los iconos de herramientas del HUD (`Tool Icon N/D/U`, sorting `HUD`).
- **Para la Fase 7:** mapa e inventario son "menú a pantalla completa sobre el mundo difuminado" y van por HudCamera, que es ortográfica. Basta con una profundidad de menú por ojo.

### Cinemáticas *(Opening_Sequence)*

- `GameState = CUTSCENE`, `GameCameras.IsInCinematic = true`, **HudCamera desactivada**.
- `UICanvas` y `GenericMessageCanvas` pasan a **`cámara = tk2dCamera`** (`MoveMenuToMainCamera`): durante la cinemática los textos se dibujan con la cámara del mundo.
- El vídeo es un renderer del mundo (`Sequence/Intro/Cinematic`) en **z = 0**, es decir, en el plano jugable. En estéreo quedará justo sobre el stage, sin paralaje, sin hacer nada especial. Solo hay que comprobar que llena el marco.
- Las secuencias de texto (`Prologue Excerpt`) son sprites del mundo entre z -7 y +8: tendrán algo de 3D.
- **El juego cambia `vSyncCount = 4` y `targetFrameRate = 30` durante el vídeo** y luego los restaura. Para la Fase 8 está confirmado que, mientras VR esté activo, hay que vigilarlos y volver a anularlos (como hace OriVR).

## Pendiente (no bloquea la Fase 4)

1. Volcado en una tienda (no se pudo hacer en esta sesión). Se puede dejar para la Fase 7.
2. Comprobar con la prueba de paralaje que no aparecen bordes ni huecos en los lados del fondo con desplazamientos grandes (±2 o ±3).

## VR: prueba de la Fase 4 *(en vivo, 2026-12-03)*

Patrón de prueba rojo/azul en el casco: **se ve bien** (orientación correcta con «Invertir imagen vertical» = Sí, ojos correctos).

| Dato | Valor |
|---|---|
| Runtime | SteamVR/OpenXR 2.19.6 (`steamxr_win64.json`, el runtime activo; no hizo falta el fallback) |
| Casco | "SteamVR/OpenXR : cv", vendor 10462 (0x28DE, Valve): **Steam Frame**, a **120 Hz** |
| GPU | RTX 3070; el casco pide la misma GPU que el juego (mismo LUID) |
| Resolución recomendada | **2480x2480 por ojo** |
| Textura de ojo de Unity | formato 27 = `R8G8B8A8_TYPELESS` (no hace falta el fallback de formato) |
| Swapchain | formato 29 = `R8G8B8A8_UNORM_SRGB` |
| Espacio de color de Unity | **Gamma** (como Ori: los bytes se copian tal cual a la swapchain sRGB) |
| Modos de fondo | opaque, alpha_blend (el «Transparent» funcionaría con alpha blend) |
| Capa usada | Panel (quads), modo Auto en SteamVR |
| Ritmo | 120 pares/s estables, **0 frames saltados** en ~90 s; parar y volver a arrancar funciona |

Para la Fase 5:
- Con 2480 px por ojo y un stage de 2,2 m a 1,7 m, el ancho de imagen que iguala la densidad del casco será mayor que los 1920 actuales: hay que calcularlo como `UpdateResolution` de OriVR.
- Con 120 Hz y dos renders del juego por frame (cada uno de tres cámaras), el presupuesto es de 8,3 ms por frame. Será el primer punto que medir.
- Falta probar el modo Steady (capa de proyección) en SteamVR.

## VR: Fase 5, juego en estéreo *(en vivo, 2026-12-03)*

Probado en el Steam Frame a 120 Hz con SteamVR. Herramientas: **F11** guarda la imagen de cada ojo (y del menú) en
`SilksongVR_Debug/eyes_*.png` y escribe en el log la separación entre ojos en píxeles y a qué distancia se ve cada
profundidad; **F9** guarda una ráfaga del ojo izquierdo (24 imágenes en ~2 s) con el estado de las cámaras por imagen.

| Problema | Causa | Arreglo |
|---|---|---|
| Objetos que saltaban entre fondo difuminado y primer plano al acercar la cabeza | near/far son relativos a la cámara; moverlos solo en la matriz de proyección no basta: Unity descarta objetos con las propiedades `nearClipPlane`/`farClipPlane`, y quedaba una franja junto al corte que ninguna cámara dibujaba | por ojo se mueven también las propiedades y se fija `cullingMatrix` (corte fijo al mundo) |
| Menú del mod invisible o del revés | `ScreenCapture.CaptureScreenshotIntoRenderTexture` copia la pantalla antes de OnGUI: el menú no salía en la captura | MenuUI dibuja el panel también en su propia RT (IMGUI con `RenderTexture.active`) |
| 20 ms por los ojos en el menú de título | HudCamera dibujaba a dos tamaños por frame (ojo y monitor) y los canvas se reconstruían enteros | el HUD se dibuja al tamaño de la pantalla y se reduce |
| Tirones al mover la cabeza | modo de imagen Panel (quads) en SteamVR | Auto = Steady |
| Se perdía el 3D al abrir/cerrar el inventario | `DisplayFrozenCamera` renderiza una foto plana de la cámara principal, pausa y la muestra difuminándose en `Inventory ScreenPlane` (capa UI) | mientras se ve, el mundo se sigue dibujando por ojo y el plano recibe esa imagen (difuminado propio) |
| Poca profundidad con valores altos | separación en el stage = IPD · Separación · g(z), g(z) = 1 − (dist+planeZ)/(dist+z), sin depender del tamaño del stage; por encima de la IPD los ojos divergen | por defecto Profundidad 1,2 y Salir de la pantalla 0,3; opción «Limitar el fondo lejano» (desactivada: se prefiere sin recorte) |

- Coste: ~1,7 ms de CPU por los dos ojos en juego (~1 ms en el título); 120 frames/s estables.
- El personaje ya interpola su Rigidbody2D (`Interpolate`); físicas a 50 Hz.
- Pendiente para la Fase 7: inventario y mapa siguen sin profundidad propia (el HUD va sobre el stage).

## VR: Fase 6, head tracking *(en vivo, 2026-12-03)*

Probado en el Steam Frame: asomarse, límite a la sala, Follow/Lock y recentrado con teclado y LB+RB funcionan, sin
errores en el log. Ajustes que eligió el usuario: escala 7 uds/m, suavizado 0,8, tiempo de Follow 5 s, modo Lock.
- El límite usa `CameraController.KeepWithinSceneBounds` sobre el movimiento de la cabeza (no sobre la separación entre
  ojos); si la cámara del juego ya está fuera de los límites, no se recorta.

## VR: Fase 7 (HUD, menús, cinemáticas, cargas)

| Problema | Causa | Solución |
|---|---|---|
| HUD/menús planos sobre la pantalla | HudCamera es ortográfica | `HudLayers`: desplazamiento horizontal por ojo y categoría (HUD, UI, menús); los fundidos de pantalla completa se quedan fijos |
| LoadingCanvas y AchievementCanvas no llegan al casco | Son ScreenSpaceOverlay | `OverlayCanvases`: pasan a ScreenSpaceCamera sobre HudCamera mientras la VR está activa; se reenganchan si HudCamera se destruye |
| Patrón de prueba al volver al título | `GameCameras.SilentInstance` apunta a la copia destruida | `GameRefs.Cameras` busca la copia nueva en la escena (como mucho una vez por segundo) |
| Negro en cargas y en los logos del arranque (`Pre_Menu_Intro`) | No hay GameCameras; la escena tiene sus propias cámaras | `FallbackUi`: dibuja en plano las cámaras activas de la escena y los canvas sin cámara |

## VR: Fase 8 (ritmo y rendimiento)

Medido en el Steam Frame (SteamVR 2.19.6, RTX 3070, Resolución 200 %, 3376x1899 por ojo):

- XR_FB_display_refresh_rate está disponible, pero SteamVR solo ofrece 120,0 Hz: la opción «Frecuencia del casco» no cambia nada en este casco.
- En juego van 120 fps estables. Los ojos cuestan unos 2,7 ms de CPU (mundo 2,0 y HUD 0,5) y no se pierde ningún frame mientras se juega.
- Solo se pierden frames al cambiar de sala: unos 10 (un parón de unos 100 ms). En las cargas largas se pierden más de 100 (entre 330 y 350 ms). Es la carga de escena del juego, y la imagen la mantiene el reproyectado de SteamVR.
- «Frames largos» (más de 1,5 periodos en el hilo principal) son entre 10 y 15 cada 5 s, con el peor de unos 17 ms, sin frames perdidos: SteamVR los absorbe.
- El ritmo del casco (`Time.captureDeltaTime` según la hora prevista de cada imagen) no cambia la irregularidad que mide MotionProbe, que se queda en un 40–50 %. Esa irregularidad es el seguimiento suavizado de la cámara del juego, no el ritmo de los frames.

## VR: Fase 9 (extras de imagen)

- Sonidos del menú del mod (adaptados de OriVR), HUD F10 dentro del casco y repaso de textos: probado y correcto.
- **Pantalla ampliada / ultrapanorámica (descartada).** Se probó a ensanchar el frustum de los ojos para ver más escenario, primero agrandando el stage y después solo a lo ancho con una imagen de ojo más ancha. En el casco, la imagen salía estirada en vez de mostrar más contenido.
  - Sospecha, sin confirmar: `tk2dCamera.OnPreCull` (`UpdateCameraMatrix`) y `CameraRenderScaled.OnPreCull` rehacen la cámara a la resolución de pantalla (16:9) en cada render.
  - Para retomarlo habría que confirmarlo con capturas F11 y parchear esos dos métodos mientras se dibujan los ojos.
  - Más tarde se confirmó lo de `tk2dCamera.UpdateCameraMatrix` (quitaba la proyección de cada ojo): lo evita `Tk2dProjection` con la opción «Proyección de cada ojo». La pantalla ampliada no se ha vuelto a probar.

### Ideas 3: relieve de personajes y profundidad del primer plano (descartadas)

Se probó a mover en Z, solo mientras se dibujaban los ojos, a Hornet y los enemigos (relieve) y la decoración de delante del plano jugable (primer plano), escalándolos para que el ojo central los viera igual, y devolviéndolos después. En el casco afectó a la física: Hornet iba lenta y a tirones (el transform de un Rigidbody2D interpolado se devolvía a la pose interpolada y la física la copiaba al cuerpo), y ni guardando y devolviendo la posición del cuerpo con `Physics2D.SyncTransforms` quedó bien. Conclusión: no mover transforms del juego durante el render; si se retoma, tendría que ser sin tocar los objetos (otra cámara o capa, o en el shader).

## Actualización grande del juego *(en vivo, 2026-12-11)*

Unity 6000.0.61f1, SteamVR/OpenXR 2.19.6. Todos los parches de Harmony se aplican y la curva de profundidad engancha sin firmas inutilizables; SteamVR recomienda ahora **3172 px por ojo** en el Steam Frame (antes 3708).

| Cambio del juego | Efecto en el mod | Arreglo |
|---|---|---|
| `HeroController.SilentInstance`, `GameManager.SilentInstance`, `GameCameras.SilentInstance` y `UIManager.instance` llaman a `FindObjectOfType` cuando el objeto no existe (visto en los metadatos con la herramienta propia, decodificando las llamadas genéricas). | En el título no hay héroe y en la intro no hay cámaras: unos 2 ms por cada consulta, el título a 72–82 frames/s. | `GameRefs` lee el campo estático privado `_instance` de los cuatro tipos; solo las cámaras se buscan si faltan, como mucho una vez por segundo. `HeroController.UnsafeInstance` y `GameManager.UnsafeInstance` también existen. |
| Una tercera cámara con `CameraRenderToMesh`: `Camera Group Offset/Ink Camera` (depth 90), además de `Game Map Rendering/Map Camera` (90) y `Decorator Camera` (91). | El relieve del mapa tomaba la primera por profundidad como cámara del mapa y buscaba las piezas en el padre equivocado: 0 piezas. | `MapRelief` elige Map Camera y la que contiene «Decor» por nombre y escribe en el log las cámaras que encuentra. |

### Lo que cuesta buscar por la escena *(desglose de CPU del log)*

| Búsqueda | Coste | Ahora |
|---|---|---|
| `FindObjectsByType<PromptMarker>` (carteles del mundo), cada segundo | ~7 ms | Parches en `PromptMarker.OnEnable` / `OnDisable` / `OnDestroy` (`SceneRegistry`). |
| `FindObjectsByType<DisplayFrozenCamera>` con inactivos (inventario) | ~10 ms | Parches en `DisplayFrozenCamera.Awake` y `Freeze` (el método que toma la foto). |
| Grupos de HudCamera con todos sus renderers, también los ocultos del inventario | ~4 ms | Al cambiar de escena, si un grupo desaparece y cada 30 s. |
| `FindObjectsByType<Canvas>` | <1 ms | Al cambiar de escena y cada 5 s. |
| Medida de la sala (`RoomDepth`) | ~3,5 ms | Solo al entrar en una sala. |

Resultado: de 14–17 frames largos cada 5 s a 0–2, y los que quedan son del propio juego o de una recogida de basura. Al cambiar de sala sigue habiendo un frame de 130–140 ms: es la carga de escena del juego.

