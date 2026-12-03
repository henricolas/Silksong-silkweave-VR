# SilksongVR

Mod de realidad virtual para Hollow Knight: Silksong (en desarrollo). El plan completo está en [GUIA.md](GUIA.md) y lo que sabemos del juego, en [docs/game-notes.md](docs/game-notes.md).

## Estado

Fases 0 a 3: plugin BepInEx, menú de opciones en la pantalla del PC y herramientas de diagnóstico. Todavía no hay VR.

## Compilar

Requisitos: .NET SDK 8 y BepInEx 5 x64 instalado en la carpeta del juego (el proyecto usa sus DLL como referencia).

```powershell
dotnet build SilksongVR.csproj -c Release
```

El DLL se copia solo a `BepInEx\plugins\SilksongVR`. Con el juego abierto, la copia falla con un aviso: cierra el juego y vuelve a compilar. Si el juego está en otra carpeta, añade `-p:SilksongDir="ruta del juego"`.

## Controles

| Acción | Teclado | Mando |
|---|---|---|
| Abrir/cerrar el menú del mod | Insert (configurable) | Mantener L3+R3 |
| Elegir / cambiar | ↑↓ / ←→ (mantener para ir más rápido) | Cruceta o stick izquierdo |
| Cambiar de pestaña | RePág / AvPág | LB / RB |
| Aceptar / cerrar | Enter / Esc | A / B |
| HUD de depuración | F10 | |
| Volcado de diagnóstico | F12 (a `SilksongVR_Debug/` junto al juego) | |

Los ajustes se guardan en `BepInEx\config\silksongvr.mod.cfg`.

## Herramientas

- `tools/TypeDump`: lista los tipos y miembros de un DLL del juego sin ejecutarlo.
  `dotnet run --project tools/TypeDump -- "<Managed>\Assembly-CSharp.dll" "^GameCameras$" --members`

## Licencias

Ver [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt). Mod no oficial, no afiliado a Team Cherry; no contiene archivos del juego.
