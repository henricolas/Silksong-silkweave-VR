# SilksongVR: guía y fases de desarrollo

Mod de realidad virtual para **Hollow Knight: Silksong** que combina:

- **OriVR** (scubasteve2365, licencia MIT): estéreo VR *real* a través de **OpenXR**. Ambos ojos se renderizan desde el mismo tick del juego y el juego se ve como un "diorama" flotante con profundidad de verdad.
- **Sterallax6DOF v0.3.7** (SadMonsterParty, Nexus 1182): estéreo por paralaje en SteamVR con **head tracking 6DOF**, pantalla virtual configurable, profundidad separada para HUD/UI/menús, cinemáticas, overscan y menús por mando.

> Nombre provisional: **SilksongVR**. Cámbialo cuando quieras.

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

## 2. Arquitectura propuesta

Base técnica de **OriVR** (OpenXR, estéreo real desde un tick, nativo C++) más las **funciones de usuario de Sterallax** (6DOF, HUD/menús/cinemáticas, follow/lock, overscan, controles).

```
SilksongVR/
├─ SilksongVR.csproj           (BepInEx 5, x64, netstandard2.1)
├─ src/
│  ├─ Plugin.cs                 arranque, config, Harmony
│  ├─ Game/
│  │  ├─ CameraProbe.cs         encuentra la cámara principal, la del HUD, tk2d/ForceCameraAspect
│  │  ├─ HudLayers.cs           clasifica renderers/canvas: mundo, HUD, menú, cinemática
│  │  ├─ CinematicHandler.cs    CinematicPlayer, en mono
│  │  └─ Diagnostics.cs         volcado F12 (estilo Sterallax)
│  ├─ Xr/
│  │  ├─ XrRig.cs               render por ojo, stage, ritmo de frames (desde OriVR)
│  │  ├─ HeadTracking.cs        6DOF: escala, recentrado, follow/lock
│  │  └─ NativeBridge.cs        carga del DLL nativo + delegados
│  ├─ UI/
│  │  ├─ MenuUI.cs              menú VR (desde OriVR) + opciones de Sterallax
│  │  └─ InputBridge.cs         InControl: L3+R3, bloqueo del juego, atajos
│  └─ Util/Settings.cs
├─ native/
│  ├─ CMakeLists.txt            (x64)
│  └─ SilksongVRNative.cpp      (port de OriVRNative.cpp a 64 bits)
├─ install/                     .bat de instalación + empaquetado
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

---

## 3. Fases

Cada fase termina con algo que se puede probar. No pases a la siguiente sin cumplir sus **criterios de salida**.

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
3. **Menú** (`MenuUI.cs`, basado en el de OriVR): pestañas, filas con nombre + valor + descripción abajo, ←/→ para cambiar el valor, "Restablecer valores". La lógica (selección, navegación, valores) está separada del dibujo: de momento se dibuja con IMGUI en la pantalla del PC, y en la Fase 5 el mismo menú se dibujará sobre una `RenderTexture` para el casco. Pestañas desde el principio, aunque algunas estén vacías:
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

- Sharpening CAS (ya en el nativo de OriVR).
- Surround: negro / verde (chroma de Virtual Desktop para passthrough) / transparente.
- HUD de depuración F10 dentro del casco.
- Pulido del menú: sonidos (`MenuSound.cs` de OriVR), revisar textos y descripciones de todas las opciones.
- Opcional: mandos PlayStation sin Steam Input (lector HID de OriVR).
- Opcional: DLSS/FSR ahora que el juego es de 64 bits (baja prioridad).

### Fase 10: Empaquetado, pruebas y publicación *(3–5 días)*

1. Instalador `.bat` (adaptado de OriVR): localizar Silksong por Steam, instalar BepInEx x64 si falta, copiar el mod, opción de desinstalar. Sin tocar archivos del juego.
2. `make_package.py` → zip con DLLs, `openxr_loader.dll`, licencias y README.
3. Matriz de pruebas:

| Escenario | SteamVR (Index/Pimax) | Virtual Desktop (Quest 3) |
|---|---|---|
| Arranque/salida, sin VR → juego en plano | | |
| Título → partida → pausa → inventario → mapa → tienda | | |
| Cinemáticas y créditos | | |
| Combate intenso (partículas) a 90 Hz | | |
| Head tracking, recentrado, follow/lock | | |
| Cambio de resolución/ventana en caliente | | |
| Mando Xbox / DualSense con Steam Input | | |

4. README en español e inglés, créditos (OriVR MIT, BepInEx LGPL, OpenXR Apache-2.0; mención a Sterallax6DOF como inspiración), y aviso de mod no oficial (sin archivos del juego).
5. Publicar en Nexus / GitHub Releases.

---

## 4. Riesgos y decisiones abiertas

| Riesgo | Mitigación |
|---|---|
| La cámara de Silksong no da paralaje real en alguna capa (p. ej. fondos ortográficos o renderizados aparte). | Fase 3 lo confirma pronto. Si ocurre, fallback por capas al estilo Sterallax: desplazamiento por *sorting layer* sobre la imagen mono. |
| El juego usa D3D12 o Vulkan en vez de D3D11. | Comprobar en Fase 3; adaptar el binding gráfico de OpenXR (`XR_KHR_D3D12_enable`). |
| Doble render cuesta demasiado. | Resolución automática, límite de partículas, overscan opcional. |
| Actualizaciones del juego rompen los parches. | Parches Harmony mínimos y defensivos, nombres de tipos centralizados, todo con *try/catch* y fallback a plano. |
| Licencia de Sterallax. | Solo inspiración funcional; nada de código descompilado. |
| Conflicto con otros mods (DebugMod, Sterallax). | Detectarlos al arrancar y avisar en el log y el menú. |

## 5. Orden recomendado

**MVP** = Fases 0 → 1 → 2 → 3 → 4 → 5 (menú de opciones desde el principio y estéreo jugable en el casco).
Después, por valor para el jugador: 7 (HUD/menús) → 8 (pacing) → 6 (6DOF) → 9 → 10.

**Regla para todas las fases a partir de la 2:** cada opción nueva se añade al registro de ajustes, y así aparece en el menú desde el primer día.

Estimación total: **6 a 9 semanas** a tiempo parcial para una versión 1.0.
