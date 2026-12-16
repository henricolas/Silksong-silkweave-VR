#!/usr/bin/env bash
# Silkweave VR {VERSION}: instalador para SteamOS y Linux (Steam Frame sin PC, Steam Deck, Linux con Proton).
# Silkweave VR {VERSION}: installer for SteamOS and Linux (Steam Frame without a PC, Steam Deck, Linux with Proton).
#
#   bash instalar-steamos.sh                 instala o actualiza / install or update
#   bash instalar-steamos.sh uninstall       desinstala, deja tus ajustes / uninstall, keep your settings
#   bash instalar-steamos.sh purge           desinstala y borra tus ajustes / uninstall and delete your settings
#   bash instalar-steamos.sh logs            junta los registros en un .tar.gz / pack the logs into a .tar.gz
#   Detrás de la orden puede ir la carpeta del juego. / The game folder can follow the command.
#
# El juego tiene que correr con Proton (la versión de Windows): BepInEx y el mod son de Windows.
# The game has to run with Proton (the Windows version): BepInEx and the mod are Windows files.

set -u

VERSION="{VERSION}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
FILES="$HERE/files"
GAME_DIR_NAME="Hollow Knight Silksong"
GAME_EXE="Hollow Knight Silksong.exe"
MARKER="BepInEx/silksongvr-instalo-bepinex.txt"
LAUNCH='WINEDLLOVERRIDES="winhttp=n,b" %command%'

case "${LANG:-}${LC_ALL:-}" in es*|*es_*) ES=1 ;; *) ES=0 ;; esac
T() { if [ "$ES" = 1 ]; then printf '%s\n' "$1"; else printf '%s\n' "$2"; fi; }
ok() { printf '\033[32m%s\033[0m\n' "$(T "$1" "$2")"; }
warn() { printf '\033[33m%s\033[0m\n' "$(T "$1" "$2")"; }
fail() { printf '\033[31m%s\033[0m\n' "$(T "$1" "$2")" >&2; exit 1; }

# Bibliotecas de Steam: la carpeta de Steam y las que lista libraryfolders.vdf (tarjeta SD, otros discos).
libraries() {
    local root vdf
    for root in "$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root" \
                "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam"; do
        [ -d "$root/steamapps" ] || continue
        printf '%s\n' "$root"
        vdf="$root/steamapps/libraryfolders.vdf"
        [ -f "$vdf" ] && sed -n 's/^[[:space:]]*"path"[[:space:]]*"\(.*\)"[[:space:]]*$/\1/p' "$vdf"
    done | while IFS= read -r p; do readlink -f "$p" 2>/dev/null || printf '%s\n' "$p"; done | awk '!seen[$0]++'
}

find_game() {
    local lib
    while IFS= read -r lib; do
        if [ -d "$lib/steamapps/common/$GAME_DIR_NAME" ]; then printf '%s\n' "$lib/steamapps/common/$GAME_DIR_NAME"; return 0; fi
    done < <(libraries)
    return 1
}

# El número de Silksong en Steam, sacado de su appmanifest (para el registro de Proton).
app_id() {
    local lib m
    lib="$(dirname "$(dirname "$1")")"
    for m in "$lib"/appmanifest_*.acf; do
        [ -f "$m" ] || continue
        if grep -q "\"installdir\"[[:space:]]*\"$GAME_DIR_NAME\"" "$m"; then basename "$m" | sed 's/appmanifest_\([0-9]*\)\.acf/\1/'; return 0; fi
    done
    return 1
}

need_game() {
    GAME="${1:-}"
    if [ -z "$GAME" ]; then GAME="$(find_game)" || fail \
        "No encuentro Hollow Knight: Silksong en tus bibliotecas de Steam. Pon la carpeta del juego detrás de la orden." \
        "Hollow Knight: Silksong was not found in your Steam libraries. Put the game folder after the command."; fi
    [ -d "$GAME" ] || fail "No existe la carpeta $GAME." "The folder $GAME does not exist."
    echo "$(T "Juego" "Game"): $GAME"
}

install_mod() {
    need_game "${1:-}"
    [ -d "$FILES/BepInEx/plugins/SilksongVR" ] || fail \
        "Falta la carpeta files junto a este script. Descomprime el zip entero y vuelve a intentarlo." \
        "The files folder next to this script is missing. Unzip the whole zip and try again."
    if [ ! -f "$GAME/$GAME_EXE" ]; then
        warn "Este juego está instalado en su versión de Linux, y el mod necesita la de Windows con Proton." \
             "This game is installed as its Linux version, and the mod needs the Windows one with Proton."
        T "En Steam: Silksong → Propiedades → Compatibilidad → «Forzar el uso de una herramienta de compatibilidad» → Proton." \
          "In Steam: Silksong → Properties → Compatibility → \"Force the use of a specific Steam Play compatibility tool\" → Proton."
        T "Deja que Steam descargue la versión de Windows y vuelve a ejecutar este script." \
          "Let Steam download the Windows version, then run this script again."
        exit 1
    fi
    local bep="$GAME/BepInEx"
    [ -f "$bep/core/BepInEx.Core.dll" ] && fail \
        "Este juego tiene BepInEx 6 y Silkweave VR necesita BepInEx 5. Quita BepInEx 6 y vuelve a intentarlo." \
        "This game has BepInEx 6, and Silkweave VR needs BepInEx 5. Remove BepInEx 6 and try again."

    if [ -f "$bep/core/BepInEx.dll" ]; then
        T "BepInEx ya estaba instalado: se deja como está." "BepInEx was already installed: it is left as it is."
    else
        mkdir -p "$bep/core" "$bep/plugins" "$bep/patchers" || fail "No puedo escribir en $bep." "Cannot write to $bep."
        cp -r "$FILES/BepInEx/core/." "$bep/core/"
        printf 'Silkweave VR instaló BepInEx aquí. Al desinstalar Silkweave VR se quita si no queda ningún otro mod.\r\nSilkweave VR installed BepInEx here. Uninstalling Silkweave VR removes it if no other mod is left.\r\n' > "$GAME/$MARKER"
        T "BepInEx 5 instalado." "BepInEx 5 installed."
    fi
    local n
    for n in winhttp.dll doorstop_config.ini .doorstop_version; do
        [ -e "$GAME/$n" ] || cp "$FILES/$n" "$GAME/$n"
    done
    mkdir -p "$bep/plugins/SilksongVR"
    cp -r "$FILES/BepInEx/plugins/SilksongVR/." "$bep/plugins/SilksongVR/"

    for n in winhttp.dll doorstop_config.ini BepInEx/core/BepInEx.dll BepInEx/core/BepInEx.Preloader.dll; do
        [ -f "$GAME/$n" ] || fail "No se copió $n." "$n did not copy."
    done
    for n in "$FILES"/BepInEx/plugins/SilksongVR/*; do
        cmp -s "$n" "$bep/plugins/SilksongVR/$(basename "$n")" || fail "No se copió $(basename "$n")." "$(basename "$n") did not copy."
    done
    if ls "$bep/plugins" 2>/dev/null | grep -qi sterallax || find "$bep/plugins" -iname 'Sterallax*.dll' 2>/dev/null | grep -q .; then
        warn "Aviso: también está instalado Sterallax6DOF. Los dos mods mueven la cámara: quítalo de BepInEx/plugins antes de jugar." \
             "Warning: Sterallax6DOF is also installed. Both mods move the camera: remove it from BepInEx/plugins before playing."
    fi

    echo
    ok "Silkweave VR $VERSION está instalado." "Silkweave VR $VERSION is installed."
    echo
    T "Falta un paso en Steam (solo la primera vez): Silksong → Propiedades → General → Opciones de lanzamiento, pega:" \
      "One step left in Steam (first time only): Silksong → Properties → General → Launch options, paste:"
    echo
    echo "    $LAUNCH"
    echo
    T "Sin eso, Proton no carga BepInEx y el juego sale sin el mod." "Without it, Proton does not load BepInEx and the game starts without the mod."
    T "Para la primera prueba conviene guardar también el registro de Proton; entonces pega esto en su lugar:" \
      "For the first test it helps to keep Proton's log too; then paste this instead:"
    echo
    echo "    PROTON_LOG=1 $LAUNCH"
    echo
    T "Después abre Silksong. En el menú del mod (L3+R3), Rendimiento → «Bajo consumo» deja el mod ligero para el casco." \
      "Then start Silksong. In the mod menu (L3+R3), Performance → \"Low power\" makes the mod light enough for the headset."
    T "Si algo falla: bash \"$0\" logs, y pasa el archivo que crea." "If something fails: bash \"$0\" logs, and send the file it makes."
}

uninstall_mod() {
    local purge="$1"; need_game "${2:-}"
    local bep="$GAME/BepInEx"
    rm -rf "$bep/plugins/SilksongVR"
    local settings=()
    [ -d "$bep/config" ] && while IFS= read -r f; do settings+=("$f"); done < <(find "$bep/config" -maxdepth 1 -type f -name 'silksongvr.*')
    if [ "$purge" = 1 ]; then
        [ "${#settings[@]}" -gt 0 ] && rm -f "${settings[@]}"
        rm -rf "$GAME/SilksongVR_Debug"
        [ "${#settings[@]}" -gt 0 ] && T "Tus ajustes y perfiles de Silkweave VR se han borrado." "Your Silkweave VR settings and profiles were deleted."
    elif [ "${#settings[@]}" -gt 0 ]; then
        T "Tus ajustes y perfiles se quedan en $bep/config, por si vuelves a instalarlo." "Your settings and profiles stay in $bep/config, in case you install it again."
    fi
    if [ -f "$GAME/$MARKER" ]; then
        if [ -z "$(ls -A "$bep/plugins" 2>/dev/null)" ] && [ -z "$(ls -A "$bep/patchers" 2>/dev/null)" ]; then
            rm -rf "$GAME/winhttp.dll" "$GAME/doorstop_config.ini" "$GAME/.doorstop_version" \
                   "$bep/core" "$bep/plugins" "$bep/patchers" "$bep/cache" "$bep/LogOutput.log" "$bep/ErrorLog.log" "$bep/config/BepInEx.cfg" "$GAME/$MARKER"
            rmdir "$bep/config" 2>/dev/null; rmdir "$bep" 2>/dev/null
            T "BepInEx, que lo había puesto este instalador, también se ha quitado." "BepInEx, which this installer had added, was removed too."
        else
            warn "Hay otros mods de BepInEx, así que BepInEx se queda." "Other BepInEx mods were found, so BepInEx stays."
        fi
    elif [ -f "$bep/core/BepInEx.dll" ]; then
        T "BepInEx ya estaba antes de Silkweave VR, así que se queda." "BepInEx was there before Silkweave VR, so it stays."
    fi
    echo
    ok "Silkweave VR está desinstalado." "Silkweave VR is uninstalled."
    T "Puedes quitar las opciones de lanzamiento de Silksong en Steam." "You can remove Silksong's launch options in Steam."
}

# Junta en un archivo lo que hace falta para saber qué pasó: el registro de BepInEx, el de Proton y los ajustes.
pack_logs() {
    need_game "${1:-}"
    local id tmp out
    id="$(app_id "$GAME")" || id=""
    tmp="$(mktemp -d)" || fail "No puedo crear una carpeta temporal." "Cannot create a temporary folder."
    mkdir -p "$tmp/silkweavevr-logs"
    for f in "$GAME/BepInEx/LogOutput.log" "$GAME/BepInEx/ErrorLog.log" "$GAME/BepInEx/config/silksongvr.mod.cfg" \
             "$GAME/BepInEx/config/BepInEx.cfg" "$GAME/doorstop_config.ini"; do
        [ -f "$f" ] && cp "$f" "$tmp/silkweavevr-logs/"
    done
    [ -n "$id" ] && [ -f "$HOME/steam-$id.log" ] && cp "$HOME/steam-$id.log" "$tmp/silkweavevr-logs/"
    {
        echo "Silkweave VR $VERSION"
        echo "date: $(date -Iseconds)"
        echo "uname: $(uname -a)"
        [ -f /etc/os-release ] && grep -E '^(PRETTY_NAME|VERSION_ID|BUILD_ID)=' /etc/os-release
        echo "game: $GAME"
        echo "appid: ${id:-?}"
        echo "exe: $([ -f "$GAME/$GAME_EXE" ] && echo windows || echo missing)"
        echo "plugins:"; ls -la "$GAME/BepInEx/plugins" "$GAME/BepInEx/plugins/SilksongVR" 2>&1
        echo "loader:"; ls -la "$GAME/winhttp.dll" "$GAME/doorstop_config.ini" 2>&1
        echo "proton log: $([ -n "$id" ] && [ -f "$HOME/steam-$id.log" ] && echo yes || echo "no (PROTON_LOG=1 in launch options)")"
    } > "$tmp/silkweavevr-logs/system.txt" 2>&1
    out="$HERE/silkweavevr-logs-$(date +%Y%m%d-%H%M%S).tar.gz"
    tar -czf "$out" -C "$tmp" silkweavevr-logs || fail "No pude crear $out." "Could not create $out."
    rm -rf "$tmp"
    ok "Registros guardados en: $out" "Logs saved to: $out"
    [ -f "$GAME/BepInEx/LogOutput.log" ] || warn "No hay LogOutput.log: BepInEx no llegó a cargar (revisa las opciones de lanzamiento)." \
        "There is no LogOutput.log: BepInEx never loaded (check the launch options)."
}

case "${1:-install}" in
    install) install_mod "${2:-}" ;;
    uninstall) uninstall_mod 0 "${2:-}" ;;
    purge) uninstall_mod 1 "${2:-}" ;;
    logs) pack_logs "${2:-}" ;;
    *) install_mod "$1" ;;   # sin orden, el primer argumento es la carpeta del juego
esac
