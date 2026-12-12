@echo off
rem SilksongVR: instalador / installer. Doble clic, o / Double click, or:
rem   "Instalar SilksongVR.bat" install [carpeta del juego]     instala o actualiza / installs or updates
rem   "Instalar SilksongVR.bat" uninstall [carpeta del juego]   desinstala y guarda tus ajustes / uninstalls, keeps your settings
rem   "Instalar SilksongVR.bat" purge [carpeta del juego]       desinstala y borra tus ajustes / uninstalls, deletes your settings
rem Solo toca la carpeta del juego: no cambia ningun archivo del juego y al desinstalar quita lo que puso.
rem It only touches the game folder: no game file is changed, and uninstall removes what it added.
setlocal
set "SVR_HERE=%~dp0"
set "SVR_ARG=%~1"
set "SVR_GAME=%~2"
set "SVR_SELF=%~f0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "$t = Get-Content -LiteralPath $env:SVR_SELF -Raw -Encoding UTF8; $s = $t.Substring($t.IndexOf('#PS' + 'START') + 8); Invoke-Expression $s"
set "SVR_RESULT=%ERRORLEVEL%"
if "%SVR_ARG%"=="" pause
exit /b %SVR_RESULT%

#PSSTART
$ErrorActionPreference = 'Stop'
$here = $env:SVR_HERE
$files = Join-Path $here 'files'
$arg = $env:SVR_ARG
$given = $env:SVR_GAME
$exe = 'Hollow Knight Silksong.exe'
$marker = 'BepInEx\silksongvr-instalo-bepinex.txt'
$es = ((Get-UICulture).TwoLetterISOLanguageName -eq 'es') -or ((Get-Culture).TwoLetterISOLanguageName -eq 'es')
if ($env:SVR_LANG) { $es = $env:SVR_LANG -eq 'es' }  # para probar los textos en el otro idioma
function T($spanish, $english) { if ($es) { $spanish } else { $english } }

function Fail($text) {
    Write-Host ''
    Write-Host "SilksongVR: $text" -ForegroundColor Red
    exit 1
}

function Warn($text) {
    Write-Host ''
    Write-Host $text -ForegroundColor Yellow
}

function Find-Game {
    $roots = New-Object System.Collections.ArrayList
    $steams = @()
    try { $steams += (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath } catch { }
    try { $steams += (Get-ItemProperty 'HKLM:\SOFTWARE\WOW6432Node\Valve\Steam' -ErrorAction Stop).InstallPath } catch { }
    foreach ($steam in $steams) {
        if (-not $steam) { continue }
        $steam = $steam -replace '/', '\'
        [void]$roots.Add($steam)
        $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            foreach ($m in [regex]::Matches((Get-Content -LiteralPath $vdf -Raw), '"path"\s+"([^"]+)"')) {
                [void]$roots.Add(($m.Groups[1].Value -replace '\\\\', '\'))
            }
        }
    }
    foreach ($r in $roots) {
        $g = Join-Path $r 'steamapps\common\Hollow Knight Silksong'
        if (Test-Path -LiteralPath (Join-Path $g $exe)) { return $g }
    }
    return $null
}

# Copia el contenido de una carpeta en otra sin crear una subcarpeta de más.
function Copy-Into($from, $to) {
    New-Item -ItemType Directory -Force -Path $to | Out-Null
    Get-ChildItem -LiteralPath $from -Force | Copy-Item -Destination $to -Recurse -Force
}

function Install-Mod($game) {
    $bep = Join-Path $game 'BepInEx'
    $core = Join-Path $bep 'core\BepInEx.dll'
    if (Test-Path -LiteralPath (Join-Path $bep 'core\BepInEx.Core.dll')) {
        Fail (T 'este juego tiene BepInEx 6 y SilksongVR necesita BepInEx 5. Quita BepInEx 6 y vuelve a ejecutar esto.' 'this game has BepInEx 6, and SilksongVR needs BepInEx 5. Remove BepInEx 6 and run this again.')
    }

    if (Test-Path -LiteralPath $core) {
        $v = (Get-Item -LiteralPath $core).VersionInfo.FileVersion
        Write-Host (T "BepInEx $v ya estaba instalado: se deja como está." "BepInEx $v was already installed: it is left as it is.")
        if ($v -notlike '5.*') { Warn (T "Aviso: SilksongVR se ha probado con BepInEx 5.4.23. Con BepInEx $v puede no cargar." "Warning: SilksongVR was tested with BepInEx 5.4.23. With BepInEx $v it may not load.") }
    } else {
        Copy-Into (Join-Path $files 'BepInEx\core') (Join-Path $bep 'core')
        New-Item -ItemType Directory -Force -Path (Join-Path $bep 'plugins') | Out-Null
        New-Item -ItemType Directory -Force -Path (Join-Path $bep 'patchers') | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $game $marker), "SilksongVR instaló BepInEx aquí. Al desinstalar SilksongVR se quita si no queda ningún otro mod.`r`nSilksongVR installed BepInEx here. Uninstalling SilksongVR removes it if no other mod is left.`r`n")
        Write-Host (T 'BepInEx 5 instalado.' 'BepInEx 5 installed.')
    }
    # El cargador de BepInEx (winhttp.dll y su configuración) se pone solo si falta, para no cambiar uno que ya funciona.
    foreach ($n in @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version')) {
        if (-not (Test-Path -LiteralPath (Join-Path $game $n))) { Copy-Item -LiteralPath (Join-Path $files $n) -Destination $game -Force }
    }

    $from = Join-Path $files 'BepInEx\plugins\SilksongVR'
    $plugin = Join-Path $bep 'plugins\SilksongVR'
    Copy-Into $from $plugin

    foreach ($n in @('winhttp.dll', 'doorstop_config.ini', 'BepInEx\core\BepInEx.dll', 'BepInEx\core\BepInEx.Preloader.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $game $n))) { Fail (T "no se copió $n." "$n did not copy.") }
    }
    foreach ($f in Get-ChildItem -LiteralPath $from -File) {
        $to = Join-Path $plugin $f.Name
        if (-not (Test-Path -LiteralPath $to) -or (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash) {
            Fail (T "no se copió $($f.Name)." "$($f.Name) did not copy.")
        }
    }

    # Los archivos de un zip descargado llevan la marca de "vino de Internet", que puede impedir que carguen los DLL.
    Get-ChildItem -LiteralPath $bep -Recurse -File | Unblock-File
    Unblock-File -LiteralPath (Join-Path $game 'winhttp.dll')

    Write-Host ''
    Write-Host (T 'SilksongVR está instalado.' 'SilksongVR is installed.') -ForegroundColor Green
    Write-Host (T 'Arranca SteamVR y después Silksong desde Steam: la VR arranca sola.' 'Start SteamVR, then start Silksong from Steam: VR starts by itself.')
    Write-Host (T 'La primera vez que entres en una partida con el casco se abre un asistente para colocar la pantalla.' 'The first time you enter a game with the headset on, a wizard opens to place the screen.')
    Write-Host (T 'Menú del mod: mantén L3+R3 en el mando, o pulsa Insert.' 'Mod menu: hold L3+R3 on the gamepad, or press Insert.')

    $runtime = $null
    try { $runtime = (Get-ItemProperty 'HKLM:\SOFTWARE\Khronos\OpenXR\1' -ErrorAction Stop).ActiveRuntime } catch { }
    if (-not $runtime) {
        Warn (T 'Aviso: en este PC no hay ningún runtime de OpenXR activo.' 'Warning: no OpenXR runtime is set on this PC.')
        Write-Host (T 'En los ajustes de SteamVR, en OpenXR, elige SteamVR como runtime de OpenXR (o usa el de tu casco). Hasta entonces el juego se ve en plano.' 'In SteamVR settings, under OpenXR, set SteamVR as the OpenXR runtime (or use your headset''s own). Until then the game runs flat.')
    } else {
        Write-Host ((T 'Runtime de OpenXR: ' 'OpenXR runtime: ') + $runtime)
    }

    $others = @(Get-ChildItem -LiteralPath (Join-Path $bep 'plugins') -Recurse -File -Filter 'Sterallax*.dll' -ErrorAction SilentlyContinue)
    if ($others.Count -gt 0) {
        Warn (T "Aviso: también está instalado Sterallax6DOF ($($others[0].Name)). Los dos mods mueven la cámara y no funcionan juntos: quítalo de BepInEx\plugins antes de jugar." "Warning: Sterallax6DOF is also installed ($($others[0].Name)). Both mods move the camera and do not work together: remove it from BepInEx\plugins before playing.")
    }

    $sac = $null
    try { $sac = (Get-MpComputerStatus -ErrorAction Stop).SmartAppControlState } catch { }
    if ($sac -and $sac -ne 'Off') {
        Warn (T "Aviso: el Control inteligente de aplicaciones de Windows está en $sac." "Warning: Windows Smart App Control is $sac on this PC.")
        Write-Host (T 'Puede bloquear los DLL de mods sin firmar, y este mod no está firmado. Si el juego sale sin mods, mira esto primero (ver el LEEME).' 'It can block mod DLLs that are not signed, and this mod is not signed. If the game starts without mods, check this first (see the README).')
    }
}

function Remove-IfThere($path) {
    if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Recurse -Force }
}

function Uninstall-Mod($game, $purge) {
    $bep = Join-Path $game 'BepInEx'
    Remove-IfThere (Join-Path $bep 'plugins\SilksongVR')

    $settings = @()
    $config = Join-Path $bep 'config'
    if (Test-Path -LiteralPath $config) { $settings = @(Get-ChildItem -LiteralPath $config -File -Filter 'silksongvr.*') }
    $debug = Join-Path $game 'SilksongVR_Debug'
    if ($purge) {
        foreach ($f in $settings) { Remove-Item -LiteralPath $f.FullName -Force }
        Remove-IfThere $debug
        if ($settings.Count -gt 0) { Write-Host (T 'Tus ajustes y perfiles de SilksongVR se han borrado.' 'Your SilksongVR settings and profiles were deleted.') }
    } elseif ($settings.Count -gt 0) {
        Write-Host (T "Tus ajustes y perfiles se quedan en $config, por si vuelves a instalarlo." "Your settings and profiles stay in $config, in case you install it again.")
    }

    if (Test-Path -LiteralPath (Join-Path $game $marker)) {
        $left = @()
        foreach ($d in @('plugins', 'patchers')) {
            $p = Join-Path $bep $d
            if (Test-Path -LiteralPath $p) { $left += @(Get-ChildItem -LiteralPath $p -Force) }
        }
        if ($left.Count -eq 0) {
            # Solo lo que pone BepInEx; si queda otra cosa (ajustes guardados de otros mods o los tuyos), la carpeta se queda con ella.
            foreach ($n in @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version')) { Remove-IfThere (Join-Path $game $n) }
            foreach ($n in @('core', 'plugins', 'patchers', 'cache', 'LogOutput.log', 'ErrorLog.log', 'config\BepInEx.cfg')) { Remove-IfThere (Join-Path $bep $n) }
            Remove-IfThere (Join-Path $game $marker)
            if ((Test-Path -LiteralPath $config) -and @(Get-ChildItem -LiteralPath $config -Force).Count -eq 0) { Remove-Item -LiteralPath $config -Force }
            if (@(Get-ChildItem -LiteralPath $bep -Force).Count -eq 0) { Remove-Item -LiteralPath $bep -Force }
            Write-Host (T 'BepInEx, que lo había puesto este instalador, también se ha quitado.' 'BepInEx, which this installer had added, was removed too.')
        } else {
            Warn (T 'Hay otros mods de BepInEx, así que BepInEx se queda.' 'Other BepInEx mods were found, so BepInEx stays.')
        }
    } elseif (Test-Path -LiteralPath (Join-Path $bep 'core\BepInEx.dll')) {
        Write-Host (T 'BepInEx ya estaba antes de SilksongVR, así que se queda.' 'BepInEx was there before SilksongVR, so it stays.')
    }
    Write-Host ''
    Write-Host (T 'SilksongVR está desinstalado. Ningún archivo del juego se había cambiado.' 'SilksongVR is uninstalled. No game file had been changed.') -ForegroundColor Green
}

if (-not (Test-Path -LiteralPath (Join-Path $files 'BepInEx\plugins\SilksongVR\SilksongVR.dll'))) {
    Fail (T 'falta la carpeta files. Descomprime todo el zip antes de ejecutar esto.' 'the files folder is missing. Unzip everything before running this.')
}
if (Get-Process -Name 'Hollow Knight Silksong' -ErrorAction SilentlyContinue) { Fail (T 'cierra Silksong y vuelve a ejecutar esto.' 'close Silksong first, then run this again.') }

if ($given) { $game = $given.Trim('"', ' ') } else { $game = Find-Game }
if (-not $game) {
    Write-Host (T 'No he encontrado Hollow Knight: Silksong en Steam.' 'Could not find Hollow Knight: Silksong in Steam.')
    if ($arg) { Fail (T 'no se encontró la carpeta del juego.' 'game folder not found.') }
    $game = (Read-Host (T 'Pega la carpeta del juego (la que tiene Hollow Knight Silksong.exe)' 'Paste the game folder (the one holding Hollow Knight Silksong.exe)')).Trim('"', ' ')
}
if (-not (Test-Path -LiteralPath (Join-Path $game $exe))) { Fail ((T 'no está Hollow Knight Silksong.exe en ' 'Hollow Knight Silksong.exe is not in ') + $game) }
Write-Host ((T 'Carpeta del juego: ' 'Game folder: ') + $game)

$choice = $arg
if (-not $choice) {
    Write-Host ''
    Write-Host (T '  1  Instalar o actualizar SilksongVR' '  1  Install or update SilksongVR')
    Write-Host (T '  2  Desinstalar SilksongVR (tus ajustes se guardan)' '  2  Uninstall SilksongVR (your settings are kept)')
    Write-Host (T '  3  Desinstalar SilksongVR y borrar tus ajustes' '  3  Uninstall SilksongVR and delete your settings')
    $pick = Read-Host (T 'Escribe 1, 2 o 3 y pulsa Enter' 'Type 1, 2 or 3 and press Enter')
    if ($pick -eq '1') { $choice = 'install' }
    elseif ($pick -eq '2') { $choice = 'uninstall' }
    elseif ($pick -eq '3') { $choice = 'purge' }
    else { Fail (T 'no se ha hecho nada.' 'nothing done.') }
}
if ($choice -eq 'install') { Install-Mod $game }
elseif ($choice -eq 'uninstall') { Uninstall-Mod $game $false }
elseif ($choice -eq 'purge') { Uninstall-Mod $game $true }
else { Fail ((T 'opción desconocida: ' 'unknown choice: ') + $choice) }
exit 0
