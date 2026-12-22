<p align="center">
  <img src="docs/images/titulo.jpg" alt="Silkweave VR: realidad virtual para Hollow Knight: Silksong" width="100%">
</p>

<p align="center">
  <b>Versión 1.0.0</b> · Windows · SteamVR u otro runtime OpenXR · mando<br>
  <a href="README.md">English</a> · <a href="#instalar">Instalar</a> · <a href="#controles">Controles</a> · <a href="#compilar">Compilar</a> · <a href="#agradecimientos">Agradecimientos</a>
</p>

---

**Silkweave VR** convierte Hollow Knight: Silksong en un diorama que flota delante de ti. Cada ojo se dibuja por separado desde el mismo instante del juego (estéreo real con OpenXR, no un efecto de profundidad), y tu cabeza mueve la cámara con 6 grados de libertad. El HUD, los textos, el inventario y el mapa tienen su propia profundidad, y alrededor de la pantalla hay un entorno con partículas que reacciona al juego.

Su nombre interno (proyecto, plugin, carpeta y archivos de ajustes) sigue siendo SilksongVR.

## Cómo se ve

Una captura normal no puede enseñar la VR: con el casco, cada ojo recibe una imagen distinta, dibujada desde su propia posición, y el cerebro las junta en una sola con relieve. Estas animaciones alternan las dos imágenes de un mismo instante (ojo izquierdo, ojo derecho). Lo que se desliza entre una y otra es la profundidad: el primer plano, Hornet, el HUD y el fondo están cada uno a su distancia.

<table>
  <tr>
    <td><img src="docs/images/3d-songclave.gif" alt="Songclave en 3D: el árbol del primer plano y el HUD se desplazan respecto al fondo"></td>
    <td><img src="docs/images/3d-tienda.gif" alt="Una tienda en 3D: el cuadro de compra y el HUD tienen su propia profundidad"></td>
  </tr>
  <tr>
    <td><img src="docs/images/3d-fuego.gif" alt="Un puente sobre la lava en 3D"></td>
    <td><img src="docs/images/3d-musgo.gif" alt="Un prado de musgo en 3D"></td>
  </tr>
</table>

<sub>Los dos ojos capturados con F11 en un Steam Frame. En el casco la imagen no tiembla: esto solo enseña en una pantalla plana lo que cada ojo ve por separado.</sub>

## Estado

Jugable en VR y probado en un **Steam Frame a 120 Hz con SteamVR** (115–120 frames/s con una RTX 3070), con la actualización grande del juego (Unity 6000.0.61f1). Otros cascos deberían funcionar con OpenXR, pero aún no se han probado: la matriz de pruebas está en [docs/pruebas.md](docs/pruebas.md).

## Instalar

<p align="center"><img src="docs/images/instalador.png" alt="Ventana del instalador" width="620"></p>

1. Descomprime el zip de la versión (`SilkweaveVR-1.0.0.zip`) donde quieras.
2. Doble clic en **«Instalar Silkweave VR.bat»**. Se abre esta ventana: encuentra el juego en tus bibliotecas de Steam (si no, «Cambiar…» y eliges `Hollow Knight Silksong.exe`) y te dice qué hay instalado.
3. Pulsa **Instalar**. Pone BepInEx 5 si falta y copia el mod en `BepInEx\plugins\SilksongVR`. No cambia ningún archivo del juego.

Para desinstalar, el mismo botón **Desinstalar**: tus ajustes se guardan salvo que marques la casilla, y BepInEx solo se quita si lo puso el instalador y no queda otro mod. Sin ventana, `"Instalar Silkweave VR.bat" menu` abre un menú de texto, e `install`, `uninstall` y `purge` [carpeta] lo hacen sin preguntar. Lo que lee el jugador está en [install/LEEME.txt](install/LEEME.txt).

### Linux (experimental)

Con Silksong corriendo con Proton y SteamVR para Linux. Funciona en una primera prueba en Linux, pero se han probado pocas distribuciones y cascos: si algo falla, abre una incidencia con los registros.

1. Descarga [`SilkweaveVR-1.0.0-linux.tar.gz`](https://github.com/henricolas/Silksong-silkweave-VR/releases/tag/v1.0.0-linux), descomprímelo y abre `instalar-linux.sh` (en GNOME, clic derecho → «Ejecutar como programa»; en KDE, doble clic; o `bash instalar-linux.sh` en una terminal). Sale una ventana como la de Windows, que encuentra el juego en tus bibliotecas de Steam, también en Steam de Flatpak o Snap. Pulsa «Instalar». Va en las distribuciones habituales de 64 bits sin instalar nada más; donde no pueda abrirse, sale un menú de texto.
2. Solo la primera vez, en las opciones de lanzamiento de Silksong en Steam: `WINEDLLOVERRIDES="winhttp=n,b" %command%` (la ventana tiene un botón para copiarlo y otro para abrir las propiedades del juego).

`bash instalar-linux.sh uninstall`, `purge` y `logs` desinstalan, borran los ajustes o juntan los registros. Más en [install/LEEME-LINUX.txt](install/LEEME-LINUX.txt).

## Jugar

1. Arranca SteamVR (o el runtime OpenXR de tu casco) y después Silksong desde Steam. La VR arranca sola.
2. La primera vez que entras en una partida con el casco puesto se abre el **asistente**: recentrar, colocar la pantalla, profundidad, HUD y comodidad, con una explicación en cada paso. Se repite cuando quieras en General → Asistente.

<p align="center"><img src="docs/images/asistente.jpg" alt="Asistente de primera vez, paso de comodidad" width="560"></p>

## El menú del mod

Mantén **L3+R3** (o pulsa Insert) para abrirlo en el casco. Tiene once pestañas y tres niveles (Fácil, Medio y Avanzado) que deciden cuántas opciones se ven; cada opción explica lo que hace abajo. Y (o Supr) pone una opción en su valor por defecto, y tres perfiles propios guardan tus ajustes. Sale en inglés salvo que Windows esté en español.

<table>
  <tr>
    <td><img src="docs/images/menu.jpg" alt="Menú del mod, pestaña General, nivel Avanzado"></td>
    <td><img src="docs/images/menu-pantalla.jpg" alt="Menú del mod, pestaña Pantalla, nivel Fácil"></td>
  </tr>
</table>

<sub>A la izquierda, la pestaña General en el nivel Avanzado (con el estado de la VR y el rendimiento en directo); a la derecha, la pestaña Pantalla en el nivel Fácil.</sub>

Todas las opciones están explicadas en la sección 4 de [GUIA.md](GUIA.md).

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

Los atajos se cambian en el `.cfg` (sección `Atajos`) o en la pestaña «Menú y atajos». Los ajustes se guardan en `BepInEx\config\silksongvr.mod.cfg`, y los tres perfiles propios, en `silksongvr.perfil1.txt`… en la misma carpeta.

## Compilar

El mod tiene dos partes que se compilan por separado y acaban juntas en `build/`:

| Parte | Archivo | Con qué se compila | Cuándo hace falta |
|---|---|---|---|
| Plugin (C#): menú, cámaras, HUD, profundidad, todo lo que toca el juego | `SilksongVR.dll` | `dotnet build` | Cada vez que cambias algo en `src/` |
| Nativo (C++): la sesión de OpenXR con el casco y el dibujo en Direct3D 11 | `SilksongVRNative.dll` | CMake + Visual Studio | Solo cuando cambias `native/` |
| Loader de OpenXR de Khronos | `openxr_loader.dll` | No se compila: CMake lo copia del SDK | Lo copia el paso del nativo |

### 1. Lo que necesitas una sola vez

- **[.NET SDK 8](https://dotnet.microsoft.com/download/dotnet/8.0)** para el plugin.
- **[Visual Studio 2022 Build Tools](https://visualstudio.microsoft.com/visual-cpp-build-tools/)** con la carga de trabajo «Desarrollo para el escritorio con C++». Trae el compilador y CMake.
- **El loader de OpenXR 1.1.65**: de las [versiones de OpenXR-SDK-Source](https://github.com/KhronosGroup/OpenXR-SDK-Source/releases/tag/release-1.1.65), descarga `openxr_loader_windows-1.1.65.zip` y descomprímelo en `external/openxr_loader_1.1.65` (tiene que quedar `external/openxr_loader_1.1.65/x64/bin/openxr_loader.dll` y la carpeta `include`).
- **El juego con BepInEx 5 x64 instalado.** El proyecto no trae copias de los DLL del juego ni de BepInEx: los lee de la carpeta del juego (`Hollow Knight Silksong_Data\Managed` y `BepInEx\core`). La forma más fácil de tener BepInEx es instalar el mod una vez con el instalador.
- **Python 3**, solo para montar el zip.

`external/`, `build/` y `native/build/` no se suben al repositorio.

### 2. El nativo (solo si cambias `native/`)

Abre la «Developer PowerShell for VS 2022» (así `cmake` y el compilador están a mano), ve a la carpeta del repositorio y ejecuta:

```powershell
cmake -S native -B native/build -G "Visual Studio 17 2022" -A x64
```

```powershell
cmake --build native/build --config Release
```

El primero prepara el proyecto (solo la primera vez o si cambias `CMakeLists.txt`); el segundo compila. Deja `SilksongVRNative.dll` y `openxr_loader.dll` en `build/`. Tiene que ser `-A x64`: el juego es de 64 bits y CMake se para si no.

### 3. El plugin

Desde cualquier consola, en la carpeta del repositorio:

```powershell
dotnet build SilksongVR.csproj -c Release
```

Deja `SilksongVR.dll` en `build/` y, al terminar, copia los tres DLL de `build/` a `BepInEx\plugins\SilksongVR` del juego, así que basta con abrir el juego para probar el cambio.

- **El juego está abierto:** Windows bloquea el DLL y la copia falla con un aviso (la compilación sí sale bien). Cierra el juego y vuelve a compilar.
- **El juego está en otra carpeta:** el proyecto lo busca por defecto en `E:\SteamLibrary\steamapps\common\Hollow Knight Silksong`. Añade `-p:SilksongDir="ruta del juego"`.
- **Sin copiar al juego:** añade `-p:Deploy=false`.
- **Errores de que no encuentra tipos de BepInEx, Unity o el juego (`Assembly-CSharp`):** falta BepInEx en el juego o la ruta del juego no es la buena.

### 4. El zip para jugadores

```powershell
python install/make_package.py
```

Compila el plugin en Release (sin copiarlo al juego) y monta `build/package/SilkweaveVR-<versión>.zip` con el instalador, los tres DLL, BepInEx (copiado de tu juego: solo su cargador y `BepInEx/core`), los textos para el jugador y las licencias. Antes comprueba que el nativo de `build/` no es más antiguo que su código y que el loader es el 1.1.65, y después revisa el zip: falla si llevara archivos del juego, otros mods, ajustes, registros o capturas. La versión sale de `Plugin.Version` en `src/Plugin.cs`. Si no encuentra el juego en Steam, pásale la carpeta como argumento.

## Herramientas

- `tools/TypeDump`: lista los tipos y miembros de un DLL del juego sin ejecutarlo.
  `dotnet run --project tools/TypeDump -- "<Managed>\Assembly-CSharp.dll" "^GameCameras$" --members`
- [GUIA.md](GUIA.md): el plan, las fases, cada opción explicada y lo que se probó y no funcionó.
- [docs/game-notes.md](docs/game-notes.md): lo que sabemos del juego (cámaras, capas, la actualización grande).

## Agradecimientos

- **[Sterallax6DOF](https://www.nexusmods.com/hollowknightsilksong/mods/1182)**, de **SadMonsterParty**. Un mod de VR con head tracking 6DOF para Silksong y la inspiración de este proyecto: su pantalla virtual, la profundidad separada del HUD y los menús y el control por mando marcaron qué tenía que hacer Silkweave VR. Gracias. Silkweave VR no contiene código suyo; si te gusta jugar Silksong en VR, pruébalo también (no los instales a la vez: los dos mueven la cámara).
- **[OriVR](https://github.com/scubasteve2365/OriVR)**, de **scubasteve2365**: la base de la parte de OpenXR, el menú en el casco y el instalador (licencia MIT).
- **[BepInEx](https://github.com/BepInEx/BepInEx)** y **HarmonyX**, que hacen posible cargar y parchear el juego.
- **Khronos Group**, por el [loader de OpenXR](https://github.com/KhronosGroup/OpenXR-SDK-Source).
- **Team Cherry**, por Hollow Knight: Silksong.

## Licencias

Ver [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) (el paquete lleva `install/THIRD-PARTY-NOTICES.txt` y las licencias completas). Mod no oficial de aficionados, no hecho ni aprobado por Team Cherry; no contiene archivos del juego. Las capturas son del juego con el mod y pertenecen a sus autores.
