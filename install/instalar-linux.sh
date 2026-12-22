#!/usr/bin/env bash
# Silkweave VR {VERSION}: instalador para Linux (PC con casco de VR, Silksong con Proton) y SteamOS.
# Silkweave VR {VERSION}: installer for Linux (PC VR headset, Silksong through Proton) and SteamOS.
#
#   bash instalar-linux.sh                 abre la ventana del instalador (o el menú, sin escritorio) / opens the installer window (or the menu)
#   bash instalar-linux.sh menu            menú de texto / text menu
#   bash instalar-linux.sh install         instala o actualiza / install or update
#   bash instalar-linux.sh uninstall       desinstala, deja tus ajustes / uninstall, keep your settings
#   bash instalar-linux.sh purge           desinstala y borra tus ajustes / uninstall and delete your settings
#   bash instalar-linux.sh logs            junta los registros en un .tar.gz / pack the logs into a .tar.gz
#   Detrás de la orden puede ir la carpeta del juego. / The game folder can follow the command.
#
# El juego tiene que correr con Proton (la versión de Windows): BepInEx y el mod son de Windows. La VR llega a Proton
# por OpenXR (SteamVR para Linux, u otro runtime que Proton sepa usar).
# The game has to run with Proton (the Windows version): BepInEx and the mod are Windows files. VR reaches Proton
# through OpenXR (SteamVR for Linux, or another runtime Proton can use).

set -u

VERSION="{VERSION}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
SELF="$HERE/$(basename "${BASH_SOURCE[0]}")"
FILES="$HERE/files"
WINDOW="$HERE/silkweave-vr-installer"
GAME_DIR_NAME="Hollow Knight Silksong"
GAME_EXE="Hollow Knight Silksong.exe"
MARKER="BepInEx/silksongvr-instalo-bepinex.txt"
LAUNCH='WINEDLLOVERRIDES="winhttp=n,b" %command%'

case "${LC_ALL:-}${LC_MESSAGES:-}${LANG:-}" in es*|*es_*) ES=1 ;; *) ES=0 ;; esac
# La ventana (silkweave-vr-installer) usa este mismo script con SVR_GUI=1 y su idioma en SVR_ES: cada línea sale como «tipo|texto».
GUI="${SVR_GUI:-0}"
ES="${SVR_ES:-$ES}"
pick() { if [ "$ES" = 1 ]; then printf '%s' "$1"; else printf '%s' "$2"; fi; }
line() { if [ "$GUI" = 1 ]; then printf '%s|%s\n' "$1" "$3"; elif [ -n "$2" ]; then printf '\033[%sm%s\033[0m\n' "$2" "$3"; else printf '%s\n' "$3"; fi; }
T() { line info "" "$(pick "$1" "$2")"; }
ok() { line ok 32 "$(pick "$1" "$2")"; }
warn() { line warn 33 "$(pick "$1" "$2")"; }
fail() { line err 31 "$(pick "$1" "$2")" >&2; exit 1; }
gap() { [ "$GUI" = 1 ] || echo; }

# Carpetas de Steam: normal, Flatpak o Snap.
steam_roots() {
    local root
    for root in "$HOME/.local/share/Steam" "$HOME/.steam/steam" "$HOME/.steam/root" "$HOME/.steam/debian-installation" \
                "$HOME/.var/app/com.valvesoftware.Steam/.local/share/Steam" \
                "$HOME/snap/steam/common/.local/share/Steam"; do
        [ -d "$root/steamapps" ] && printf '%s\n' "$root"
    done
}

# Bibliotecas: las carpetas de Steam y las que lista su libraryfolders.vdf (otros discos).
libraries() {
    local root vdf
    steam_roots | while IFS= read -r root; do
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
    [ "$GUI" = 1 ] || T "Juego: $GAME" "Game: $GAME"
}

# Con el juego abierto los archivos están en uso.
running() { command -v pgrep >/dev/null 2>&1 && pgrep -f 'Hollow Knight Silksong\.exe' >/dev/null 2>&1; }
need_closed() { if running; then fail "Silksong está abierto: ciérralo y vuelve a intentarlo." "Silksong is running: close it and try again."; fi; }

has_sterallax() { find "$1/BepInEx/plugins" -iname '*sterallax*' 2>/dev/null | grep -q .; }

# El runtime de OpenXR activo (SteamVR, Monado, WiVRn...), o nada.
openxr_runtime() {
    local f name
    for f in "${XR_RUNTIME_JSON:-}" "${XDG_CONFIG_HOME:-$HOME/.config}/openxr/1/active_runtime.json" \
             /etc/xdg/openxr/1/active_runtime.json /usr/share/openxr/1/active_runtime.json; do
        [ -n "$f" ] && [ -f "$f" ] || continue
        name="$(sed -n 's/.*"name"[[:space:]]*:[[:space:]]*"\([^"]*\)".*/\1/p' "$f" | head -n 1)"
        [ -n "$name" ] || name="$(basename "$(readlink -f "$f")" .json)"
        printf '%s\n' "$name"; return 0
    done
    return 1
}

# ¿Están ya puestas las opciones de lanzamiento? Solo lee los ajustes de Steam; nunca los cambia.
launch_set() {
    local root cfg
    [ -n "$1" ] || return 1
    while IFS= read -r root; do
        for cfg in "$root"/userdata/*/config/localconfig.vdf; do
            [ -f "$cfg" ] || continue
            awk -v id="\"$1\"" '
                !f && $1 == id && NF == 1 { f = 1; d = 0; next }
                f && $1 == "{" { d++ }
                f && $1 == "}" { d--; if (d <= 0) f = 0 }
                f && /"LaunchOptions"/ && /winhttp=n,b/ { hit = 1 }
                END { exit !hit }' "$cfg" && return 0
        done
    done < <(steam_roots)
    return 1
}

# Lo que enseña la ventana, una clave por línea. No cambia nada.
status() {
    local g="${1:-}" bep mod=none n id=""
    [ -n "$g" ] || g="$(find_game)" || g=""
    [ -d "$g" ] || g=""
    bep="$g/BepInEx"
    echo "version=$VERSION"
    echo "files=$([ -f "$FILES/BepInEx/plugins/SilksongVR/SilksongVR.dll" ] && echo 1 || echo 0)"
    echo "game=$g"
    echo "runtime=$(openxr_runtime || true)"
    [ -n "$g" ] || return 0
    id="$(app_id "$g")" || id=""
    if [ -f "$bep/plugins/SilksongVR/SilksongVR.dll" ]; then
        mod=same
        for n in "$FILES"/BepInEx/plugins/SilksongVR/*; do cmp -s "$n" "$bep/plugins/SilksongVR/$(basename "$n")" || mod=other; done
    fi
    echo "exe=$(if [ -f "$g/$GAME_EXE" ]; then echo 1; elif [ -d "$g/Hollow Knight Silksong_Data" ]; then echo linux; else echo 0; fi)"
    echo "appid=$id"
    echo "bepinex=$(if [ -f "$bep/core/BepInEx.Core.dll" ]; then echo 6; elif [ -f "$bep/core/BepInEx.dll" ]; then echo 5; else echo none; fi)"
    echo "mod=$mod"
    echo "settings=$(find "$bep/config" -maxdepth 1 -name 'silksongvr.*' 2>/dev/null | grep -q . && echo 1 || echo 0)"
    echo "sterallax=$(has_sterallax "$g" && echo 1 || echo 0)"
    echo "launch=$(launch_set "$id" && echo 1 || echo 0)"
    echo "running=$(running && echo 1 || echo 0)"
}

# Copia las opciones de lanzamiento al portapapeles si hay con qué (Wayland o X11).
copy_launch() {
    if command -v wl-copy >/dev/null 2>&1 && [ -n "${WAYLAND_DISPLAY:-}" ]; then printf '%s' "$LAUNCH" | wl-copy 2>/dev/null && return 0; fi
    if command -v xclip >/dev/null 2>&1 && [ -n "${DISPLAY:-}" ]; then printf '%s' "$LAUNCH" | xclip -selection clipboard 2>/dev/null && return 0; fi
    if command -v xsel >/dev/null 2>&1 && [ -n "${DISPLAY:-}" ]; then printf '%s' "$LAUNCH" | xsel --clipboard --input 2>/dev/null && return 0; fi
    return 1
}

install_mod() {
    need_game "${1:-}"
    [ -d "$FILES/BepInEx/plugins/SilksongVR" ] || fail \
        "Falta la carpeta files junto a este script. Descomprime el archivo entero y vuelve a intentarlo." \
        "The files folder next to this script is missing. Extract the whole archive and try again."
    if [ ! -f "$GAME/$GAME_EXE" ]; then
        warn "Este juego está instalado en su versión de Linux, y el mod necesita la de Windows con Proton." \
             "This game is installed as its Linux version, and the mod needs the Windows one with Proton."
        T "En Steam: Silksong → Propiedades → Compatibilidad → «Forzar el uso de una herramienta de compatibilidad» → Proton." \
          "In Steam: Silksong → Properties → Compatibility → \"Force the use of a specific Steam Play compatibility tool\" → Proton."
        T "Deja que Steam descargue la versión de Windows y vuelve a ejecutar este instalador." \
          "Let Steam download the Windows version, then run this installer again."
        exit 1
    fi
    need_closed
    local bep="$GAME/BepInEx"
    if [ -f "$bep/core/BepInEx.Core.dll" ]; then fail \
        "Este juego tiene BepInEx 6 y Silkweave VR necesita BepInEx 5. Quita BepInEx 6 y vuelve a intentarlo." \
        "This game has BepInEx 6, and Silkweave VR needs BepInEx 5. Remove BepInEx 6 and try again."; fi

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
    if has_sterallax "$GAME"; then
        warn "Aviso: también está instalado Sterallax6DOF. Los dos mods mueven la cámara: quítalo de BepInEx/plugins antes de jugar." \
             "Warning: Sterallax6DOF is also installed. Both mods move the camera: remove it from BepInEx/plugins before playing."
    fi

    gap
    ok "Silkweave VR $VERSION está instalado." "Silkweave VR $VERSION is installed."
    [ "$GUI" = 1 ] && return 0   # la ventana enseña el último paso a su manera
    echo
    T "Falta un paso en Steam (solo la primera vez): Silksong → Propiedades → General → Opciones de lanzamiento, pega:" \
      "One step left in Steam (first time only): Silksong → Properties → General → Launch options, paste:"
    echo
    echo "    $LAUNCH"
    echo
    if copy_launch; then T "(Ya está copiado en el portapapeles.)" "(It is already in the clipboard.)"; fi
    T "Sin eso, Proton no carga BepInEx y el juego sale sin el mod." "Without it, Proton does not load BepInEx and the game starts without the mod."
    echo
    T "Después abre SteamVR (u otro runtime OpenXR que Proton sepa usar) y luego Silksong. La VR arranca sola." \
      "Then start SteamVR (or another OpenXR runtime Proton can use), then Silksong. VR starts by itself."
    T "Si el juego sale en plano: menú del mod (L3+R3 o Insert) → General → «Estado de VR» dice por qué." \
      "If the game runs flat: mod menu (L3+R3 or Insert) → General → \"VR status\" says why."
    T "Si algo falla: bash \"$SELF\" logs, y pasa el archivo que crea." "If something fails: bash \"$SELF\" logs, and send the file it makes."
}

uninstall_mod() {
    local purge="$1"; need_game "${2:-}"
    need_closed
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
    gap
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
        echo "uname: $(uname -srm)"
        [ -f /etc/os-release ] && grep -E '^(PRETTY_NAME|VERSION_ID|BUILD_ID)=' /etc/os-release
        echo "game: $GAME"
        echo "appid: ${id:-?}"
        echo "exe: $([ -f "$GAME/$GAME_EXE" ] && echo windows || echo missing)"
        echo "plugins:"; ls -la "$GAME/BepInEx/plugins" "$GAME/BepInEx/plugins/SilksongVR" 2>&1
        echo "loader:"; ls -la "$GAME/winhttp.dll" "$GAME/doorstop_config.ini" 2>&1
        echo "openxr runtime: $(openxr_runtime || echo none)"
        echo "launch options: $(launch_set "$id" && echo set || echo "not found")"
        echo "proton log: $([ -n "$id" ] && [ -f "$HOME/steam-$id.log" ] && echo yes || echo "no (PROTON_LOG=1 in launch options)")"
    } > "$tmp/silkweavevr-logs/system.txt" 2>&1
    out="$HERE/silkweavevr-logs-$(date +%Y%m%d-%H%M%S).tar.gz"
    tar -czf "$out" -C "$tmp" silkweavevr-logs || { rm -rf "$tmp"; fail "No pude crear $out." "Could not create $out."; }
    rm -rf "$tmp"
    ok "Registros guardados en: $out" "Logs saved to: $out"
    [ -f "$GAME/BepInEx/LogOutput.log" ] || warn "No hay LogOutput.log: BepInEx no llegó a cargar (revisa las opciones de lanzamiento)." \
        "There is no LogOutput.log: BepInEx never loaded (check the launch options)."
}

run() {
    case "$1" in
        install) install_mod "${2:-}" ;;
        uninstall) uninstall_mod 0 "${2:-}" ;;
        purge) uninstall_mod 1 "${2:-}" ;;
        logs) pack_logs "${2:-}" ;;
        status) status "${2:-}" ;;
        menu) menu ;;
        *) if [ -d "$1" ]; then install_mod "$1"; else fail "Orden desconocida: $1" "Unknown command: $1"; fi ;;
    esac
}

menu() {
    echo "Silkweave VR $VERSION"
    echo "  1) $(pick "Instalar o actualizar" "Install or update")"
    echo "  2) $(pick "Desinstalar (guarda tus ajustes)" "Uninstall (keep your settings)")"
    echo "  3) $(pick "Desinstalar y borrar mis ajustes" "Uninstall and delete my settings")"
    echo "  4) $(pick "Juntar los registros" "Pack the logs")"
    echo "  0) $(pick "Salir" "Quit")"
    local c; read -r -p "> " c || return 0
    # En un subshell: si algo falla, la terminal espera igualmente para que se pueda leer.
    case "$c" in 1) (run install) ;; 2) (run uninstall) ;; 3) (run purge) ;; 4) (run logs) ;; *) return 0 ;; esac
    echo; read -r -p "$(pick "Pulsa Intro para cerrar." "Press Enter to close.")" _ || true
}

# La ventana es un programa para PC de 64 bits (x86_64) y necesita un escritorio.
window() {
    [ -n "${DISPLAY:-}${WAYLAND_DISPLAY:-}" ] && [ "$(uname -m)" = x86_64 ] && [ -f "$WINDOW" ] || return 1
    [ -x "$WINDOW" ] || chmod +x "$WINDOW" 2>/dev/null
    "$WINDOW"
}

if [ $# -gt 0 ]; then run "$@"
elif window; then :
elif [ -t 0 ]; then menu
else fail "No se pudo abrir la ventana. En una terminal: bash \"$SELF\" menu" "The window could not open. In a terminal: bash \"$SELF\" menu"
fi
