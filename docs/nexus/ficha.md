# Página de Silkweave VR en Nexus Mods

Lo que pide Nexus al crear la página (https://www.nexusmods.com, menú de tu perfil → Upload a mod → Hollow Knight: Silksong),
campo por campo. El texto largo está en [descripcion.bbcode.txt](descripcion.bbcode.txt): cópialo entero en «Description».

## 1. Mod details

| Campo | Valor |
|---|---|
| Mod name | `Silkweave VR` |
| Language | English |
| Version | `1.0.0` |
| Category | La más cercana de la lista de Silksong: *Visuals and Graphics* o, si existe, *VR* / *Utilities* |
| Author | Tu nombre de autor en Nexus |
| Created by | Tu nombre de autor (y, si quieres, «based on OriVR by scubasteve2365») |
| Adult content | No |

**Brief overview** (máximo 350 caracteres; este tiene 295):

```
Play Hollow Knight: Silksong in VR as a 3D diorama floating in front of you. Real stereo 3D through OpenXR (each eye drawn on its own), 6DOF head tracking, depth for the HUD, menus, inventory and map, an in-headset menu and a one-click installer. Windows, SteamVR or any OpenXR runtime, gamepad.
```

**Detailed description:** el contenido de `descripcion.bbcode.txt`.

## 2. Media (imágenes)

Sube estas de `docs/images/`, en este orden. La primera es la imagen principal (la miniatura).

| Imagen | Uso | Título sugerido |
|---|---|---|
| `3d-songclave.gif` | Principal (16:9) | Songclave in stereo 3D (left and right eye) |
| `title-en.jpg` | Cabecera (1280x400) | Silkweave VR |
| `3d-tienda.gif` | Galería | A shop: the purchase box and the HUD have their own depth |
| `3d-fuego.gif` | Galería | A bridge over lava |
| `3d-musgo.gif` | Galería | A moss meadow |
| `menu.jpg` | Galería | Mod menu, General tab |
| `menu-pantalla.jpg` | Galería | Mod menu, Screen tab |
| `asistente.jpg` | Galería | Setup wizard, comfort step |
| `installer-en.png` | Galería | Installer |

Nota para quien mire los GIF en una pantalla plana: alternan el ojo izquierdo y el derecho del mismo momento; en el casco
no tiembla. Si Nexus muestra los GIF quietos como miniatura, usa la captura que prefieras como principal.

## 3. Files

Nexus puso en cuarentena el zip con instalador: el `.bat` abre PowerShell oculto con `-ExecutionPolicy Bypass` y se lee a
sí mismo con `Invoke-Expression`, lo mismo que hace mucho malware. Para Nexus va el **paquete manual**, sin instalador
ni BepInEx; el del instalador se queda en GitHub.

| Campo | Valor |
|---|---|
| Archivo | `build/package/SilkweaveVR-1.0.0-manual.zip` (lo crea `python install/make_package.py`) |
| Contenido | `BepInEx/plugins/SilksongVR/`: las tres DLL, `README-SilkweaveVR.txt`, `THIRD-PARTY-NOTICES.txt` y `licences/` |
| File name | `Silkweave VR 1.0.0` |
| Version | `1.0.0` |
| Category | Main files |
| Description | `Unzip into the game folder (BepInEx 5 needed). One-click installer and source code on GitHub.` |
| Mod manager download | Activado: la estructura `BepInEx/plugins/...` sirve para Vortex. |

## 4. Requirements

- Off-site requirements:
  - `BepInEx 5` (https://github.com/BepInEx/BepInEx/releases): «x64, 5.4.23 or newer».
  - `SteamVR` (https://store.steampowered.com/app/250820/SteamVR/): «or any other OpenXR runtime for your headset».
- Mods incompatibles: Sterallax6DOF, porque los dos mueven la cámara (ya está en la descripción).

## 5. Permissions and credits

Esto lo decides tú. Una propuesta razonable:

- Upload permission: *You must get permission from me before you are allowed to upload this file to other sites.*
- Modification permission: *You are allowed to modify my files and release bug fixes or improve on the features so long as you credit me as the original creator.*
- Conversion permission: *You are not allowed to convert this file to work on other games.*
- Asset use permission: *You are allowed to use the assets in this file without permission as long as you credit me.*
- Credits: `Based on OriVR by scubasteve2365 (MIT). Inspired by Sterallax6DOF by SadMonsterParty. BepInEx and HarmonyX. OpenXR loader by the Khronos Group.`

La parte de OriVR es MIT y su aviso tiene que ir en el zip (ya va en `THIRD-PARTY-NOTICES.txt`).

## 6. Antes de publicar

- Primero guarda la página como *hidden* / no publicada, revisa cómo se ve la descripción y las imágenes, y después publica.
- En la pestaña *Posts*, un primer comentario fijado pidiendo informes de otros cascos (Quest, Index, Pico, Vive) con el
  `BepInEx\LogOutput.log`.
- Cuando esté publicada, cambia `[LINK]` del post de Reddit por el enlace de Nexus.
