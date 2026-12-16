# Silkweave VR

*English: [README.en.md](README.en.md).*

Mod de realidad virtual para Hollow Knight: Silksong. Su nombre interno (proyecto, plugin, carpeta y archivos de ajustes) sigue siendo SilksongVR. El plan completo está en [GUIA.md](GUIA.md) y lo que sabemos del juego, en [docs/game-notes.md](docs/game-notes.md).

## Estado

Jugable en VR: estéreo real desde un tick del juego (OpenXR), head tracking 6DOF, HUD, textos, inventario y mapa con profundidad, entorno virtual y partículas. Probado en un Steam Frame a 120 Hz con SteamVR (115–120 frames/s con una RTX 3070) y con la actualización grande del juego (Unity 6000.0.61f1). Versión 1.0.0, con instalador y paquete; falta probarla en otros cascos ([docs/pruebas.md](docs/pruebas.md)).

## Jugar

Descomprime el zip del paquete y haz doble clic en «Instalar Silkweave VR.bat»: se abre una ventana con la carpeta del juego, lo que ya hay instalado y los botones Instalar (o Actualizar) y Desinstalar, con una casilla para borrar también los ajustes. Sin ventana, `menu` abre el menú de texto de siempre, e `install`, `uninstall` y `purge` [carpeta] lo hacen sin preguntar. Busca el juego en tus bibliotecas de Steam, pone BepInEx 5 si falta y copia el mod en `BepInEx\plugins\SilksongVR` (`SilksongVR.dll`, `SilksongVRNative.dll` y `openxr_loader.dll`). No cambia archivos del juego, y BepInEx solo se quita al desinstalar si lo puso el instalador y no queda otro mod. Lo que lleva el paquete para el jugador está en `install/LEEME.txt` y `install/README.txt`.

Con SteamVR (u otro runtime OpenXR) en marcha, la VR arranca sola al abrir el juego.

La primera vez que entras en una partida con el casco puesto se abre un **asistente** con unos pasos para colocar la pantalla y ajustar el 3D; se puede repetir en General → Asistente. Todas las opciones están en el menú del mod, explicadas en la sección 4 de [GUIA.md](GUIA.md).

## Compilar

Requisitos: .NET SDK 8, Visual Studio 2022 Build Tools con C++ (incluye CMake), el [loader de OpenXR](https://github.com/KhronosGroup/OpenXR-SDK-Source/releases) 1.1.65 descomprimido en `external/openxr_loader_1.1.65`, y BepInEx 5 x64 instalado en la carpeta del juego (el proyecto usa sus DLL como referencia).

1. DLL nativo (solo cuando cambia `native/`). Desde una consola donde `cmake` esté en el PATH (por ejemplo, la "Developer PowerShell for VS 2022"):

```powershell
cmake -S native -B native/build -G "Visual Studio 17 2022" -A x64
```

```powershell
cmake --build native/build --config Release
```

2. Plugin de C# (copia también el nativo y `openxr_loader.dll` si están en `build/`):

```powershell
dotnet build SilksongVR.csproj -c Release
```

El DLL se copia solo a `BepInEx\plugins\SilksongVR`. Con el juego abierto, la copia falla con un aviso: cierra el juego y vuelve a compilar. Si el juego está en otra carpeta, añade `-p:SilksongDir="ruta del juego"`.

## Empaquetar

```powershell
python install/make_package.py
```

Compila en Release (sin copiar al juego), comprueba que el nativo de `build/` no es más antiguo que su código y que `openxr_loader.dll` es el 1.1.65, toma BepInEx 5 de la carpeta del juego (solo el cargador y `BepInEx/core`) y deja `build/package/SilkweaveVR-<versión>.zip` con el instalador, el mod, BepInEx, los textos y las licencias de `install/licences`. Falla si el zip llevara algo que no debe: archivos del juego, otros mods, ajustes, registros o capturas. La versión sale de `Plugin.Version` en `src/Plugin.cs`. Si no encuentra el juego en Steam, pásale la carpeta como argumento.

## Controles

Menú del mod:

| Acción | Teclado | Mando |
|---|---|---|
| Abrir/cerrar el menú del mod | Insert (configurable) | Mantener L3+R3 |
| Elegir / cambiar | ↑↓ / ←→ (mantener para ir más rápido) | Cruceta o stick izquierdo |
| Cambiar de pestaña (o de paso en el asistente) | RePág / AvPág | LB / RB |
| Aceptar / cerrar | Enter / Esc | A / B |
| Opción marcada a su valor por defecto (otra vez lo deshace) | Supr | Y |

En partida:

| Acción | Teclado | Mando |
|---|---|---|
| Recentrar | Inicio o Num0 | Mantener LB+RB 1 s (en pausa o en el título, RT) |
| Follow / Lock | Num5 | En pausa o en el título, LT |
| Distancia / ancho / escala del head tracking | Num6–Num9 / Num7–Num8 / Num1–Num4 | |
| Profundidad 3D / del HUD / de los menús | Num− Num+ / `[` `]` / O P | |
| Modo 2D | F6 | |
| Ráfaga de capturas / HUD de depuración / captura de los ojos / volcado | F9 / F10 / F11 / F12 (a `SilksongVR_Debug/` junto al juego) | |

Los atajos se cambian en el `.cfg` (sección `Atajos`) o en la pestaña «Menú y atajos».

Los ajustes se guardan en `BepInEx\config\silksongvr.mod.cfg`, y los tres perfiles propios, en `silksongvr.perfil1.txt`… en la misma carpeta.

## Herramientas

- `tools/TypeDump`: lista los tipos y miembros de un DLL del juego sin ejecutarlo.
  `dotnet run --project tools/TypeDump -- "<Managed>\Assembly-CSharp.dll" "^GameCameras$" --members`

## Licencias

Ver [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) (el paquete lleva `install/THIRD-PARTY-NOTICES.txt` y las licencias completas). Mod no oficial, no afiliado a Team Cherry; no contiene archivos del juego.
