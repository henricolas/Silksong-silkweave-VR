@echo off
rem Silkweave VR: instalador / installer. Doble clic abre la ventana / Double click opens the window. Sin ventana / Without it:
rem   "Instalar Silkweave VR.bat" menu [carpeta del juego]        menu de texto / text menu
rem   "Instalar Silkweave VR.bat" install [carpeta del juego]     instala o actualiza / installs or updates
rem   "Instalar Silkweave VR.bat" uninstall [carpeta del juego]   desinstala y guarda tus ajustes / uninstalls, keeps your settings
rem   "Instalar Silkweave VR.bat" purge [carpeta del juego]       desinstala y borra tus ajustes / uninstalls, deletes your settings
rem Solo toca la carpeta del juego: no cambia ningun archivo del juego y al desinstalar quita lo que puso.
rem It only touches the game folder: no game file is changed, and uninstall removes what it added.
setlocal
set "SVR_HERE=%~dp0"
set "SVR_ARG=%~1"
set "SVR_GAME=%~2"
set "SVR_SELF=%~f0"
set "SVR_LOAD=$t = Get-Content -LiteralPath $env:SVR_SELF -Raw -Encoding UTF8; $s = $t.Substring($t.IndexOf('#PS' + 'START') + 8); Invoke-Expression $s"
if not "%SVR_ARG%"=="" goto console
start "" powershell -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -Command "%SVR_LOAD%"
exit /b 0
:console
powershell -NoProfile -ExecutionPolicy Bypass -Command "%SVR_LOAD%"
set "SVR_RESULT=%ERRORLEVEL%"
if /i "%SVR_ARG%"=="menu" pause
exit /b %SVR_RESULT%

#PSSTART
$ErrorActionPreference = 'Stop'
$here = $env:SVR_HERE
$files = Join-Path $here 'files'
$arg = $env:SVR_ARG
$given = $env:SVR_GAME
$version = '{VERSION}'
$exe = 'Hollow Knight Silksong.exe'
$marker = 'BepInEx\silksongvr-instalo-bepinex.txt'
$es = ((Get-UICulture).TwoLetterISOLanguageName -eq 'es') -or ((Get-Culture).TwoLetterISOLanguageName -eq 'es')
if ($env:SVR_LANG) { $es = $env:SVR_LANG -eq 'es' }  # para probar los textos en el otro idioma
function T($spanish, $english) { if ($es) { $spanish } else { $english } }

# Los mensajes van a la consola o, con la ventana abierta, a su recuadro de resultado.
$script:Sink = $null
function Say($text, $kind) {
    if ($script:Sink) { & $script:Sink $text $kind; return }
    switch ($kind) {
        'ok' { Write-Host $text -ForegroundColor Green }
        'warn' { Write-Host $text -ForegroundColor Yellow }
        'err' { Write-Host $text -ForegroundColor Red }
        default { Write-Host $text }
    }
}
function Fail($text) { throw $text }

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

function Get-Runtime {
    $path = $null
    try { $path = (Get-ItemProperty 'HKLM:\SOFTWARE\Khronos\OpenXR\1' -ErrorAction Stop).ActiveRuntime } catch { }
    if (-not $path) { return $null }
    $name = $null
    try { $name = (Get-Content -LiteralPath $path -Raw | ConvertFrom-Json).runtime.name } catch { }
    if ($name) { return $name }
    return [System.IO.Path]::GetFileNameWithoutExtension($path)
}

function Get-SmartAppControl {
    try { return (Get-MpComputerStatus -ErrorAction Stop).SmartAppControlState } catch { return $null }
}

function Get-State($game) {
    $s = @{ Game = $false; Bep = $null; Bep6 = $false; Mod = 'none'; Sterallax = $null; Settings = $false }
    if (-not $game -or -not (Test-Path -LiteralPath (Join-Path $game $exe))) { return $s }
    $s.Game = $true
    $bep = Join-Path $game 'BepInEx'
    $s.Bep6 = Test-Path -LiteralPath (Join-Path $bep 'core\BepInEx.Core.dll')
    $core = Join-Path $bep 'core\BepInEx.dll'
    if (Test-Path -LiteralPath $core) { $s.Bep = (Get-Item -LiteralPath $core).VersionInfo.FileVersion }
    $plugin = Join-Path $bep 'plugins\SilksongVR'
    if (Test-Path -LiteralPath (Join-Path $plugin 'SilksongVR.dll')) {
        $s.Mod = 'same'
        foreach ($f in Get-ChildItem -LiteralPath (Join-Path $files 'BepInEx\plugins\SilksongVR') -File) {
            $to = Join-Path $plugin $f.Name
            if (-not (Test-Path -LiteralPath $to) -or (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash) { $s.Mod = 'other' }
        }
    }
    $plugins = Join-Path $bep 'plugins'
    if (Test-Path -LiteralPath $plugins) {
        $found = @(Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter 'Sterallax*.dll' -ErrorAction SilentlyContinue)
        if ($found.Count -gt 0) { $s.Sterallax = $found[0].Name }
    }
    $config = Join-Path $bep 'config'
    if (Test-Path -LiteralPath $config) { $s.Settings = @(Get-ChildItem -LiteralPath $config -File -Filter 'silksongvr.*').Count -gt 0 }
    return $s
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
        Fail (T 'Este juego tiene BepInEx 6 y Silkweave VR necesita BepInEx 5. Quita BepInEx 6 y vuelve a intentarlo.' 'This game has BepInEx 6, and Silkweave VR needs BepInEx 5. Remove BepInEx 6 and try again.')
    }

    if (Test-Path -LiteralPath $core) {
        $v = (Get-Item -LiteralPath $core).VersionInfo.FileVersion
        Say (T "BepInEx $v ya estaba instalado: se deja como está." "BepInEx $v was already installed: it is left as it is.")
        if ($v -notlike '5.*') { Say (T "Aviso: Silkweave VR se ha probado con BepInEx 5.4.23. Con BepInEx $v puede no cargar." "Warning: Silkweave VR was tested with BepInEx 5.4.23. With BepInEx $v it may not load.") 'warn' }
    } else {
        Copy-Into (Join-Path $files 'BepInEx\core') (Join-Path $bep 'core')
        New-Item -ItemType Directory -Force -Path (Join-Path $bep 'plugins') | Out-Null
        New-Item -ItemType Directory -Force -Path (Join-Path $bep 'patchers') | Out-Null
        [System.IO.File]::WriteAllText((Join-Path $game $marker), "Silkweave VR instaló BepInEx aquí. Al desinstalar Silkweave VR se quita si no queda ningún otro mod.`r`nSilkweave VR installed BepInEx here. Uninstalling Silkweave VR removes it if no other mod is left.`r`n")
        Say (T 'BepInEx 5 instalado.' 'BepInEx 5 installed.')
    }
    # El cargador de BepInEx (winhttp.dll y su configuración) se pone solo si falta, para no cambiar uno que ya funciona.
    foreach ($n in @('winhttp.dll', 'doorstop_config.ini', '.doorstop_version')) {
        if (-not (Test-Path -LiteralPath (Join-Path $game $n))) { Copy-Item -LiteralPath (Join-Path $files $n) -Destination $game -Force }
    }

    $from = Join-Path $files 'BepInEx\plugins\SilksongVR'
    $plugin = Join-Path $bep 'plugins\SilksongVR'
    Copy-Into $from $plugin

    foreach ($n in @('winhttp.dll', 'doorstop_config.ini', 'BepInEx\core\BepInEx.dll', 'BepInEx\core\BepInEx.Preloader.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $game $n))) { Fail (T "No se copió $n." "$n did not copy.") }
    }
    foreach ($f in Get-ChildItem -LiteralPath $from -File) {
        $to = Join-Path $plugin $f.Name
        if (-not (Test-Path -LiteralPath $to) -or (Get-FileHash -LiteralPath $to).Hash -ne (Get-FileHash -LiteralPath $f.FullName).Hash) {
            Fail (T "No se copió $($f.Name)." "$($f.Name) did not copy.")
        }
    }

    # Los archivos de un zip descargado llevan la marca de "vino de Internet", que puede impedir que carguen los DLL.
    Get-ChildItem -LiteralPath $bep -Recurse -File | Unblock-File
    Unblock-File -LiteralPath (Join-Path $game 'winhttp.dll')

    Say ''
    Say (T "Silkweave VR $version está instalado." "Silkweave VR $version is installed.") 'ok'
    Say (T '1. Arranca SteamVR y después Silksong desde Steam: la VR arranca sola.' '1. Start SteamVR, then start Silksong from Steam: VR starts by itself.')
    Say (T '2. La primera vez que entres en una partida con el casco se abre un asistente para colocar la pantalla.' '2. The first time you enter a game with the headset on, a wizard opens to place the screen.')
    Say (T '3. Menú del mod: mantén L3+R3 en el mando, o pulsa Insert.' '3. Mod menu: hold L3+R3 on the gamepad, or press Insert.')
}

# Avisos que la ventana enseña en su lista; en la consola salen después de instalar.
function Write-Checks($game) {
    $runtime = Get-Runtime
    if (-not $runtime) {
        Say ''
        Say (T 'Aviso: en este PC no hay ningún runtime de OpenXR activo.' 'Warning: no OpenXR runtime is set on this PC.') 'warn'
        Say (T 'En los ajustes de SteamVR, en OpenXR, elige SteamVR como runtime de OpenXR (o usa el de tu casco). Hasta entonces el juego se ve en plano.' 'In SteamVR settings, under OpenXR, set SteamVR as the OpenXR runtime (or use your headset''s own). Until then the game runs flat.')
    } else {
        Say ((T 'Runtime de OpenXR: ' 'OpenXR runtime: ') + $runtime)
    }
    $s = Get-State $game
    if ($s.Sterallax) {
        Say ''
        Say (T "Aviso: también está instalado Sterallax6DOF ($($s.Sterallax)). Los dos mods mueven la cámara y no funcionan juntos: quítalo de BepInEx\plugins antes de jugar." "Warning: Sterallax6DOF is also installed ($($s.Sterallax)). Both mods move the camera and do not work together: remove it from BepInEx\plugins before playing.") 'warn'
    }
    $sac = Get-SmartAppControl
    if ($sac -and $sac -ne 'Off') {
        Say ''
        Say (T "Aviso: el Control inteligente de aplicaciones de Windows está en $sac." "Warning: Windows Smart App Control is $sac on this PC.") 'warn'
        Say (T 'Puede bloquear los DLL de mods sin firmar, y este mod no está firmado. Si el juego sale sin mods, mira esto primero (ver el LEEME).' 'It can block mod DLLs that are not signed, and this mod is not signed. If the game starts without mods, check this first (see the README).')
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
        if ($settings.Count -gt 0) { Say (T 'Tus ajustes y perfiles de Silkweave VR se han borrado.' 'Your Silkweave VR settings and profiles were deleted.') }
    } elseif ($settings.Count -gt 0) {
        Say (T "Tus ajustes y perfiles se quedan en $config, por si vuelves a instalarlo." "Your settings and profiles stay in $config, in case you install it again.")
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
            Say (T 'BepInEx, que lo había puesto este instalador, también se ha quitado.' 'BepInEx, which this installer had added, was removed too.')
        } else {
            Say (T 'Hay otros mods de BepInEx, así que BepInEx se queda.' 'Other BepInEx mods were found, so BepInEx stays.') 'warn'
        }
    } elseif (Test-Path -LiteralPath (Join-Path $bep 'core\BepInEx.dll')) {
        Say (T 'BepInEx ya estaba antes de Silkweave VR, así que se queda.' 'BepInEx was there before Silkweave VR, so it stays.')
    }
    Say ''
    Say (T 'Silkweave VR está desinstalado. Ningún archivo del juego se había cambiado.' 'Silkweave VR is uninstalled. No game file had been changed.') 'ok'
}

# ---------------------------------------------------------------- ventana

$xaml = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Silkweave VR" Width="660" SizeToContent="Height" WindowStartupLocation="CenterScreen"
        WindowStyle="None" AllowsTransparency="True" Background="Transparent" ResizeMode="NoResize"
        FontFamily="Segoe UI" FontSize="14" Foreground="#EFE7DC" UseLayoutRounding="True" SnapsToDevicePixels="True">
  <Window.Resources>
    <Style x:Key="Btn" TargetType="Button">
      <Setter Property="Foreground" Value="#EFE7DC"/>
      <Setter Property="Background" Value="#00000000"/>
      <Setter Property="BorderBrush" Value="#5A463C"/>
      <Setter Property="Padding" Value="20,9"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Grid x:Name="root">
              <Border Background="{TemplateBinding Background}" BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="1" CornerRadius="7"/>
              <Border x:Name="light" Background="#FFFFFF" Opacity="0" CornerRadius="7"/>
              <ContentPresenter Margin="{TemplateBinding Padding}" HorizontalAlignment="Center" VerticalAlignment="Center"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="light" Property="Opacity" Value="0.07"/></Trigger>
              <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="light" Property="Opacity" Value="0.07"/></Trigger>
              <Trigger Property="IsPressed" Value="True"><Setter TargetName="light" Property="Opacity" Value="0.14"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter TargetName="root" Property="Opacity" Value="0.35"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style x:Key="Primary" TargetType="Button" BasedOn="{StaticResource Btn}">
      <Setter Property="Background">
        <Setter.Value>
          <LinearGradientBrush StartPoint="0,0" EndPoint="0,1">
            <GradientStop Color="#C93A44" Offset="0"/>
            <GradientStop Color="#A92B35" Offset="1"/>
          </LinearGradientBrush>
        </Setter.Value>
      </Setter>
      <Setter Property="BorderBrush" Value="#D9505A"/>
      <Setter Property="FontWeight" Value="SemiBold"/>
      <Setter Property="Padding" Value="26,9"/>
    </Style>
    <Style x:Key="Close" TargetType="Button">
      <Setter Property="Foreground" Value="#8F8378"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="Button">
            <Border x:Name="b" Background="#00000000" CornerRadius="0,11,0,0" Width="46" Height="36">
              <TextBlock Text="&#x2715;" FontSize="13" HorizontalAlignment="Center" VerticalAlignment="Center" Foreground="{TemplateBinding Foreground}"/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="b" Property="Background" Value="#B8303A"/><Setter Property="Foreground" Value="#FFFFFF"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
    <Style TargetType="CheckBox">
      <Setter Property="Foreground" Value="#C9BFB3"/>
      <Setter Property="Cursor" Value="Hand"/>
      <Setter Property="FocusVisualStyle" Value="{x:Null}"/>
      <Setter Property="Template">
        <Setter.Value>
          <ControlTemplate TargetType="CheckBox">
            <Grid Background="#00000000">
              <Grid.ColumnDefinitions><ColumnDefinition Width="Auto"/><ColumnDefinition Width="*"/></Grid.ColumnDefinitions>
              <Border x:Name="box" Width="18" Height="18" CornerRadius="4" BorderThickness="1" BorderBrush="#6A5548" Background="#120D0B" VerticalAlignment="Top" Margin="0,1,0,0">
                <Path x:Name="tick" Data="M3.5,9 L7.5,13 L14.5,5" Stroke="#FFFFFF" StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round" StrokeLineJoin="Round" Visibility="Collapsed"/>
              </Border>
              <ContentPresenter Grid.Column="1" Margin="10,0,0,0" VerticalAlignment="Center"/>
            </Grid>
            <ControlTemplate.Triggers>
              <Trigger Property="IsChecked" Value="True"><Setter TargetName="tick" Property="Visibility" Value="Visible"/><Setter TargetName="box" Property="Background" Value="#B8303A"/><Setter TargetName="box" Property="BorderBrush" Value="#D9505A"/></Trigger>
              <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="box" Property="BorderBrush" Value="#A88B7A"/></Trigger>
              <Trigger Property="IsEnabled" Value="False"><Setter Property="Opacity" Value="0.35"/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate>
        </Setter.Value>
      </Setter>
    </Style>
  </Window.Resources>

  <Border Margin="14" CornerRadius="12" BorderBrush="#3D2C25" BorderThickness="1">
    <Border.Background>
      <LinearGradientBrush StartPoint="0,0" EndPoint="0.4,1">
        <GradientStop Color="#261B17" Offset="0"/>
        <GradientStop Color="#140F0D" Offset="1"/>
      </LinearGradientBrush>
    </Border.Background>
    <Border.Effect><DropShadowEffect BlurRadius="16" ShadowDepth="2" Opacity="0.55" Color="#000000"/></Border.Effect>
    <Grid ClipToBounds="True">
      <Ellipse Width="420" Height="260" HorizontalAlignment="Right" VerticalAlignment="Top" Margin="0,-90,-150,0" IsHitTestVisible="False">
        <Ellipse.Fill>
          <RadialGradientBrush>
            <GradientStop Color="#33B8303A" Offset="0"/>
            <GradientStop Color="#00B8303A" Offset="1"/>
          </RadialGradientBrush>
        </Ellipse.Fill>
      </Ellipse>
      <StackPanel>
        <Grid Height="36">
          <TextBlock x:Name="WinTitle" Margin="22,0,0,0" VerticalAlignment="Center" FontSize="12" Foreground="#7F7368"/>
          <Button x:Name="CloseBtn" Style="{StaticResource Close}" HorizontalAlignment="Right" VerticalAlignment="Top"/>
        </Grid>

        <StackPanel Margin="34,2,34,0">
          <StackPanel Orientation="Horizontal">
            <TextBlock Text="Silkweave VR" FontFamily="Georgia" FontSize="40" Foreground="#F3ECE2"/>
            <Border x:Name="VersionTag" Margin="14,0,0,7" VerticalAlignment="Bottom" CornerRadius="9" Padding="9,2" Background="#2E211C" BorderBrush="#4A372E" BorderThickness="1">
              <TextBlock x:Name="VersionText" FontSize="12" Foreground="#C9BFB3"/>
            </Border>
          </StackPanel>
          <Canvas Height="16" Margin="2,0,0,0">
            <Path Data="M0,8 C50,2 95,15 150,8 S215,1 238,6" Stroke="#C93A44" StrokeThickness="2" StrokeStartLineCap="Round" StrokeEndLineCap="Round"/>
            <Ellipse Canvas.Left="235" Canvas.Top="3" Width="6" Height="6" Fill="#EFE7DC"/>
          </Canvas>
          <TextBlock x:Name="Subtitle" Margin="0,6,0,0" Foreground="#A3978A" TextWrapping="Wrap"/>
        </StackPanel>

        <TextBlock x:Name="FolderLabel" Margin="34,24,34,7" FontSize="11" FontWeight="SemiBold" Foreground="#8F8378"/>
        <Grid Margin="34,0">
          <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
          <Border Background="#110C0A" BorderBrush="#382A23" BorderThickness="1" CornerRadius="7" Padding="12,9">
            <TextBlock x:Name="FolderText" TextTrimming="CharacterEllipsis" Foreground="#D8CFC4"/>
          </Border>
          <Button x:Name="BrowseBtn" Grid.Column="1" Margin="10,0,0,0" Style="{StaticResource Btn}"/>
        </Grid>

        <Border Margin="34,16,34,0" Background="#1A1310" BorderBrush="#33261F" BorderThickness="1" CornerRadius="9" Padding="18,12">
          <StackPanel x:Name="StatusPanel"/>
        </Border>

        <Border x:Name="LogBox" Visibility="Collapsed" Margin="34,12,34,0" Background="#110C0A" BorderBrush="#33261F" BorderThickness="1" CornerRadius="9" Padding="18,12">
          <StackPanel x:Name="LogPanel"/>
        </Border>

        <Grid Margin="34,20,34,0">
          <Grid.ColumnDefinitions><ColumnDefinition Width="*"/><ColumnDefinition Width="Auto"/></Grid.ColumnDefinitions>
          <CheckBox x:Name="PurgeBox" VerticalAlignment="Center" Margin="0,0,16,0">
            <TextBlock x:Name="PurgeText" TextWrapping="Wrap" FontSize="13"/>
          </CheckBox>
          <StackPanel Grid.Column="1" Orientation="Horizontal">
            <Button x:Name="UninstallBtn" Style="{StaticResource Btn}"/>
            <Button x:Name="InstallBtn" Style="{StaticResource Primary}" Margin="10,0,0,0"/>
          </StackPanel>
        </Grid>

        <TextBlock x:Name="Footer" Margin="34,22,34,18" FontSize="11" Foreground="#6E6359" TextWrapping="Wrap"/>
      </StackPanel>
    </Grid>
  </Border>
</Window>
'@

function New-Brush($hex) { [Windows.Media.BrushConverter]::new().ConvertFromString($hex) }

$script:colors = @{ ok = '#7CC47F'; info = '#8E9DAD'; warn = '#E2A84B'; err = '#E5535C'; plain = '#D8CFC4' }

function Add-Line($panel, $text, $kind, $dot) {
    $row = New-Object Windows.Controls.DockPanel
    $row.Margin = '0,4,0,4'
    if ($dot) {
        $e = New-Object Windows.Shapes.Ellipse
        $e.Width = 8; $e.Height = 8; $e.Margin = '0,6,12,0'; $e.VerticalAlignment = 'Top'
        $e.Fill = New-Brush $script:colors[$kind]
        [Windows.Controls.DockPanel]::SetDock($e, 'Left')
        [void]$row.Children.Add($e)
    }
    $tb = New-Object Windows.Controls.TextBlock
    $tb.Text = $text; $tb.TextWrapping = 'Wrap'
    if ($dot) { $tb.Foreground = New-Brush $script:colors.plain }
    elseif ($kind) { $tb.Foreground = New-Brush $script:colors[$kind] } else { $tb.Foreground = New-Brush $script:colors.plain }
    if (-not $dot -and $kind -eq 'ok') { $tb.FontWeight = 'SemiBold'; $tb.FontSize = 15 }
    [void]$row.Children.Add($tb)
    [void]$panel.Children.Add($row)
}

function Update-Status {
    $ui = $script:ui
    $p = $ui.StatusPanel
    $p.Children.Clear()
    $s = Get-State $script:game
    $ui.FolderText.Text = if ($script:game) { $script:game } else { T '(sin elegir)' '(not chosen)' }
    $ui.PurgeBox.IsEnabled = $s.Game
    if (-not $s.Game) {
        Add-Line $p (T 'No encuentro Hollow Knight: Silksong. Pulsa «Cambiar» y elige Hollow Knight Silksong.exe en la carpeta del juego.' 'Hollow Knight: Silksong was not found. Press "Change" and choose Hollow Knight Silksong.exe in the game folder.') 'err' $true
        $ui.InstallBtn.Content = T 'Instalar' 'Install'
        $ui.InstallBtn.IsEnabled = $false; $ui.UninstallBtn.IsEnabled = $false
        return
    }
    Add-Line $p (T 'Hollow Knight: Silksong encontrado' 'Hollow Knight: Silksong found') 'ok' $true
    if ($s.Bep6) { Add-Line $p (T 'Hay BepInEx 6 y Silkweave VR necesita BepInEx 5. Quita BepInEx 6 para instalar.' 'BepInEx 6 is installed, and Silkweave VR needs BepInEx 5. Remove BepInEx 6 to install.') 'err' $true }
    elseif ($s.Bep) { Add-Line $p (T "BepInEx $($s.Bep) ya está instalado: se deja como está" "BepInEx $($s.Bep) is already installed: it is left as it is") 'ok' $true }
    else { Add-Line $p (T 'BepInEx 5 se instalará junto con el mod' 'BepInEx 5 will be installed along with the mod') 'info' $true }
    switch ($s.Mod) {
        'same' { Add-Line $p (T "Silkweave VR $version ya está instalado" "Silkweave VR $version is already installed") 'ok' $true }
        'other' { Add-Line $p (T "Hay otra versión de Silkweave VR: se cambiará por la $version" "Another Silkweave VR version is installed: it will be replaced by $version") 'info' $true }
        default { Add-Line $p (T "Silkweave VR $version todavía no está instalado" "Silkweave VR $version is not installed yet") 'info' $true }
    }
    $runtime = Get-Runtime
    if ($runtime) { Add-Line $p ((T 'Runtime de OpenXR: ' 'OpenXR runtime: ') + $runtime) 'ok' $true }
    else { Add-Line $p (T 'No hay ningún runtime de OpenXR activo: en SteamVR, Ajustes, OpenXR, elige SteamVR. Sin él, el juego se ve en plano.' 'No OpenXR runtime is set: in SteamVR, Settings, OpenXR, choose SteamVR. Without one, the game runs flat.') 'warn' $true }
    if ($s.Sterallax) { Add-Line $p (T "Sterallax6DOF también está instalado ($($s.Sterallax)): los dos mods mueven la cámara y no funcionan juntos. Quítalo de BepInEx\plugins." "Sterallax6DOF is also installed ($($s.Sterallax)): both mods move the camera and do not work together. Remove it from BepInEx\plugins.") 'warn' $true }
    if ($script:sac -and $script:sac -ne 'Off') { Add-Line $p (T "El Control inteligente de aplicaciones de Windows está activado ($($script:sac)) y puede bloquear los DLL sin firmar del mod." "Windows Smart App Control is on ($($script:sac)) and can block the mod's unsigned DLLs.") 'warn' $true }

    $ui.InstallBtn.Content = switch ($s.Mod) { 'same' { T 'Reinstalar' 'Reinstall' } 'other' { T 'Actualizar' 'Update' } default { T 'Instalar' 'Install' } }
    $ui.InstallBtn.IsEnabled = -not $s.Bep6
    $ui.UninstallBtn.IsEnabled = ($s.Mod -ne 'none') -or $s.Settings
}

function Invoke-Action($what) {
    $ui = $script:ui
    $ui.LogPanel.Children.Clear()
    $ui.LogBox.Visibility = 'Visible'
    $script:win.Cursor = [Windows.Input.Cursors]::Wait
    try {
        if (Get-Process -Name 'Hollow Knight Silksong' -ErrorAction SilentlyContinue) { Fail (T 'Silksong está abierto: ciérralo y vuelve a intentarlo.' 'Silksong is running: close it and try again.') }
        if ($what -eq 'install') { Install-Mod $script:game } else { Uninstall-Mod $script:game ([bool]$ui.PurgeBox.IsChecked) }
    } catch {
        Say $_.Exception.Message 'err'
    } finally {
        $script:win.Cursor = $null
        Update-Status
    }
}

function New-Icon {
    $dv = New-Object Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    $dc.DrawRoundedRectangle((New-Brush '#22181A'), $null, (New-Object Windows.Rect 0, 0, 64, 64), 14, 14)
    $pen = New-Object Windows.Media.Pen (New-Brush '#C93A44'), 5
    $pen.StartLineCap = 'Round'; $pen.EndLineCap = 'Round'
    $dc.DrawGeometry($null, $pen, [Windows.Media.Geometry]::Parse('M12,46 C22,8 40,58 50,18'))
    $dc.DrawEllipse((New-Brush '#EFE7DC'), $null, (New-Object Windows.Point 50, 18), 5.5, 5.5)
    $dc.Close()
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap 64, 64, 96, 96, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($dv)
    return $bmp
}

# Para revisar el diseño sin pantalla: guarda la ventana en un PNG y la cierra.
function Save-Snapshot($path) {
    $root = $script:win.Content
    $script:win.UpdateLayout()
    $w = [int][Math]::Ceiling($root.ActualWidth + 28); $h = [int][Math]::Ceiling($root.ActualHeight + 28)
    $bmp = New-Object Windows.Media.Imaging.RenderTargetBitmap ([int]($w * 1.5)), ([int]($h * 1.5)), 144, 144, ([Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($script:win)
    $enc = New-Object Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $fs = [System.IO.File]::Create($path)
    try { $enc.Save($fs) } finally { $fs.Close() }
}

function Show-Window {
    Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
    $script:win = [Windows.Markup.XamlReader]::Parse($xaml)
    $script:ui = @{}
    foreach ($n in 'WinTitle', 'CloseBtn', 'VersionText', 'Subtitle', 'FolderLabel', 'FolderText', 'BrowseBtn', 'StatusPanel', 'LogBox', 'LogPanel', 'PurgeBox', 'PurgeText', 'UninstallBtn', 'InstallBtn', 'Footer') {
        $script:ui[$n] = $script:win.FindName($n)
    }
    $ui = $script:ui
    $script:win.Icon = New-Icon
    $script:win.Title = T 'Instalar Silkweave VR' 'Install Silkweave VR'
    $ui.WinTitle.Text = T 'Instalador' 'Installer'
    $ui.VersionText.Text = $version
    $ui.Subtitle.Text = T 'Realidad virtual para Hollow Knight: Silksong. Estéreo real y head tracking: el juego flota delante de ti con profundidad.' 'Virtual reality for Hollow Knight: Silksong. Real stereo and head tracking: the game floats in front of you with depth.'
    $ui.FolderLabel.Text = T 'CARPETA DEL JUEGO' 'GAME FOLDER'
    $ui.BrowseBtn.Content = T 'Cambiar…' 'Change…'
    $ui.PurgeText.Text = T 'Al desinstalar, borrar también mis ajustes' 'When uninstalling, also delete my settings'
    $ui.UninstallBtn.Content = T 'Desinstalar' 'Uninstall'
    $ui.Footer.Text = T 'Mod no oficial de aficionados, no hecho ni aprobado por Team Cherry. Solo añade archivos a la carpeta del juego, y al desinstalar quita los suyos.' 'Unofficial fan mod, not made or approved by Team Cherry. It only adds files to the game folder, and uninstalling removes them.'

    $script:Sink = { param($text, $kind) if ($text) { Add-Line $script:ui.LogPanel $text $kind $false } }

    $script:win.Add_MouseLeftButtonDown({ try { $script:win.DragMove() } catch { } })
    $script:win.Add_KeyDown({ param($sender, $e) if ($e.Key -eq 'Escape') { $script:win.Close() } })
    $ui.CloseBtn.Add_Click({ $script:win.Close() })
    $ui.InstallBtn.Add_Click({ Invoke-Action 'install' })
    $ui.UninstallBtn.Add_Click({ Invoke-Action 'uninstall' })
    $ui.BrowseBtn.Add_Click({
        $d = New-Object Microsoft.Win32.OpenFileDialog
        $d.Title = T 'Elige Hollow Knight Silksong.exe' 'Choose Hollow Knight Silksong.exe'
        $d.Filter = 'Hollow Knight Silksong.exe|Hollow Knight Silksong.exe'
        if ($script:game -and (Test-Path -LiteralPath $script:game)) { $d.InitialDirectory = $script:game }
        if ($d.ShowDialog($script:win)) {
            $script:game = Split-Path -Parent $d.FileName
            $script:ui.LogPanel.Children.Clear(); $script:ui.LogBox.Visibility = 'Collapsed'
            Update-Status
        }
    })
    # El Control inteligente de aplicaciones tarda en contestar: se mira con la ventana ya a la vista.
    $script:win.Add_ContentRendered({
        $script:sac = Get-SmartAppControl
        Update-Status
        if ($env:SVR_SNAPSHOT) {
            if ($env:SVR_CLICK) { Invoke-Action $env:SVR_CLICK }
            Save-Snapshot $env:SVR_SNAPSHOT
            $script:win.Close()
        }
    })
    if ($env:SVR_SNAPSHOT) { $script:win.WindowStartupLocation = 'Manual'; $script:win.Left = -4000; $script:win.Top = 0; $script:win.ShowActivated = $false }
    Update-Status
    [void]$script:win.ShowDialog()
}

# ---------------------------------------------------------------- arranque

$haveFiles = Test-Path -LiteralPath (Join-Path $files 'BepInEx\plugins\SilksongVR\SilksongVR.dll')

if (-not $arg) {
    try {
        if (-not $haveFiles) {
            Add-Type -AssemblyName PresentationFramework
            [void][Windows.MessageBox]::Show((T 'Falta la carpeta files. Descomprime todo el zip antes de abrir el instalador.' 'The files folder is missing. Unzip everything before opening the installer.'), 'Silkweave VR')
            exit 1
        }
        if ($given) { $script:game = $given.Trim('"', ' ') } else { $script:game = Find-Game }
        Show-Window
        exit 0
    } catch {
        # Sin ventana (falta WPF o algo falló al abrirla): el menú de texto de siempre, en una consola.
        $env:SVR_GUIERR = $_.Exception.Message
        Start-Process -FilePath cmd.exe -ArgumentList ('/c ""' + $env:SVR_SELF + '" menu"')
        exit 1
    }
}

try {
    if ($env:SVR_GUIERR) { Say ((T 'La ventana del instalador no se pudo abrir: ' 'The installer window could not open: ') + $env:SVR_GUIERR) 'warn'; Say '' }
    if (-not $haveFiles) { Fail (T 'Falta la carpeta files. Descomprime todo el zip antes de ejecutar esto.' 'The files folder is missing. Unzip everything before running this.') }
    if (Get-Process -Name 'Hollow Knight Silksong' -ErrorAction SilentlyContinue) { Fail (T 'Cierra Silksong y vuelve a ejecutar esto.' 'Close Silksong first, then run this again.') }
    $interactive = $arg -eq 'menu'

    if ($given) { $game = $given.Trim('"', ' ') } else { $game = Find-Game }
    if (-not $game) {
        Say (T 'No he encontrado Hollow Knight: Silksong en Steam.' 'Could not find Hollow Knight: Silksong in Steam.')
        if (-not $interactive) { Fail (T 'No se encontró la carpeta del juego.' 'Game folder not found.') }
        $game = (Read-Host (T 'Pega la carpeta del juego (la que tiene Hollow Knight Silksong.exe)' 'Paste the game folder (the one holding Hollow Knight Silksong.exe)')).Trim('"', ' ')
    }
    if (-not (Test-Path -LiteralPath (Join-Path $game $exe))) { Fail ((T 'No está Hollow Knight Silksong.exe en ' 'Hollow Knight Silksong.exe is not in ') + $game) }
    Say ((T 'Carpeta del juego: ' 'Game folder: ') + $game)

    $choice = $arg
    if ($interactive) {
        Say ''
        Say (T '  1  Instalar o actualizar Silkweave VR' '  1  Install or update Silkweave VR')
        Say (T '  2  Desinstalar Silkweave VR (tus ajustes se guardan)' '  2  Uninstall Silkweave VR (your settings are kept)')
        Say (T '  3  Desinstalar Silkweave VR y borrar tus ajustes' '  3  Uninstall Silkweave VR and delete your settings')
        $pick = Read-Host (T 'Escribe 1, 2 o 3 y pulsa Enter' 'Type 1, 2 or 3 and press Enter')
        if ($pick -eq '1') { $choice = 'install' }
        elseif ($pick -eq '2') { $choice = 'uninstall' }
        elseif ($pick -eq '3') { $choice = 'purge' }
        else { Fail (T 'No se ha hecho nada.' 'Nothing done.') }
    }
    if ($choice -eq 'install') { Install-Mod $game; Write-Checks $game }
    elseif ($choice -eq 'uninstall') { Uninstall-Mod $game $false }
    elseif ($choice -eq 'purge') { Uninstall-Mod $game $true }
    else { Fail ((T 'Opción desconocida: ' 'Unknown choice: ') + $choice) }
} catch {
    Write-Host ''
    Write-Host ('Silkweave VR: ' + $_.Exception.Message) -ForegroundColor Red
    exit 1
}
exit 0
