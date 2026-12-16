# Silkweave VR en el Steam Frame sin PC (experimental)

> **Aparcada (diciembre de 2026):** fuera del README y del zip de la versión. El script `install/instalar-steamos.sh`
> y esta guía se quedan para retomarla; para volver a meter el script en el zip, ponlo en `SCRIPTS` de `install/make_package.py`.

Esta guía es para probar si Silkweave VR funciona con Silksong corriendo **en el propio Steam Frame**, sin un PC que le mande la imagen. No está probado todavía: el objetivo de la primera prueba es saber hasta dónde llega y traer los registros.

## Cómo funcionaría

El Frame lleva un chip ARM (Snapdragon 8 Gen 3) con SteamOS. Silksong y el mod son de Windows y x86, así que corren a través de dos capas:

- **Proton** traduce Windows a Linux. Direct3D 11 pasa a Vulkan con DXVK, y OpenXR pasa al runtime del casco con el puente de Proton (wineopenxr).
- **FEX** traduce las instrucciones x86 a ARM.

El mod no cambia nada para esto: es el mismo zip que en Windows. Lo que puede fallar está en esas capas, sobre todo en tres sitios:

1. **BepInEx no carga**: faltan las opciones de lanzamiento. El juego arranca, pero el mod no.
2. **OpenXR no arranca dentro de Proton**: el juego y el mod cargan, pero la VR no empieza. El registro lo dice en las líneas `OpenXR runtime:`, `runtime ...` y `headset ...`.
3. **La imagen de los ojos no llega bien o va lenta**: el mod dibuja cada ojo enganchándose a Direct3D 11, que en Proton es DXVK.

## Lo que necesitas

- Silksong instalado **en el Frame**.
- El zip de Silkweave VR (`SilkweaveVR-<versión>.zip`) copiado al Frame.
- El modo escritorio del Frame (o una terminal) para ejecutar un script. Para pasar archivos entre el PC y el Frame vale una memoria USB, una carpeta compartida o cualquier forma de copiar archivos que uses con SteamOS.

## Paso 1: que Silksong funcione en plano

Antes del mod, comprueba que Silksong arranca y se juega en el Frame sin nada.

1. En Steam, en el Frame: Silksong → **Propiedades → Compatibilidad** → marca «Forzar el uso de una herramienta de compatibilidad de Steam Play» y elige **Proton** (el más nuevo, o Proton Experimental). Silksong tiene versión de Linux, y Steam usaría esa: el mod necesita la de Windows. Steam descargará la versión de Windows.
2. Abre Silksong, entra en una partida y sal.

Si en plano ya no funciona o va muy lento, el mod no lo va a arreglar: para aquí y apúntalo.

## Paso 2: instalar el mod

1. Descomprime el zip en el Frame (por ejemplo en `~/Descargas`).
2. Abre una terminal en esa carpeta y ejecuta:

```bash
bash SilkweaveVR/instalar-steamos.sh
```

El script busca el juego en tus bibliotecas de Steam (también en la tarjeta SD), pone BepInEx 5 si falta y copia el mod en `BepInEx/plugins/SilksongVR`. Si te dice que el juego está en su versión de Linux, vuelve al paso 1.

3. En Steam: Silksong → **Propiedades → General → Opciones de lanzamiento**, y pega:

```
PROTON_LOG=1 WINEDLLOVERRIDES="winhttp=n,b" %command%
```

`WINEDLLOVERRIDES` hace que Proton cargue BepInEx; sin eso el juego arranca sin el mod. `PROTON_LOG=1` guarda el registro de Proton en `~/steam-<número del juego>.log`, que es muy útil la primera vez (cuando todo vaya bien se puede quitar).

## Paso 3: probar

1. Abre Silksong desde la biblioteca del Frame.
2. Si el mod ha cargado, a los pocos segundos sale un aviso abajo: «Proton: sin PC, prueba Rendimiento → Bajo consumo».
3. Abre el menú del mod (mantén **L3+R3**). En **Desarrollo → Sistema** debe poner «Proton/Wine …». En **General → Estado de VR** se ve si OpenXR ha arrancado.
4. Pulsa **Rendimiento → Bajo consumo (casco sin PC) → Aplicar**: resolución al 75 %, sin entorno ni partículas, el monitor como copia del casco y el fondo compartido entre ojos. (El Frame solo ofrece 120 Hz: si el juego no llega, SteamVR baja a 60 y rellena los frames que faltan.)
5. Entra en una partida, juega un par de minutos y mira **General → Rendimiento**: frames por segundo, frames perdidos y cuánto tarda en dibujar los ojos.

Apunta lo que veas:

- ¿Sale el aviso de Proton? (si no, BepInEx no ha cargado)
- ¿Qué pone en Estado de VR?
- ¿Se ve el juego en 3D en el casco? ¿Se ven bien los dos ojos?
- ¿Cuántos fps y frames perdidos con Bajo consumo?

### Lo que se ha medido (diciembre de 2026)

Steam Frame con SteamOS 0.5.11, Proton 11.0 (ARM64), GPU Adreno 750 (Turnip):

| Ajustes | Songclave | Bonetown |
|---|---|---|
| Sin Bajo consumo (monitor dibujado aparte, fondo por ojo) | ~26 fps | — |
| Bajo consumo (monitor como copia, fondo compartido) | 38–43 fps | 55–57 fps |
| Bajo consumo y HUD compartido entre ojos | 54–63 fps | — |

Con «Medir qué cuesta más» en Songclave (HUD y fondo compartidos): dibujar en 2D (un ojo) da unos +12 fps; quitar la
profundidad de lo cercano, unos +4 a +8; el HUD y el fondo por ojo cuestan 6 a 9 fps cada uno; la sombra y el relieve del
HUD, casi nada. En salas sencillas el juego llega a 70–72 fps.

Probado y descartado: fijar hilos al núcleo rápido del Snapdragon (el 7; Proton ARM64 se lo pasa a Wine como
`WINE_CPU_TOPOLOGY=5:3,4,5,6,7`, así que para el juego es el procesador 4). Con el hilo de render o con el hilo
principal en ese núcleo, el resultado quedó dentro del ruido de la medición (unos ±4 fps).

Lo que limita es la CPU: el juego emulado (unos 7–13 ms por frame) más dibujar los dos ojos (unos 12 ms). La GPU va sobrada.
En el Frame la sesión de OpenXR se queda en «visible» y no pasa a «con foco»; el mod lo tiene en cuenta (recentrado y asistente).

## Paso 4: traer los registros

Cierra el juego y ejecuta:

```bash
bash SilkweaveVR/instalar-steamos.sh logs
```

Crea `silkweavevr-logs-<fecha>.tar.gz` junto al script, con el registro de BepInEx, el de Proton, tus ajustes y un resumen del sistema. Pásalo al PC y con eso se ve en qué punto se para.

## Quitarlo

```bash
bash SilkweaveVR/instalar-steamos.sh uninstall
```

Deja tus ajustes por si vuelves; `purge` en vez de `uninstall` también los borra. Quita además las opciones de lanzamiento en Steam y, si quieres, vuelve a la versión de Linux en Compatibilidad.

## Qué haremos según el resultado

| Resultado | Siguiente paso |
|---|---|
| Funciona y va fluido | Ajustar el perfil de Bajo consumo con lo que se vea en Rendimiento y documentarlo como compatible. |
| Funciona pero va lento | Medir qué cuesta más (dibujar los ojos, la CPU emulada) y recortar: menos resolución, menos Hz, quitar pases. |
| OpenXR no arranca | Mirar en el registro dónde falla. Puede depender de una versión más nueva de Proton o de una capa de OpenXR para el Frame. |
| No carga BepInEx | Revisar las opciones de lanzamiento y `doorstop_config.ini` en el registro de Proton. |
| Nada de lo anterior sirve | Estudiar un port a la versión de Linux del juego (Vulkan en vez de Direct3D 11): varias semanas de trabajo. |
