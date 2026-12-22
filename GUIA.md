# Silkweave VR (SilksongVR): guía y fases de desarrollo

Mod de realidad virtual para **Hollow Knight: Silksong** que combina:

- **OriVR** (scubasteve2365, licencia MIT): estéreo VR *real* a través de **OpenXR**. Ambos ojos se renderizan desde el mismo tick del juego y el juego se ve como un "diorama" flotante con profundidad de verdad.
- **Sterallax6DOF v0.3.7** (SadMonsterParty, Nexus 1182): estéreo por paralaje en SteamVR con **head tracking 6DOF**, pantalla virtual configurable, profundidad separada para HUD/UI/menús, cinemáticas, overscan y menús por mando.

## Estado actual *(12 de diciembre de 2026)*

- **Fases 0 a 9 terminadas** y ampliadas con varias rondas de ideas (sección 5): el juego es jugable en VR con 3D, head tracking, HUD y menús con profundidad, entorno y partículas. Probado en un **Steam Frame a 120 Hz** con SteamVR y una RTX 3070: 115–120 frames/s en partida y casi ningún frame largo.
- Funciona con la **actualización grande del juego** (Unity 6000.0.61f1). Lo que esa actualización rompió y cómo se arregló está en la sección 4 (Desarrollo) y en `docs/game-notes.md`.
- Menú del mod con **niveles** (Fácil, Medio, Avanzado), **asistente de primera vez**, **perfiles propios** y **restablecer** por opción o por pestaña.
- **Fase 10 en marcha:** versión 1.0.0 con instalador (`install/Instalar Silkweave VR.bat`), paquete (`install/make_package.py`), textos para el jugador en español e inglés y matriz de pruebas (`docs/pruebas.md`). El instalador está probado en una carpeta falsa; faltan la prueba en el juego, otros cascos y la publicación. La versión sin PC del Steam Frame está **aparcada**: se probó (de ~26 a 54–63 fps en Songclave, ver `docs/steam-frame-standalone.md`), pero se quitó del README y de los textos del jugador; la guía se queda para retomarla. El instalador de Linux (`install/instalar-linux.sh`, en `SilkweaveVR-<versión>-linux.tar.gz`, experimental, con una ventana hecha con Avalonia en `install/linux-ui` que solo llama al script) es para PC con Linux, Proton y SteamVR, y sirve también en el Frame. «Bajo consumo», el fondo y el HUD compartidos y la detección de Proton siguen en el mod.
- **Pendiente:** el resto de la Fase 10 y las ideas sin hacer de la sección 7.

---

## 1. Qué hace cada mod de referencia

### 1.1 OriVR (código abierto, en GitHub)

| Pieza | Archivo | Qué hace |
|---|---|---|
| Plugin BepInEx | `src/Plugin.cs` | Config (`Config.Bind`), arranque automático de VR, parches Harmony (telemetría, post-procesado, pérdida de foco, crossfades). |
| Rig XR | `src/XrRig.cs` | Renderiza la cámara del juego **una vez por ojo** en el mismo tick y pasa las dos texturas al DLL nativo. Geometría del "stage" (rectángulo fijo en la sala). Ritmo: **un tick de juego por frame del casco**, con *frame catch-up*. Fuerza VSync off. |
| Nativo OpenXR | `native/OriVRNative.cpp` | C++/D3D11: sesión OpenXR, swapchains, `xrWaitFrame`/`xrLocateViews`, capa de proyección ("Steady") o quad ("Panel"), *surround* (negro/verde/transparente), sharpening tipo CAS, detección de runtime (SteamVR / Virtual Desktop), lector HID de mandos PlayStation. |
| Menú VR | `src/MenuUI.cs`, `MenuSound.cs` | Menú propio dentro del casco (pestañas Stage / Picture / Menu), se abre con L3+R3 o con Insert. |
| Input | `src/PadBridge.cs` | Parchea la entrada del juego: bloquea el juego con el menú abierto y traduce DualSense/DS4 a Xbox. |
| Laboratorio | `RenderTests.cs`, `LabTools.cs`, `SpeedTest.cs` | Capturas, pruebas de igualdad entre ojos, pruebas de velocidad. |
| Instalador | `install/` | `.bat` que encuentra el juego por Steam e instala BepInEx + mod, y `make_package.py` para empaquetar. |

Limitaciones de Ori que **no** aplican a Silksong: Ori es 32 bits (runtime OpenXR de 32 bits, nada de DLSS). Silksong es **64 bits**, lo que lo simplifica.

### 1.2 Sterallax6DOF (DLL cerrado de la carpeta seleccionada)

Solo hay un `Sterallax6DOF037.dll` (ensamblado .NET, plugin BepInEx). De sus metadatos y cadenas se deduce:

| Función | Detalles observados |
|---|---|
| Runtime | **OpenVR** (SteamVR), no OpenXR. Crea un **overlay estéreo SBS** (`SideBySide_Parallel`) y lo coloca con `SetOverlayTransformAbsolute`. Solo SteamVR. |
| Estéreo | RT por ojo (`LeftEye`, `RightEye`, `CenterEye`, `NoHeadLeft/Right`, `SBS`), separación de ojos ajustable (`+/-`). |
| Head tracking 6DOF | El movimiento de la cabeza desplaza la cámara del juego (escala "world-units/m", `Num1/4`), recentrado (`Num0`, RT en menús). |
| Pantalla virtual | Diagonal (`Num7/8`) y distancia (`Num6/9`); modo **FOLLOW** (sigue la cabeza) o **LOCK** (fija en la sala), con *snaps* de horizonte y giro. |
| Overscan | Marco al 150 % ampliando el viewport del `tk2dCamera` / `ForceCameraAspect` (`NumEnter`). |
| HUD | Detecta los renderers del HUD por *sorting layers* y los desplaza con una profundidad propia (`[`/`]`). |
| Menús | Profundidad aparte para menús, créditos, tienda, inventario, mapa (`o`/`p`); reconoce `Inventory Menu(Clone)`, `Shop Menu`, `Quest Menu`, `Tool Menu`, `Equip Menu`… |
| Cinemáticas | Detecta `CinematicPlayer` y las pasa en mono, corrigiendo la escala del quad. |
| Mando | L3+R3 1 s = estéreo ON/OFF; en menús de título/pausa: LT seguir/fijar, RT recentrar, Quick Map / Skill-Tool = intensidad. Usa `InControl` (`HeroActions`). |
| Diagnóstico | F10 HUD de depuración, F12 volcado completo (cámaras, canvas, capas, timescale) a `Sterallax6DOF_Debug/`. Compatibilidad con DebugMod. |
| Ajustes | `Sterallax6DOF_settings.txt` propio. |

> **Licencia:** Sterallax6DOF es gratuito pero **no** es código abierto. Úsalo solo como **referencia de comportamiento** (qué hace, qué teclas, qué problemas resuelve). No descompiles su código para copiarlo. Si quieres reutilizar algo concreto, pide permiso a SadMonsterParty. OriVR es MIT: se puede reutilizar y adaptar **conservando su aviso de copyright y licencia**.

---

## 2. Arquitectura

Base técnica de **OriVR** (OpenXR, estéreo real desde un tick, nativo C++) más las **funciones de usuario de Sterallax** (6DOF, HUD/menús/cinemáticas, follow/lock, overscan, controles).

```
SilksongVR/
├─ SilksongVR.csproj           (BepInEx 5, x64, netstandard2.1)
├─ src/
│  ├─ Plugin.cs                 arranque, registro de todas las opciones, pestañas y niveles, Harmony
│  ├─ Game/
│  │  ├─ GameRefs.cs            héroe, GameManager, UIManager y GameCameras sin búsquedas por la escena
│  │  ├─ SceneRegistry.cs       carteles del mundo y pantallas congeladas, apuntados al aparecer
│  │  ├─ HudLayers.cs           profundidad y relieve de HUD, UI, menús y textos (HudCamera)
│  │  ├─ MapRelief.cs           relieve del mapa (Map Camera y Decorator Camera por ojo)
│  │  ├─ FrozenView.cs          inventario: el mundo por ojo detrás de la foto congelada
│  │  ├─ OverlayCanvases.cs     canvas ScreenSpaceOverlay → HudCamera
│  │  ├─ FallbackUi.cs          cargas y logos sin GameCameras
│  │  ├─ RoomDepth.cs           profundidad de cada sala (profundidad automática, textos según la escena)
│  │  ├─ GameBursts.cs          golpes, curación, objetos y bancos → chispas y ráfagas
│  │  ├─ Mood.cs                la sala reacciona (bancos, cinemáticas, daño)
│  │  ├─ MotionProbe.cs         mide la irregularidad del movimiento de cámara y personaje
│  │  ├─ QuickMapState.cs       mapa rápido abierto o cerrado
│  │  ├─ Diagnostics.cs         volcado F12 y HUD F10
│  │  └─ Checks.cs              mods en conflicto, prueba de velocidad, pérdida de foco
│  ├─ Xr/
│  │  ├─ XrRig.cs               sesión, stage, head tracking, Follow/Lock, ritmo de frames (desde OriVR)
│  │  ├─ EyeRenderer.cs         render por ojo de las cámaras del mundo y del HUD
│  │  ├─ Tk2dProjection.cs      evita que tk2dCamera rehaga la proyección de cada ojo
│  │  ├─ DepthCurve.cs          curva de profundidad y sombras en la GPU (control del gancho D3D11)
│  │  ├─ PerfProbe.cs           desglose de CPU del log
│  │  └─ NativeBridge.cs        carga del DLL nativo + delegados
│  ├─ UI/
│  │  ├─ MenuUI.cs              menú VR (desde OriVR), niveles, asistente, restablecer, avisos
│  │  ├─ MenuSound.cs           sonidos del menú (desde OriVR)
│  │  ├─ Loc.cs                 textos del menú en inglés
│  │  ├─ Shortcuts.cs           atajos de teclado y de mando
│  │  └─ InputBridge.cs         InControl: L3+R3, navegación, bloqueo del juego
│  └─ Util/
│     ├─ Settings.cs            registro de opciones sobre Config.Bind
│     └─ Profiles.cs            perfiles propios (silksongvr.perfilN.txt)
├─ native/
│  ├─ CMakeLists.txt            (x64)
│  └─ SilksongVRNative.cpp      port de OriVRNative.cpp a 64 bits + vista del casco (entorno, partículas, curva de profundidad)
├─ install/
│  ├─ Instalar Silkweave VR.bat   instalar, actualizar, desinstalar (desde el de OriVR); español o inglés según Windows
│  ├─ make_package.py           compila y monta build/package/SilkweaveVR-<versión>.zip
│  ├─ LEEME.txt, README.txt     textos para el jugador ({VERSION} se rellena al empaquetar)
│  ├─ THIRD-PARTY-NOTICES.txt   avisos del paquete
│  └─ licences/                 OriVR (MIT), OpenXR loader (Apache-2.0), BepInEx (LGPL-2.1)
├─ tools/TypeDump/              tipos y miembros de un DLL del juego sin ejecutarlo
├─ docs/game-notes.md           lo que sabemos del juego
├─ docs/pruebas.md              matriz de pruebas del paquete
├─ README.md, README.es.md      estado, jugar, controles, compilar y empaquetar
└─ THIRD-PARTY-NOTICES.txt      BepInEx, OpenXR loader, OriVR (MIT)
```

### Funciones: de dónde viene cada una

| Función | Origen | Notas |
|---|---|---|
| OpenXR (SteamVR, Virtual Desktop/VDXR, Quest, Pimax…) | OriVR | Sustituye al overlay OpenVR de Sterallax. |
| Estéreo real desde un tick | OriVR | La cámara de Silksong es en perspectiva con sprites a distintas Z, así que el paralaje es real. **Verificar en Fase 3.** |
| Stage/diorama, capa de proyección o quad | OriVR | "Steady" para VD, "Panel" para el resto. |
| Head tracking 6DOF que mueve la cámara | Sterallax | Encima del stage de OriVR. |
| Follow / Lock de la pantalla, distancia, tamaño | Sterallax + OriVR | OriVR ya tiene distancia/tamaño; añadir FOLLOW. |
| Profundidad independiente HUD / UI / menús | Sterallax | Clave en Silksong (HUD de máscaras, seda, menús de inventario). |
| Cinemáticas en mono | Sterallax | |
| Overscan 150 % | Sterallax | |
| Frame pacing (tick por frame + catch-up) | OriVR | |
| Sharpening CAS, Surround (passthrough verde) | OriVR | |
| Menú VR con mando, sonidos | OriVR | Con las opciones de Sterallax añadidas. |
| Atajos de teclado y de mando | Sterallax | Configurables. |
| Volcado de diagnóstico F12, HUD F10 | Sterallax | Reimplementado. |
| Mandos PlayStation | OriVR | Opcional, de baja prioridad (Steam Input lo cubre). |
| Sala virtual, luz ambiental, partículas, neblina, chispas | Propio | Lluvias de ideas (sección 5). Dibujado en el nativo, alrededor de la pantalla. |
| Profundidad automática, comodidad, textos en el plano jugable | Propio | Lluvias de ideas (sección 5). |

---

## 3. Fases

Cada fase termina con algo que se puede probar. No pases a la siguiente sin cumplir sus **criterios de salida**.

**Estado:** las Fases 0 a 9 están hechas (sus resultados en el casco, en `docs/game-notes.md`); se dejan aquí como registro del plan. Falta la Fase 10.

### Fase 0: Preparación del entorno *(1–2 días)*

1. Instalar Silksong (Steam) y **BepInEx 5 x64** en la carpeta del juego. Arrancar una vez para que genere `BepInEx/`.
2. Herramientas: Visual Studio 2022 con C++ y CMake, .NET SDK 8 (ya está instalado: 8.0.428), **dnSpyEx** o **ILSpy** para inspeccionar `Assembly-CSharp.dll` del juego, **UnityExplorer** (plugin BepInEx) para explorar la escena en vivo.
3. Descargar el **OpenXR loader** de Khronos (x64).
4. `git init` en este directorio, `.gitignore` (bin/obj/build) y copiar OriVR como referencia en `reference/OriVR` (o como submódulo).
5. Crear `THIRD-PARTY-NOTICES.txt` con la licencia MIT de OriVR desde el primer commit.
6. **No** instalar Sterallax6DOF a la vez que el mod en desarrollo (los dos tocan la cámara). Tenerlo en un perfil aparte para comparar.

**Salida:** BepInEx carga, UnityExplorer funciona, se ve la versión de Unity del juego en `BepInEx/LogOutput.log`.

### Fase 1: Esqueleto del plugin *(1 día)*

1. `SilksongVR.csproj`: `netstandard2.1`, `x64`, referencias a `BepInEx.dll`, `0Harmony.dll`, `UnityEngine*.dll`, `Assembly-CSharp.dll`, `InControl.dll` (desde `Hollow Knight Silksong_Data/Managed`) con `Private=false`. Propiedad `SilksongDir` como en `OriVR.csproj`.
2. `Plugin.cs` con `[BepInPlugin]`, `Config.Bind` para todos los ajustes (sección VR, Stage, HUD, HeadTracking, Menu), y `Harmony.PatchAll`.
3. Tarea de build que copia el DLL a `BepInEx/plugins/SilksongVR/`.

**Salida:** el log muestra "SilksongVR loaded" y el archivo `.cfg` se genera con valores por defecto.

### Fase 2: Menú de opciones del mod *(3–4 días)*

Se crea pronto para poder **ver y cambiar todas las opciones en vivo** mientras se desarrolla el resto, sin recompilar ni editar el `.cfg`. Al principio se dibuja en la pantalla del PC; cuando exista VR (Fase 5) se dibujará también en el casco.

1. **Registro de ajustes** (`Settings.cs`): cada opción se declara una sola vez (sección, nombre, tipo, rango, paso, valor por defecto, descripción) sobre `Config.Bind`. El menú, el `.cfg` y los atajos leen de ese registro, así que **cada fase posterior solo añade sus opciones al registro** y aparecen solas en el menú.
2. **Aplicación en vivo:** cada ajuste avisa al cambiar (evento `OnChanged`), y los sistemas aplican el valor en el momento. El guardado en `.cfg` va con un pequeño retardo para no escribir en cada pulsación.
3. **Menú** (`MenuUI.cs`, basado en el de OriVR): pestañas, filas con nombre + valor + descripción abajo, ←/→ para cambiar el valor, "Restablecer valores". La lógica (selección, navegación, valores) está separada del dibujo: de momento se dibuja con IMGUI en la pantalla del PC, y en la Fase 5 el mismo menú se dibujará sobre una `RenderTexture` para el casco. Pestañas desde el principio, aunque algunas estén vacías (el reparto actual, en 11 pestañas, está en la sección 4):
   - **Stage:** distancia, tamaño, profundidad, pop-out, follow/lock, recentrar.
   - **Profundidad:** HUD, UI, menús, intensidad general (las 3 profundidades de Sterallax).
   - **Head tracking:** escala, suavizado, overscan.
   - **Imagen:** resolución, sharpen, modo (Steady/Panel/Auto), surround, frame catch-up.
   - **Desarrollo:** volcado F12, HUD de depuración F10, FPS, estado de OpenXR, botones de prueba de cada fase.
   - **Menú:** tamaño, altura, sonidos, restablecer valores.
4. **Input básico** (`InputBridge.cs`): abrir/cerrar con **Insert** o **L3+R3**, navegar con flechas/Enter/Esc y con la cruceta/A/B del mando (InControl). Mientras el menú está abierto, el juego se pausa y no recibe entrada (primera versión sencilla; se afina en la Fase 3 cuando se conozca bien `InputHandler`).
5. **Atajos rápidos** al estilo Sterallax (teclado numérico y combinaciones de mando) generados desde el mismo registro y configurables en el `.cfg`.

**Salida:** en el juego en plano, Insert abre el menú; cambiar un valor se ve en el log al instante y se mantiene al reiniciar el juego.

### Fase 3: Investigación del juego *(3–5 días, crítica)*

Objetivo: mapear lo que Sterallax ya descubrió, pero con nuestras propias herramientas.

1. **Cámaras:** principal (`GameCameras`, `CameraController`), HUD (`HudCamera`), `tk2dCamera`, `ForceCameraAspect`. Anotar proyección (perspectiva u ortográfica), FOV, Z de la cámara, *culling masks* y profundidad.
2. **Profundidad de la escena:** rango de Z de fondos, gameplay y primer plano. Comprobar que mover la cámara en X produce paralaje correcto (si es así, el estéreo de OriVR funciona tal cual).
3. **HUD y UI:** sorting layers del HUD, canvas `ScreenSpaceOverlay` / `ScreenSpaceCamera`, menús (`Inventory Menu(Clone)`, `Shop Menu`, `Quest Menu`, `Tool Menu`, `Equip Menu`, menú de título y pausa), fundidos (`Screen Fader`, `Masker Blackout`).
4. **Cinemáticas:** `CinematicPlayer` y cómo dibuja el vídeo.
5. **Input:** `InputHandler`, `HeroActions` (InControl), cómo leer L3/R3, LT/RT, y cómo bloquear la entrada del juego mientras el menú del mod está abierto (equivalente a `PadBridge`).
6. **Tiempo y física:** `Time.timeScale`, `fixedDeltaTime`, sincronización propia del juego (OriVR tuvo que desactivar la de Ori).
7. **API gráfica:** confirmar D3D11 (OriVRNative usa D3D11; si fuese D3D12, hay que adaptar el nativo).
8. Escribir `Diagnostics.cs` con un volcado F12 a archivo (cámaras ordenadas por depth, canvas, sorting layers, timescale): será la herramienta de depuración de todo el proyecto. Se lanza también desde la pestaña **Desarrollo** del menú.
9. Afinar el bloqueo de entrada del menú del mod con los parches correctos sobre InControl / `InputHandler`.

**Salida:** documento `docs/game-notes.md` con nombres de tipos, rutas de GameObjects, capas y rangos de Z. Volcado F12 funcionando.

### Fase 4: Nativo OpenXR a 64 bits *(4–7 días)*

1. Portar `OriVRNative.cpp` → `SilksongVRNative.cpp` con CMake `-A x64` y el loader x64.
2. Quitar lo específico de 32 bits (comprobación de capas implícitas de 32 bits, fallback de runtime de 32 bits). Mantener: creación de sesión D3D11 sobre el device de Unity, swapchains, `xrWaitFrame` en el hilo principal, `GL.IssuePluginEvent` en el hilo de render, capa de proyección/quad, logs no fatales (si OpenXR falla, el juego sigue en plano).
3. `NativeBridge.cs`: carga con `LoadLibrary` + `GetProcAddress` (igual que OriVR, porque Mono no resuelve `DllImport` en la carpeta del plugin).
4. Prueba mínima: enviar dos texturas de color sólido distintas por ojo.

**Salida:** en SteamVR **y** en Virtual Desktop se ve un panel rojo en el ojo izquierdo y uno azul en el derecho, estable, sin cuelgues al salir.

### Fase 5: Estéreo del juego (diorama) *(5–8 días)*

1. Portar el núcleo de `XrRig.cs`: dos `RenderTexture`, renderizar la cámara principal dos veces por tick con cada ojo desplazado y **proyección off-axis** hacia el rectángulo del stage, para que el plano de gameplay (z≈0) quede en el stage, el fondo detrás y el primer plano delante.
2. Evitar el render plano original del juego (OriVR lo hace con parches de post-procesado) sin desactivar la cámara (`Camera.main` debe seguir existiendo).
3. Efectos que avanzan por frame (partículas, cola de comandos, velocidad de cámara): asegurar que el segundo ojo ve el mismo estado (ver los comentarios de OriVR sobre *plant sway* y velocidad de cámara).
4. Ajustes: distancia del stage, tamaño, profundidad (separación), pop-out.
5. Prueba de igualdad de ojos (ambos ojos en la misma posición → imágenes idénticas), como `RenderTests` de OriVR.
6. **Menú en el casco:** colocar la `RenderTexture` del menú de la Fase 2 delante del stage (en ambos ojos, sin paralaje) para ajustar todo sin quitarse el casco.

**Salida:** se juega Silksong en estéreo con profundidad correcta, sin parpadeo entre ojos, a la frecuencia del casco, y el menú del mod se ve y se usa dentro del casco.

### Fase 6: Head tracking 6DOF y modos de pantalla *(3–5 días)*

1. `HeadTracking.cs`: la pose de la cabeza (relativa al punto de recentrado) desplaza la cámara del juego con una escala `world-units/m` configurable (0 = desactivado). Esto da la sensación de "asomarse" al diorama, que es lo que caracteriza a Sterallax.
2. Recentrado: al arrancar (con splash breve), con un atajo y desde el menú.
3. Modos **LOCK** (stage fijo en la sala, por defecto) y **FOLLOW** (el stage sigue la cabeza con suavizado), con *snaps* de horizonte/giro.
4. Límites: evitar que el movimiento saque la cámara de los bordes de la sala del juego (recorte o "clamp").

**Salida:** al inclinarse se ve más del nivel por los lados, sin mareo; FOLLOW/LOCK y recentrado funcionan con teclado y mando.

### Fase 7: HUD, menús y cinemáticas *(5–8 días)*

1. `HudLayers.cs`: clasificar lo que se dibuja (mundo / HUD / menú / fundido), usando los datos de la Fase 3.
2. HUD (máscaras, seda, rosario, herramientas): profundidad propia y desplazamiento uniforme por ojo; opción de colocarlo algo por delante del stage.
3. Menús (inventario, mapa, tienda, misiones, pausa, título, créditos, objetos recogidos): profundidad de menú independiente; los canvas `ScreenSpaceOverlay` deben pasar a la RT de cada ojo.
4. Cinemáticas: detectarlas y mostrarlas en mono, centradas en el stage, corrigiendo la relación de aspecto.
5. Fundidos y blackout: que se apliquen a ambos ojos por igual.

**Salida:** ningún elemento de UI desaparece ni se ve doble en VR; las cinemáticas se ven bien.

### Fase 8: Ritmo de frames y rendimiento *(2–4 días)*

1. Un tick de juego por frame del casco, con *frame catch-up* (hasta N ticks si llega tarde) y detección de frecuencia real (lógica de OriVR para Steam Frame / VD).
2. Forzar VSync off y quitar el límite de FPS mientras VR está activo; vigilar que el menú del juego no los reactive.
3. Overscan 150 % (opcional): ampliar viewport/FOV para que el head tracking no muestre bordes negros.
4. Resolución por ojo calculada a partir de la densidad de píxeles del casco y el tamaño del stage (`UpdateResolution` de OriVR).
5. Perfilar: dos renders por tick; Silksong es más pesado que Ori en partículas.

**Salida:** 90 Hz estables en el equipo de pruebas, velocidad del juego correcta (comparar con un cronómetro).

### Fase 9: Imagen y extras *(3–4 días)*

**Estado:** hecha, y ampliada con las lluvias de ideas (sección 5). Todas las opciones están en la sección 4.

- Sharpening CAS (ya en el nativo de OriVR).
- Surround: negro / verde (chroma de Virtual Desktop para passthrough) / transparente.
- HUD de depuración F10 dentro del casco.
- Pulido del menú: sonidos (`MenuSound.cs` de OriVR), revisar textos y descripciones de todas las opciones.
- Opcional, **sin hacer**: mandos PlayStation sin Steam Input (lector HID de OriVR); Steam Input lo cubre.
- Opcional, **sin hacer**: DLSS/FSR ahora que el juego es de 64 bits (baja prioridad).

### Fase 10: Empaquetado, pruebas y publicación *(3–5 días)*

**Estado:** en marcha. Hechos los puntos 1, 2 y 4; la matriz (punto 3) está en `docs/pruebas.md`, con el instalador probado en una carpeta falsa; falta probar en el juego y en otros cascos, y publicar.

1. Instalador `.bat` (adaptado de OriVR): localizar Silksong por Steam, instalar BepInEx x64 si falta, copiar el mod, opción de desinstalar. Sin tocar archivos del juego. **Hecho:** `install/Instalar Silkweave VR.bat`.
   - Busca el juego en todas las bibliotecas de Steam (`libraryfolders.vdf`); si no, pide la carpeta. También acepta `install|uninstall|purge [carpeta]`.
   - BepInEx: si ya hay uno 5, no lo toca; si es BepInEx 6, se para. Si lo pone él, deja la marca `BepInEx\silksongvr-instalo-bepinex.txt`, y solo entonces lo quita al desinstalar, si no queda otro mod en `plugins` ni `patchers`. Al quitarlo borra solo lo que pone BepInEx: la carpeta se queda si hay otros ajustes.
   - Desinstalar guarda los ajustes y perfiles; con la casilla «borrar también mis ajustes» (o `purge`) los borra junto con `SilksongVR_Debug`.
   - **Ventana (WPF desde el mismo .bat):** con doble clic el .bat arranca PowerShell oculto, que abre una ventana oscura con la carpeta del juego («Cambiar…» elige el .exe), una lista de estado (juego, BepInEx, versión instalada del mod por hash, runtime de OpenXR, Sterallax, Control inteligente de aplicaciones), Instalar / Actualizar / Reinstalar, Desinstalar y el resultado. Si la ventana no puede abrirse, sale el menú de texto en una consola. Con argumentos (`menu`, `install`, `uninstall`, `purge`) funciona en la consola como antes. `SVR_SNAPSHOT` (y `SVR_CLICK`) guardan la ventana en un PNG sin enseñarla, para revisar el diseño.
   - Comprueba lo copiado (hash del mod), quita la marca de «descargado de Internet», enseña el runtime de OpenXR de 64 bits y avisa de Sterallax6DOF y del Control inteligente de aplicaciones.
2. `make_package.py` → zip con DLLs, `openxr_loader.dll`, licencias y README. **Hecho:** BepInEx sale de la carpeta del juego (cargador y `core`); el zip se revisa contra una lista de lo que no puede ir.
3. Matriz de pruebas (la actual, con resultados, en `docs/pruebas.md`):

| Escenario | SteamVR (Index/Pimax) | Virtual Desktop (Quest 3) |
|---|---|---|
| Arranque/salida, sin VR → juego en plano | | |
| Título → partida → pausa → inventario → mapa → tienda | | |
| Cinemáticas y créditos | | |
| Combate intenso (partículas) a 90 Hz | | |
| Head tracking, recentrado, follow/lock | | |
| Cambio de resolución/ventana en caliente | | |
| Mando Xbox / DualSense con Steam Input | | |

4. README en español e inglés, créditos (OriVR MIT, BepInEx LGPL, OpenXR Apache-2.0; mención a Sterallax6DOF como inspiración), y aviso de mod no oficial (sin archivos del juego). **Hecho:** `install/LEEME.txt` y `install/README.txt` en el zip, `README.md` (inglés, la portada) y `README.es.md` en el repositorio. El idioma del menú sale por defecto del de Windows.
5. Publicar en Nexus / GitHub Releases. El repositorio aún no tiene remoto.

---

## 4. Opciones del menú (estado actual)

El menú del mod se abre con **Insert** o **L3+R3** (mantenido) y todas las opciones se guardan en `BepInEx/config/silksongvr.mod.cfg`. Las secciones del `.cfg` no coinciden con las pestañas: las pestañas se reorganizan para que el menú se entienda, pero las secciones se dejan igual para no perder valores guardados.

**Nivel del menú** (primera fila de **General**): **Fácil** enseña lo básico para colocar la pantalla y ajustar el 3D, **Medio** añade lo más usado de cada pestaña y **Avanzado** lo enseña todo, también lo experimental y las pruebas. Las pestañas sin ninguna opción del nivel elegido no salen (en Fácil no se ven Partículas, Rendimiento ni Desarrollo). Las opciones ocultas siguen funcionando con su valor, y sus atajos también. Dentro de cada pestaña van primero las de Fácil, luego las de Medio y al final las de Avanzado. En la columna Nivel: F fácil, M medio, A avanzado. Una opción nueva sin nivel asignado sale en Avanzado.

**Restablecer una opción o una pestaña:** **Y** en el mando (triángulo en PlayStation) o **Supr** en el teclado devuelve la fila marcada a su valor por defecto; pulsarlo otra vez en la misma fila lo deshace. Las opciones que no tienen su valor por defecto llevan un **•** delante del nombre. La última fila de cada pestaña, **Restablecer esta pestaña**, devuelve todas sus opciones a su valor por defecto, también las que oculta el nivel del menú (no el nivel ni el idioma); pide una segunda pulsación en 3 s. «Restablecer valores» (Menú y atajos) sigue restableciéndolo todo.

Las marcadas como *Steady* solo funcionan con el modo de imagen Steady (el que se usa con Auto). Las marcadas como *experimental* se pueden quitar o cambiar.

### General
| Opción | Nivel | Qué hace |
|---|---|---|
| Nivel del menú | F | Fácil, Medio o Avanzado: cuántas opciones enseña el menú. |
| Estado de VR / VR (iniciar o detener) | F | Estado de OpenXR y arranque manual. |
| Asistente | F | Pasos guiados dentro del menú: bienvenida y recentrar, pantalla (perfil, distancia, ancho, altura), profundidad (subir hasta «al límite» en Comodidad del fondo), HUD y diálogos, confort (viñeta y empujón) y nivel del menú. Cada paso enseña solo sus filas y una explicación; LB/RB o Anterior/Siguiente cambian de paso, B lo cierra. Se abre solo la primera vez que llevas 3 s **en una partida** con el casco puesto, no en el título (`WizardDone` en el `.cfg`, sección Menú; `false` lo vuelve a abrir). Abierto a mano fuera de una partida (título, cargas, cinemáticas) solo tiene los pasos de bienvenida y pantalla: al pulsar «Terminar», el resto se abre solo al llevar 3 s en una partida (B lo cancela). |
| Perfil | F | Ajusta de golpe distancia, ancho, profundidad 3D y salida de la pantalla. **Diorama** (pequeña y cerca, mucha profundidad), **Pantalla grande**, **Cine** (lejana y enorme), **Portal** (llena la vista, bordes suaves al máximo) e **Inmersivo** (2,5 m, 4,5 m de ancho, curvatura completa y bordes algo suaves: los valores elegidos probando en el casco). Tocar a mano distancia, ancho, profundidad o salida lo devuelve a «Personalizado». |
| Recentrar | F | Recentra a mano (también Inicio, Num0 o LB+RB 1 s). Al recentrar sale un aviso. |
| Modo 2D (F6) | F | Quita el 3D y el head tracking al momento. |
| Intensidad general | F | Multiplica todas las profundidades (mundo, HUD, textos, UI, menús). |
| Rendimiento | F | FPS enviados, frames perdidos y tiempo de los ojos, en directo. |
| Idioma | F | Español o inglés; por defecto, español si Windows está en español e inglés en cualquier otro caso. |
| Perfil propio / Contenido / Cargar / Guardar | M | Tres huecos para tus ajustes (por ejemplo sentado, tumbado y cine), aparte de los perfiles fijos. Archivos `silksongvr.perfil1.txt`… junto al `.cfg`, una línea `Pestaña.Clave=valor` por opción. Guardan pantalla, profundidad, HUD, cabeza, imagen, entorno, partículas y rendimiento; no el menú, los atajos, las opciones de desarrollo ni «Perfil» (al cargar queda en «Personalizado»). El log dice cuántas opciones se cargaron y cuáles no (si alguna ya no existe). |

### Pantalla
| Opción | Nivel | Qué hace |
|---|---|---|
| Distancia / Ancho / Altura | F | Dónde está la pantalla y cómo de grande es (metros). |
| Curvatura | F | Curva la pantalla hacia ti como un monitor curvo. *Steady.* |
| Modo de pantalla | F | **Lock** (fija en la sala) o **Follow** (se recoloca delante de ti). |
| Recentrado automático | F | Recentra solo: al cargar una partida, al alejarte del sitio en Lock, o ambos. |
| Acercar o alejar en el inventario | F | Con el inventario o el mapa abiertos, la pantalla se acerca (más grande) o, en negativo, se aleja (más pequeña); −100 % la pone al doble de distancia. |
| Inclinación | M | Sube la pantalla y la inclina hacia ti para jugar recostado (~30°) o tumbado (~70°). |
| Bordes suaves | M | Funde los bordes con el entorno y redondea las esquinas. *Steady.* |
| Forma de seguir | M | En Follow: **Suave** (siempre poco a poco) o **Por pasos** (quieta hasta que te giras más de 25° o te mueves más de 35 cm). |
| Tiempo de Follow | M | Lo que tarda en recolocarse. |
| Pantalla en cinemáticas | M | La pantalla crece durante las cinemáticas y vuelve al terminar. |

### Profundidad
| Opción | Nivel | Qué hace |
|---|---|---|
| Profundidad 3D | F | Fuerza del 3D del mundo. |
| Cinemáticas en 2D | F | Los vídeos se ven planos y centrados. |
| Salir de la pantalla | M | Acerca el plano de juego hacia ti. |
| Perspectiva | M | Acerca los ojos al plano de juego y abre el campo de visión sin cambiar el encuadre: lo cercano sale más y el fondo se aleja. Con «Alejar la cámara» a 130 %, 130 % aquí es la perspectiva del propio juego. |
| Profundidad de lo cercano | M | *Experimental.* Más separación para lo que está delante del plano de juego, más cuanto más cerca, hecha en la tarjeta gráfica (curva de profundidad): no cambia el orden de dibujo ni el color. Hasta 500 % (separación ×6). Se engancha a D3D11 al arrancar; activarla con el juego en marcha solo llega a los shaders que se creen después. |
| Profundidad del fondo | M | Aleja o acerca el fondo lejano (difuminado) respecto al plano de juego. |
| Profundidad automática por sala | M | *Experimental.* Mide el fondo de cada sala al entrar y ajusta el 3D al 90 % del límite cómodo, con paso suave entre salas. Mientras está activa no se usa «Profundidad 3D». |
| Limitar el fondo lejano | M | Recorta el 3D para que el fondo no obligue a los ojos a mirar hacia fuera. |
| Comodidad del fondo | M | Indicador en directo: cuánto separa el fondo respecto al límite cómodo (cómodo / al límite / los ojos divergen). |
| Sombra de profundidad (+ desplazamiento, distancia detrás) | M | *Experimental, probada en el casco: funciona bien, 120 frames/s estables (unas 25 000 sombras por segundo, GPU 8 ms).* Antes de cada objeto del plano de juego o del primer plano que use transparencia normal, la tarjeta gráfica dibuja una copia oscura de su silueta, algo suave, un poco abajo a la derecha y más honda (2 unidades por defecto). Cae sobre lo que ya está dibujado detrás; lo que se dibuja después la tapa. No proyectan sombra los brillos, las luces ni los fondos. 35 % por defecto. El log de la curva cuenta las sombras y por qué otras no la tienen. |
| Convergencia automática / Lo más cercano a | A | *Experimental.* Con la profundidad automática, coloca también la pantalla en cada sala para que lo más cercano se vea a la distancia elegida (1 m por defecto) y el fondo más lejano al 90 % del límite: cada sala usa todo el margen cómodo. Mientras está activa no se usa «Salir de la pantalla». |
| Alejar la cámara | A | *Experimental.* Ve más escenario alrededor, todo más pequeño, en la misma pantalla. |
| Proyección de cada ojo | A | *Probada en el casco: correcta.* `tk2dCamera.OnPreCull` → `UpdateCameraMatrix` rehacía en cada dibujo la proyección de la cámara principal (centrada, FOV 24) y quitaba la de cada ojo: solo quedaba el desplazamiento del ojo. Medido en capturas F11 del banco: suelo −101 px, fondo −84…−93, cuenta sin descentrar −100 / −89; la cuenta del mod daba +2 px. Así el plano jugable y lo de delante salían muy por delante de la pantalla, la perspectiva no hacía nada en la cámara principal y los textos y el HUD (colocados con la cuenta correcta) quedaban detrás de la escena: «REST» +16 px sobre una escena a −100. Activada (por defecto), mientras se dibujan los ojos tk2dCamera no toca la cámara principal; apagada, como antes. Cambia mucho la profundidad de todo. |
| Ventana flotante | A | *Experimental.* Tapa una franja de cada borde, como en el cine 3D, para que lo que sale de la pantalla no choque con el marco. Con los bordes suaves se consigue casi lo mismo. |
| Sombra: según la luz | A | *Experimental.* La sombra va al lado contrario de la zona más clara de la imagen (mip de 16 píxeles del ojo izquierdo, leído un frame tarde, sin la esquina del HUD). Solo de lado: siempre cae hacia abajo (en la primera prueba la medida vertical saltaba y la sombra subía). Constante de 2,5 s; sin una zona clara destacada vuelve a abajo a la derecha. El log de cada 5 s da la luz medida y la dirección. |

*Sombra de profundidad* está en Medio; sus ajustes finos (desplazamiento, distancia detrás y según la luz) en Avanzado.

### HUD y textos
| Opción | Nivel | Qué hace |
|---|---|---|
| Profundidad del HUD / de la UI / de los menús | F / M | Las tres profundidades de Sterallax: máscaras y seda; avisos y objetos recogidos; inventario, mapa, tienda, pausa y título. 0 sobre la pantalla, 1 a medio camino hacia ti, −1 en el infinito. |
| Tamaño del HUD / Acercar el HUD al centro | F / M | Encoge el HUD de las esquinas y lo acerca al centro para que quede dentro de la vista. |
| Tamaño de los diálogos / Bajar los diálogos | F / M | Encoge los cuadros de diálogo desde el centro de arriba y los baja para leerlos sin levantar la vista. |
| Relieve del HUD y el inventario | M | *Experimental.* Curva de profundidad en modo ortográfico para HudCamera: cada pieza sale hacia ti según su profundidad en la cámara (0,05 de «v» por unidad al 100 %, hasta 4 unidades) alrededor de la del grupo a la vista (inventario si está abierto, si no el HUD); a más de 8 unidades no cambia nada, y los triángulos casi tan anchos como la pantalla tampoco. Inventario: unas 5 unidades de capas; HUD: unas 2; menús de UICanvas y avisos: planos. |
| Relieve del mapa | M | *Experimental. Clasificación comprobada en el log (salas = nombres de escena, «Area Name», pines y bancos); con el mapa del inventario los ojos costaban 3 ms más de CPU (117 frames/s), ahora el monitor ya no lo dibuja otra vez.* El mapa (rápido y del inventario) lo dibujan Map Camera y Decorator Camera en una textura que el HUD enseña. En cada ojo se vuelven a dibujar con las piezas desplazadas de lado: salas al fondo, nombres de zona +1 nivel, iconos +2 (0,12 del IPD por nivel al 100 %). Se clasifican por nombre; el log da ejemplos de cada nivel para afinar. |
| Textos según la escena | M | *Probada en el casco: correcta.* Cada texto (carteles como «SPEAK» o «ASCEND», nombres de zona, mensajes, avisos y diálogos) va un poco por delante de lo más cercano que tiene debajo: se proyectan las piezas de la sala que se están dibujando (las que guarda la profundidad automática, sin partículas ni capas enormes como niebla o cielos) y se les da la profundidad con la misma cuenta que la GPU (ojos, fondo, curva de lo cercano). Los carteles de interacción, además, a la profundidad del punto del mundo que siguen (el personaje u objeto). Hacia delante cambia en 0,1 s y hacia atrás en 1,5 s, para que no se mueva al leer. Motivo, medido en una captura: con convergencia automática y perspectiva toda la escena queda delante de la pantalla (fondo −40 px, Hornet −52, primer plano −100 a −170) y un texto en la pantalla (+6 px) quedaba detrás de todo lo que tapa. Tiene prioridad sobre «Textos sin profundidad»; sustituye a «Textos sueltos delante del primer plano», que usaba lo más cercano de toda la sala aunque no estuviera a la vista. |
| Profundidad de los textos | M | Con «Textos según la escena», cuánto más cerca que lo que tienen debajo (+0,03 fijo). Si no: diálogos, carteles del mundo («ASCEND»), nombres de zona y de personaje. **Siguen al plano jugable** (donde está Hornet), no a la pantalla: si el texto se queda en la pantalla mientras la escena sale hacia ti, se dibuja encima de algo que se ve más cerca y cuesta enfocarlo. 0 a la distancia de Hornet, positivo más cerca. |
| Textos: distancia mínima | A | Con «Textos según la escena», lo más cerca que puede verse un texto (1 m por defecto, hasta 2 m y nunca más del 60 % de la distancia de la pantalla: con 3 m y la pantalla a 2,5 m todos los textos quedaban recortados a la pantalla, como sin profundidad). |
| Textos sin profundidad (apagado) | A | Todos los textos (diálogos, carteles del mundo, nombres de zona, mensajes y avisos) en el plano de la pantalla, igual en los dos ojos: sin el ajuste de los textos y sin relieve (los textos se llevan a la profundidad de referencia del relieve, donde la GPU no los mueve; contar el relieve solo por la raíz del grupo dejaba parte) Solo con «Textos según la escena» apagada. |

En Fácil se ven Profundidad del HUD, Tamaño del HUD y Tamaño de los diálogos; el resto de esas filas, en Medio. El relieve del mapa elige `Map Camera` y `Decorator Camera` por nombre: tras la actualización grande del juego hay una tercera cámara con `CameraRenderToMesh` y tomar la primera por profundidad dejaba el mapa sin piezas.

### Cabeza y confort
| Opción | Nivel | Qué hace |
|---|---|---|
| Empujón en los golpes | F | Al golpear o recibir un golpe la escena sale un momento hacia ti. |
| Viñeta de confort | F | Oscurece los bordes cuando la cámara se mueve deprisa. |
| Probar empujón y viñeta | M | Lanza los dos para verlos sin buscar un enemigo. |
| Escala del head tracking | M | Cuánto mueve la cabeza la cámara del juego. |
| Suavizado / Limitar a la sala | M | Suaviza el movimiento; no deja ver fuera de los bordes de la sala del juego. |
| Asomarse al acercarte | M | Al acercar la cabeza a la pantalla el movimiento crece, para asomarte a la escena. |
| Paralaje al girar | A | Al girar la cabeza la escena también se desplaza un poco, para mirar «alrededor». |

### Imagen
| Opción | Nivel | Qué hace |
|---|---|---|
| Resolución / Brillo | F | Densidad de píxeles; brillo solo en el casco (*Steady*). |
| Nitidez / Contraste / Saturación | M | Filtro CAS; contraste y saturación solo en el casco (*Steady*). |
| Modo de imagen | A | Steady / Panel / Auto. |

### Entorno
| Opción | Nivel | Qué hace |
|---|---|---|
| Entorno | F | **Ninguno**, **Sala oscura** (suelo brillante que refleja la pantalla y recoge la luz ambiental) o **Sala con paredes** (además paredes detrás y a los lados, que solo se ven donde las ilumina la pantalla). |
| Luz ambiental | F | Ilumina alrededor de la pantalla con los colores de sus bordes, como Ambilight (tamaño en Medio, desenfoque en Avanzado). *Steady.* |
| Partículas flotando | F | Motas de polvo entre tú y la pantalla, iluminadas con los colores del juego: dan referencia de profundidad. *Steady.* |
| Alrededor | M | Negro, verde (passthrough por chroma de Virtual Desktop) o transparente. |
| Reflejo en el suelo / Nitidez del reflejo / Altura de tus ojos | M | Ajustes del suelo. |
| Separación de las paredes | M | Distancia de la pantalla a las paredes laterales: más lejos, menos sensación de caja. |
| Neblina | M | Bruma baja a ras del suelo, iluminada por la pantalla. *Steady.* |
| La sala reacciona | M | La luz de la sala cambia con el juego: más cálida en los bancos, oscura en las cinemáticas, un destello rojo al recibir daño. |

*Nitidez del reflejo* está en Avanzado.

### Partículas
Los ajustes de «Partículas flotando» (que se activa en Entorno).

| Opción | Nivel | Qué hace |
|---|---|---|
| Cantidad, Tamaño, Velocidad, Alcance | M / A | Hasta 400 motas; con alcance alto llenan toda la sala (4 m a los lados, por encima y detrás de ti). |
| Según la zona | M | Brasas que suben en zonas cálidas, ceniza o nieve en zonas frías, esporas en zonas verdes, polvo en el resto. |
| Chispas de los golpes | M | Chispas que salen hacia ti al golpear o recibir daño (rojas si es daño tuyo). |
| Ráfagas del juego | M | Ráfaga de luz al curarte (blanca), recoger un objeto (dorada) o descansar en un banco (cálida). |
| Probar ráfagas | M | Lanza chispas y una ráfaga para verlas sin buscar un enemigo. |
| Desenfoque cercano | A | Las motas muy cerca de los ojos se ven grandes y desenfocadas (bokeh). |
| Destellos | A | Las motas brillan cuando la imagen se ilumina de golpe. |
| Reacción a la cabeza | A | Al mover la cabeza deprisa las motas se apartan, como si movieras el aire. |

Cantidad y Tamaño en Medio; Velocidad y Alcance en Avanzado.

### Rendimiento
| Opción | Nivel | Qué hace |
|---|---|---|
| Frecuencia del casco | M | Auto (la de SteamVR), o 72 / 90 / 120 Hz… |
| Monitor: copia del casco (encendido) | M | El juego no se dibuja aparte para el monitor mientras la VR lo dibuja; el monitor enseña el ojo izquierdo. Ahorra ~1 ms de CPU y otro de GPU por frame. |
| Prueba de velocidad | M | Compara 10 s de juego con el reloj real: debe dar 100 %. |
| Ritmo del casco | A | El tiempo del juego avanza exactamente lo que avanza la imagen del casco. |

El indicador «Rendimiento» está en General.

### Menú y atajos
Tamaño del menú y pausar el juego con el menú abierto (Fácil); altura, tecla del menú, sonidos, restablecer valores, atajos de teclado y de mando y la fila «Otros» (Medio); las teclas de cada atajo (Avanzado). Teclas por defecto (cambiables en el `.cfg`, sección `Atajos`); cada pulsación da un paso y muestra el valor nuevo con un aviso en el casco.

| Teclas | Qué cambian |
|---|---|
| Num6 / Num9 | Distancia |
| Num7 / Num8 | Ancho |
| Num1 / Num4 | Escala del head tracking |
| Num− / Num+ | Profundidad 3D |
| `[` / `]` | Profundidad del HUD |
| O / P | Profundidad de los menús |
| Num5 | Follow / Lock |
| Num0 o Inicio (mando: LB+RB 1 s) | Recentrar |
| F6 | Modo 2D |
| Mando, en pausa o en el título | LT Follow/Lock, RT recentrar |

### Desarrollo
| Opción | Nivel | Qué hace |
|---|---|---|
| Iniciar VR al arrancar el juego | M | Activada por defecto: la VR arranca sola al abrir el juego (necesita SteamVR en marcha). |
| Mods en conflicto | M | Avisa si están Sterallax6DOF o DebugMod, que también mueven la cámara. |
| Captura de los ojos (F11) / Volcado de diagnóstico (F12) | M | Imágenes de cada ojo en `SilksongVR_Debug/`; cámaras, canvas, capas, Z de la escena y **textos, diálogos y avisos** (con su capa, posición, cámaras y profundidad del mod). |
| Ráfaga de capturas (F9) | A | Varias capturas seguidas. |
| HUD de depuración (F10) | A | FPS, escena, cámara, estado de VR, rendimiento y la línea **Textos**. |
| Prueba de igualdad de ojos | A | Dibuja los dos ojos desde el mismo punto y compara: deben salir 0 píxeles distintos. |
| Patrón de prueba, Invertir imagen, Invertir menú | A | Para comprobar la imagen en un casco nuevo. |
| Prueba de paralaje, Log detallado | A | Herramientas de las primeras fases. |

El log escribe cada 5 s un **Desglose de CPU**: cámaras que Unity dibuja para el monitor, cada cámara de los ojos, las partes del HUD y del bucle de la VR, el Update del mod, cuántos frames caen en cada tramo de tiempo, lo más largo de cada parte y qué llevaban los frames largos (partes de más de 1 ms y recogidas de basura). Para quitar los tirones de unos 3 por segundo en partida, los recorridos de la escena se espaciaron: la parte fija del HUD (todo el inventario, también lo oculto, unos 4 ms) al cambiar de escena, si algún grupo desaparece y cada 30 s, y los canvas cada 5 s. Los carteles del mundo (7 ms buscándolos, cada segundo) y las pantallas congeladas (10 ms) ya no se buscan: los apunta `SceneRegistry` con parches de Harmony cuando el juego los activa o congela la imagen. Con él se encontró que, tras la actualización grande del juego, `HeroController/GameManager/GameCameras.SilentInstance` y `UIManager.instance` buscan en toda la escena cuando el objeto no existe; el mod lee ahora el campo `_instance` directamente (`GameRefs`).

---

## 5. Lluvias de ideas: qué se hizo y qué se descartó

Después de la Fase 9 se hicieron varias rondas de ideas para mejorar la inmersión y la sensación de profundidad. Todo se añadió por tandas, con una prueba en el casco (Steam Frame, 120 Hz) después de cada una.

| Ronda | Implementado | Resultado en el casco |
|---|---|---|
| Pantalla y entorno | Inclinación, curvatura, bordes suaves, luz ambiental con desenfoque, sala oscura con reflejo, brillo / contraste / saturación, pantalla en cinemáticas, acercar en el inventario, alejar la cámara, recentrado automático, perfiles. | Correcto. |
| Pendientes de la guía | Atajos de teclado y mando con avisos, Follow por pasos, prueba de igualdad de ojos (0 píxeles distintos), prueba de velocidad, aviso de mods en conflicto, parche de pérdida de foco, menú en inglés, menú repartido en pestañas, perfiles Portal e Inmersivo. | Correcto. |
| Profundidad (ideas 3) | Indicador de comodidad, paralaje al girar, profundidad automática por sala, ventana flotante, sala con paredes. | Correcto. La profundidad automática se siente bien; la ventana flotante es redundante con los bordes suaves. Las paredes daban sensación de caja: ahora se apagan donde no hay luz y tienen separación ajustable. |
| Partículas (tandas A–D) | Motas flotando (cantidad, tamaño, velocidad, alcance hasta 400 motas), desenfoque cercano, destellos, reacción a la cabeza, motas según la zona, neblina, chispas de los golpes, ráfagas al curarse / recoger / descansar. | Correcto, tras dos arreglos: la pantalla se saturaba de blanco (el filtro de nitidez heredaba la mezcla aditiva) y las chispas eran demasiado pequeñas. |
| Legibilidad | Profundidad de los textos relativa al plano jugable, tamaño y bajada de los diálogos, arranque automático de la VR. | Correcto. |
| Más 3D (ideas 6) | Profundidad del fondo baja para dar margen a la zona de juego (el limitador ya cuenta con ella), profundidad automática al 90 % exacto, perspectiva, convergencia automática por sala y curva de profundidad en la GPU para lo cercano. | Curva de profundidad correcta tras tres arreglos: no llegaba a ningún dibujo, luego lo cercano vibraba (la tabla de funciones del contexto D3D11 vive dentro del contexto y el runtime reescribe sus entradas de dibujo solo, deshaciendo el gancho a mitad de frame: ahora el contexto apunta a una tabla propia que reenvía a la suya), y costuras verticales en la lava (efectos que copian la pantalla: ahora se mueve también la posición de lectura). Rango ampliado a 500 % a petición. Perspectiva y convergencia automática sin quejas. |
| Relieve del HUD y el inventario | La curva de profundidad aplicada a la cámara del HUD, en vez de un panel aparte (tanda E descartada). | Correcto: el inventario da mucha profundidad (usado al 300 %). Los textos sueltos quedaban detrás de lo que tapan (ajuste de textos −0,5, relieve que los empujaba atrás, lo cercano al 500 %): «Textos sueltos delante del primer plano»: mejor, pero faltaba algo. «Esmerilado detrás de los textos» (panel difuminado detrás de cada texto): funcionaba pero no daba el efecto esperado, quitado. Referencia del inventario: la mediana saltaba entre sus piezas cercanas (7–12) y el fondo (~38) y lo de fuera de ±8 quedaba plano; ahora la ventana va del percentil 10 al 90 de sus piezas (sin el mapa, a 141), con la referencia en el centro y la fuerza repartida si pasa de ±6. Probado, se ve bien: casi todas las piezas están entre 35 y 42 (la ventana queda en ±4 hacia 38, ya sin saltos); las pocas a 9–10 y 29 quedan fuera, sin relieve. Opción «Textos sin profundidad» (al principio quedaba parte del relieve: contaba la raíz del grupo y no la profundidad de los textos): la mayoría de los textos se leen bien. |
| Rendimiento (medido) | Tiempos por frame en el log (CPU del juego, espera al casco, CPU de los ojos; GPU por tramos con marcas de tiempo, también dentro de la vista del casco, y lo que el hilo de render queda bloqueado en xrEndFrame). RTX 3070, vista del casco 3708 × 3708 por ojo: GPU 10,5–11 ms (juego en el monitor 1,2, mundo 2,4, HUD 0,2, neblina al 10 % 1,4, luz ambiental 2,0, xrEndFrame de SteamVR 3 ms bloqueado esperando a la GPU), 85–95 frames/s con el casco a 120 Hz. Primeros recortes sin cambiar el aspecto: la luz ambiental no calcula debajo de la parte opaca de la pantalla, y el ruido de la neblina sale de una textura (antes 12 senos por píxel y capa) y se salta lo que queda fuera de su elipse: luz ambiental de 2,0 a 1,1 ms, neblina (al 20 %) 0,4–0,6 ms, bloqueo en xrEndFrame de 3 a ~1 ms, 103–117 frames/s. Entonces el límite pasó a ser el hilo principal (~8,8 ms): opción «Monitor: copia del casco» (encendida), las cámaras del juego no se dibujan para el monitor mientras la VR dibuja el juego (se apagan justo antes de que Unity dibuje y se encienden al final del frame, antes de los ojos) y el monitor enseña el ojo izquierdo. | Recortes de la luz ambiental y la neblina: correctos. Copia del casco en el monitor: correcta, 117–120 frames/s estables a 120 Hz (GPU ~8 ms contando la espera de SteamVR; hilo principal ~8,2 ms: juego 6,0 + ojos 2,2, muy justo; 15–20 frames largos cada 5 s). |
| Actualización grande del juego | Desglose de CPU en el log (`PerfProbe`). El título iba a 72–82 frames/s: los singletons del juego buscan en toda la escena cuando no existen (sin héroe en el título), y el mod los pedía varias veces por frame; ahora lee su campo `_instance` (`GameRefs`). El relieve del mapa se quedó sin piezas porque hay una tercera cámara con `CameraRenderToMesh`: ahora elige Map Camera y Decorator Camera por nombre. «Acercar en el inventario» admite valores negativos para alejar. | Título a 120 frames/s; mapa con sus capas otra vez. |
| Menú | Nivel del menú (Fácil, Medio, Avanzado) y 11 pestañas por tema en lugar de 16. | Correcto: «bastante bien». |
| Última lluvia de ideas (2, 6, 7 y 8) | Tirones en partida: los recorridos de la escena se espaciaron y los dos que costaban más (carteles del mundo, 7 ms cada segundo; pantallas congeladas, 10 ms) se sustituyeron por parches que los apuntan al aparecer (`SceneRegistry`). Asistente de primera vez, perfiles propios y restablecer una opción o una pestaña. | Frames largos de 14–17 a 0–2 cada 5 s, 115–120 frames/s. Asistente, perfiles (guardar y cargar en dos huecos) y restablecer con deshacer: correctos. |

**Descartado:**
- **Relieve de personajes y Profundidad del primer plano.** Movían transforms del juego durante el render y, al devolverlos, rompían la interpolación de Rigidbody2D: Hornet iba lenta y a tirones. Se quitaron. Regla desde entonces: **no mover transforms del mundo durante el render**; solo los de HudCamera, que no tienen física (ver `docs/game-notes.md`).
- **Inventario y mapa como panel aparte (ronda 5, tanda E)**: descartada sin hacer, tras ver el coste del HUD flotante (un panel aparte obliga a dibujar la interfaz otra vez). En su lugar se estudia dar relieve al HUD, los textos y el inventario con la curva de profundidad en la GPU.
- **HUD flotante fuera de la imagen (ronda 5, tanda D)**: el HUD de la esquina (Anchor TL) dibujado aparte en una textura del tamaño de la pantalla y enseñado como capa quad de OpenXR con transparencia junto a la pantalla. Costaba demasiado: en partida de 83–93 a 72–74 frames/s (HUD de 0,8 a 1,7 ms) y en el menú de título 34–38 frames/s (HUD 8,5 ms), por la tercera pasada de HudCamera y porque apartar menús y avisos (RectTransform de canvas) hace que el juego los reconstruya; el panel, a escala 1, medía 1,9 × 1,3 m y SteamVR lo componía con transparencia en cada frame. Además salía invertido (Unity guarda al revés lo que dibuja en una RT) y 40 cm por delante de la pantalla apenas se notaba. Para el HUD bastan «Profundidad del HUD», «Tamaño del HUD» y «Acercar el HUD al centro».
- **Profundidad del primer plano sin mover objetos (ronda 5, cuatro versiones)**: (1) la imagen entera otra vez con más separación pegada donde había primer plano: salía doble; (2) el primer plano con una cámara propia pegado al final: perdía los filtros de color del juego; (3) el primer plano dibujado dentro de la cámara del juego antes de sus efectos: quedaba encima de la viñeta oscura y la luz de Hornet (otro color); (4) rehacer el orden de pintado de Unity para la cola del primer plano: parpadeo, porque la cola cambia en cada frame y el orden copiado no coincide del todo. Conclusión: **partir el render del mundo cambia el orden de las capas transparentes**; más profundidad para lo cercano solo puede venir de la cámara (perspectiva, reparto entre fondo y resto) o de deformar los vértices en la GPU.
- **Ronda 4 de ideas**: ninguna convenció; se priorizó la legibilidad de los textos.
- **Seguimiento ocular para la profundidad automática**: la profundidad automática se basa en la medida de cada sala, no en hacia dónde miras.

---

## 6. Riesgos y decisiones abiertas

| Riesgo | Mitigación | Situación |
|---|---|---|
| La cámara de Silksong no da paralaje real en alguna capa (p. ej. fondos ortográficos o renderizados aparte). | Fase 3 lo confirma pronto. Si ocurre, fallback por capas al estilo Sterallax: desplazamiento por *sorting layer* sobre la imagen mono. | **Resuelto:** el paralaje es real en todas las capas del mundo; solo el HUD (ortográfico) va por capas. |
| El juego usa D3D12 o Vulkan en vez de D3D11. | Comprobar en Fase 3; adaptar el binding gráfico de OpenXR (`XR_KHR_D3D12_enable`). | **Resuelto:** D3D11. |
| Doble render cuesta demasiado. | Resolución automática, límite de partículas, overscan opcional. | **Controlado:** 115–120 frames/s a 120 Hz en una RTX 3070. La resolución automática está entre las ideas pendientes. |
| Actualizaciones del juego rompen los parches. | Parches Harmony mínimos y defensivos, nombres de tipos centralizados, todo con *try/catch* y fallback a plano. | **Pasó** con la actualización grande: nada dio error, pero el mapa perdió el relieve y el título bajó a 72–82 frames/s (sección 5). Lo vio el desglose del log; la comprobación de compatibilidad al arrancar (idea pendiente) lo avisaría antes. |
| Licencia de Sterallax. | Solo inspiración funcional; nada de código descompilado. | Se respeta: solo se leen nombres y referencias de los metadatos del juego con herramientas propias. |
| Conflicto con otros mods (DebugMod, Sterallax). | Detectarlos al arrancar y avisar en el log y el menú. | Hecho: fila «Mods en conflicto» en Desarrollo. |

## 7. Siguientes pasos

El orden del plan original (MVP con las Fases 0–5, luego 7 → 8 → 6 → 9 → 10) ya se ha cumplido hasta la Fase 9. Queda:

1. **Fase 10:** probar el paquete en el juego y en otro casco o con Virtual Desktop (`docs/pruebas.md`) y publicar. El instalador y el paquete ya están.
2. **Ideas pendientes de la última lluvia de ideas**, de menos a más trabajo:

| Idea | Trabajo | Notas |
|---|---|---|
| Comprobación de compatibilidad al arrancar | poco | Comprobar campos, métodos y cámaras del juego que usa el mod; fila «Compatibilidad» en General y lista de fallos en el log. |
| Pausa al quitarte el casco | poco | OpenXR avisa cuando el casco deja de estar en uso: pausar y, al volver, recentrar. |
| Capturas en 3D lado a lado | muy poco | F11 guardaría también una imagen SBS. |
| Sonido anclado a la pantalla | poco o medio | Girar el oyente de Unity con la cabeza; probar si gusta. |
| Resolución automática | medio | Bajar o subir la resolución de los ojos según el tiempo de GPU. |
| Limitar los destellos | medio | Suavizar en el nativo las subidas bruscas de brillo. |
| HUD que se aclara al mirarlo | medio | Seguimiento ocular del Steam Frame; experimental. |
| Passthrough real | por investigar | Ver si SteamVR ofrece mezcla con transparencia en el Frame. |

**Reglas que siguen valiendo:**
- Cada opción nueva se añade al registro de ajustes, con su texto en inglés (`Loc.cs`), su pestaña (`Settings.Layout`) y su nivel (`Settings.Levels`; sin nivel sale en Avanzado).
- No mover transforms del mundo durante el render (rompe la interpolación de Rigidbody2D); los de HudCamera y el mapa sí, porque no tienen física.
- No partir el render del mundo: cambia el orden de las capas transparentes.
- No buscar por toda la escena cada poco (`FindObjectsByType` cuesta milisegundos): apuntar los objetos al aparecer o buscarlos al cambiar de escena.
- Trabajar por tandas, con una prueba en el casco después de cada una; lo que no convence, se quita.
