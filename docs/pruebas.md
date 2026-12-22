# Matriz de pruebas del paquete

Para cada versión publicada, con el zip de `install/make_package.py` instalado con «Instalar Silkweave VR.bat» (no con el despliegue de `dotnet build`).
En cada casilla: **ok**, **falla** (y qué), o vacía si no se ha probado. Al lado, la versión, la tarjeta gráfica y la frecuencia.

Lo que se comprueba en el log (`BepInEx\LogOutput.log`): ni avisos ni errores de Silkweave VR, «Silkweave VR x.y.z cargado», la sesión de OpenXR en estado 5 y el «Desglose de CPU» (frames largos por cada 5 s).

## Instalador (sin casco)

Probado en una carpeta falsa con el instalador de 1.0.0 (2026-12-12):

| Caso | Resultado |
|---|---|
| Instalar sin BepInEx: pone BepInEx 5.4.23.6, el mod y la marca `BepInEx\silksongvr-instalo-bepinex.txt` | ok |
| Reinstalar: deja BepInEx como está | ok |
| Desinstalar: quita el mod; los ajustes se quedan; quita BepInEx si lo puso él y no hay otros mods | ok |
| Desinstalar y borrar (casilla o `purge`): también los ajustes, los perfiles y `SilksongVR_Debug` | ok |
| Con otro mod en `plugins`: BepInEx y su cargador se quedan | ok |
| BepInEx previo sin la marca: no se toca al desinstalar | ok |
| Aviso si está Sterallax6DOF | ok |
| Errores: carpeta sin el juego, BepInEx 6, falta la carpeta `files` (salida 1 y mensaje) | ok |
| Encuentra el juego en una biblioteca de Steam que no es la principal | ok |
| Textos en español y en inglés (`SVR_LANG=en`) | ok |
| Ventana: doble clic abre la ventana sin consola; estados antes de instalar, instalado, desinstalado, sin juego y con Sterallax (capturas con `SVR_SNAPSHOT`) | ok |
| Consola: `menu` (con respuesta), `install`, `uninstall`, `purge` | ok |
| `instalar-linux.sh` (en Git Bash, con una biblioteca de Steam falsa como la de SteamOS): encuentra el juego en la segunda biblioteca de `libraryfolders.vdf`, avisa si está la versión de Linux, instala, reinstala, aviso de Sterallax, `logs` (con el registro de Proton por el appmanifest), `uninstall` con ajustes, `purge` con y sin otros mods, sin juego, en inglés | ok |
| `SilkweaveVR-<versión>-linux.tar.gz`: `instalar-linux.sh` con finales de línea de Linux y permiso 755 | ok |
| `instalar-linux.sh` 2026-12-18 (Git Bash, biblioteca falsa): versión de Linux del juego, instalar en español e inglés, reinstalar, `logs`, desinstalar con otro mod, `purge`, juego fuera de las bibliotecas con la carpeta como argumento, sin terminal ni zenity instala | ok |
| Ventana del instalador de Linux (`install/linux-ui`) 2026-12-22, ejecutada en Windows con una biblioteca de Steam falsa: juego no encontrado, versión de Linux, listo, instalar, opciones de lanzamiento puestas, juntar registros, desinstalar con ajustes; en español e inglés | ok |
| Ventana en un Linux de verdad: se abre en GNOME, KDE y otro escritorio, elegir carpeta, copiar, abrir las propiedades en Steam | |
| Instalador de Linux probado por el usuario en su equipo, 2026-12-22 («está funcionando»; distribución, escritorio y casco sin apuntar) | ok |
| `instalar-linux.sh menu` en una terminal real, y sin escritorio | |
| Linux de PC con SteamVR para Linux y Proton: la VR arranca | |

## En el juego

| Escenario | Steam Frame (SteamVR) | Index / Pimax (SteamVR) | Quest 3 (Virtual Desktop) | Quest (Steam Link) |
|---|---|---|---|---|
| Instalar desde el zip sobre el juego y jugar | | | | |
| Desinstalar: el juego arranca sin el mod | | | | |
| Arranque sin SteamVR ni casco: juego en plano, sin errores | | | | |
| Asistente la primera vez (sin `silksongvr.mod.cfg`): título, entrar en partida, paso 1 a 6 | | | | |
| Idioma del menú por defecto según Windows | | | | |
| Título → partida → pausa → inventario → mapa → tienda | | | | |
| Cinemáticas y créditos | | | | |
| Combate intenso con partículas a la frecuencia del casco | | | | |
| Recentrar, follow / lock y modo 2D (F6) | | | | |
| Cambio de resolución o de ventana con el juego abierto | | | | |
| Mando Xbox y DualSense con Steam Input | | | | |
| Salir del juego con la VR activa: sin cuelgues | | | | |

## Steam Frame sin PC (experimental)

Pasos en [steam-frame-standalone.md](steam-frame-standalone.md).

| Caso | Resultado |
|---|---|
| Silksong en plano con Proton en el Frame, sin mod | ok |
| `instalar-linux.sh` en el Frame | ok |
| BepInEx carga con `WINEDLLOVERRIDES="winhttp=n,b"` (sale el aviso de Proton) | ok |
| Desarrollo → Sistema dice Proton/Wine | ok (Proton/Wine 11.0, Adreno 750) |
| OpenXR arranca (Estado de VR) | ok; solo 120 Hz, la sesión se queda en VISIBLE |
| Los dos ojos se ven bien en el casco | ok, también con el fondo compartido |
| Bajo consumo: fps y frames perdidos | 38–43 fps en Songclave, 55–57 en Bonetown (antes ~26); limita la CPU |
| `instalar-linux.sh logs` crea el archivo | |
| Recentrar con LB+RB | antes tardaba 20 s (sesión sin foco); arreglado, falta probarlo |
