# Vídeo de Silkweave VR: guion y lista de tomas

Un vídeo de unos **2 min 45 s** que enseña qué es el mod, cómo se instala y qué hace. Sin voz: textos en pantalla en
inglés (para Reddit, Nexus y YouTube) y subtítulos en español aparte. Si prefieres narrarlo, los textos sirven de guion.

Formato: 1920x1080, 60 fps, MP4 (H.264). Tú grabas las tomas; yo las monto con ffmpeg (cortes, textos, títulos,
animaciones en 3D a partir de las capturas F11 y el archivo de subtítulos).

## 1. Antes de grabar

**Programa:** [OBS Studio](https://obsproject.com) (gratis). Dos escenas:

- **«Casco»:** *Captura de ventana* de la vista de VR de **SteamVR** (menú de SteamVR → *Display VR View*), recortada a un ojo. Enseña lo
  que ves en el casco: la pantalla flotando, el entorno y el menú del mod.
- **«Escritorio»:** *Captura de pantalla* del monitor, para el instalador, GitHub y Nexus.

**Ajustes del mod para grabar:**

- HUD de depuración apagado (F10) y Desarrollo → nada a la vista.
- Rendimiento → «HUD compartido entre ojos» apagado (en Windows ya viene así).
- Una partida avanzada con zonas bonitas; nada de spoilers fuertes (jefes finales, zonas del final).
- Mueve la cabeza **despacio**: en vídeo, los giros rápidos marean. Para enseñar el 6DOF, inclínate hacia la pantalla y
  vuelve, sin girar.

**Capturas en 3D (F11):** cada pulsación guarda los dos ojos en `SilksongVR_Debug/` junto al juego. Con ellas hago las
animaciones que alternan ojo izquierdo y derecho (como las del README), que es lo único que enseña la profundidad en una
pantalla plana. Haz **8 a 10 capturas** en sitios con primer plano, personaje y fondo lejano, quieta la cámara del juego.

**Dónde dejar las tomas:** en una carpeta `video/` dentro del proyecto (está fuera de git), con los nombres de la tabla.

## 2. Escenas

| # | Tiempo | Toma (archivo) | Qué grabar | Texto en pantalla (EN) | Subtítulo (ES) |
|---|---|---|---|---|---|
| 1 | 0:00–0:08 | `01-intro` (lo hago yo) | Animación 3D de Songclave + título | **Silkweave VR** — Hollow Knight: Silksong in virtual reality | Silkweave VR: Hollow Knight: Silksong en realidad virtual |
| 2 | 0:08–0:22 | `02-diorama.mp4` (Casco) | Partida en modo Lock. Quieto 3 s, luego te inclinas hacia la pantalla y vuelves | The game becomes a diorama floating in front of you | El juego se convierte en un diorama que flota delante de ti |
| 3 | 0:22–0:40 | `03-*.png` (F11, lo monto yo) | 4 o 5 sitios distintos en 3D, 3–4 s cada uno | Each eye is drawn on its own: real stereo 3D, not a filter | Cada ojo se dibuja por separado: 3D estéreo de verdad, no un filtro |
| 4 | 0:40–0:52 | `04-cabeza.mp4` (Casco) | Te mueves a un lado y al otro mirando el borde de la escena | 6DOF head tracking: lean in and look around | Seguimiento de cabeza 6DOF: acércate y mira alrededor |
| 5 | 0:52–1:05 | `05-hud.mp4` (Casco) | Combate corto, luego abres el inventario y el mapa | The HUD, inventory and map have their own depth | El HUD, el inventario y el mapa tienen su propia profundidad |
| 6 | 1:05–1:18 | `06-entorno.mp4` (Casco) | En el menú del mod, Entorno: Ninguno → Sala oscura → Sala con paredes, partículas | Optional surroundings with particles that react to the game | Entorno opcional con partículas que reaccionan al juego |
| 7 | 1:18–1:42 | `07-instalar.mp4` (Escritorio) | Release de GitHub → descargar el zip → descomprimir → doble clic en `Instalar Silkweave VR.bat` → Install | Install: unzip, double-click, Install. BepInEx included | Instalar: descomprime, doble clic, Instalar. BepInEx incluido |
| 8 | 1:42–1:50 | `08-nexus.mp4` (Escritorio) | La página de Nexus y el zip manual en `BepInEx\plugins` | Or the manual zip from Nexus Mods (BepInEx 5 needed) | O el zip manual de Nexus Mods (hace falta BepInEx 5) |
| 9 | 1:50–2:08 | `09-asistente.mp4` (Casco) | Primera partida: el asistente, pasos de recentrar, pantalla y profundidad | A setup wizard guides you the first time | Un asistente te guía la primera vez |
| 10 | 2:08–2:28 | `10-menu.mp4` (Casco) | L3+R3, cambiar de pestaña con LB/RB, nivel Fácil → Avanzado, guardar un perfil | Hold L3+R3: eleven tabs, three levels, three profiles | Mantén L3+R3: once pestañas, tres niveles, tres perfiles |
| 11 | 2:28–2:36 | `11-controles.mp4` (Casco) | LB+RB para recentrar; en pausa, LT cambia entre Follow y Lock; F6 modo 2D | Recenter with LB+RB · Follow or Lock · 2D mode | Recentra con LB+RB · Follow o Lock · modo 2D |
| 12 | 2:36–2:45 | `12-final` (lo hago yo) | Tarjeta final | Free on Nexus Mods and GitHub · Tested on Steam Frame · Other headsets: tell me how it runs! | Gratis en Nexus Mods y GitHub · Probado en Steam Frame · Otros cascos: cuéntame cómo va |

Tarjeta final, en letra pequeña: *Inspired by Sterallax6DOF (SadMonsterParty) · OpenXR side based on OriVR
(scubasteve2365) · Unofficial fan mod, not affiliated with Team Cherry.*

## 3. Consejos

- Graba cada toma **más larga** de lo que pide la tabla (20–30 s): yo elijo el mejor trozo.
- En las tomas del casco, deja **2 s quieto** al principio y al final para los cortes.
- En `07-instalar`, oculta pestañas, marcadores y la ruta de usuario si salen tu nombre o datos personales.
- Si la VR View de SteamVR se ve muy pequeña, agrándala antes de grabar; OBS la escala.
- Música: solo si es libre de derechos (la del juego puede bloquear el vídeo en YouTube). Si no, sin música o con el
  sonido del juego muy bajo.

## 4. Qué haré con las tomas

1. Animaciones 3D de las capturas F11 (alternando ojos cada 0,15 s, con un pequeño fundido).
2. Intro y tarjeta final con `docs/images/title-en.jpg` y los textos de arriba.
3. Cortes de cada toma, textos en pantalla con el tipo de letra del título y transiciones cortas.
4. `SilkweaveVR.mp4` (1080p60), `SilkweaveVR.es.srt` (subtítulos en español) y una versión corta vertical de 30 s para
   Reddit o redes, si la quieres.
