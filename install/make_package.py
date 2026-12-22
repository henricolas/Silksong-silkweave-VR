"""Monta el paquete de Silkweave VR en build/package a partir de lo compilado. Se ejecuta con Python 3:

    python install/make_package.py [carpeta del juego]

- Compila el plugin de C# en Release (sin copiarlo al juego).
- El DLL nativo y openxr_loader.dll salen de build/ (el nativo se compila aparte con CMake, ver README).
- BepInEx 5 se toma de la carpeta del juego: solo el cargador (winhttp.dll y su configuración) y BepInEx/core,
  nunca la configuración, los registros ni otros mods.
- Sin carpeta, busca el juego en Steam.

El zip queda en local. Publicarlo es aparte.
"""
import glob
import hashlib
import os
import re
import shutil
import subprocess
import sys
import tarfile
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, ".."))
BUILD = os.path.join(ROOT, "build")
GAME_EXE = "Hollow Knight Silksong.exe"
PLUGIN_FILES = ("SilksongVR.dll", "SilksongVRNative.dll", "openxr_loader.dll")
LOADER_FILES = ("winhttp.dll", "doorstop_config.ini", ".doorstop_version")
TEXTS = ("Instalar Silkweave VR.bat", "LEEME.txt", "README.txt", "THIRD-PARTY-NOTICES.txt")
# El zip de Windows no lleva scripts de Linux: van en el paquete de Linux (make_linux_package).
SCRIPTS = ()
# Paquete de Linux (.tar.gz, guarda el permiso de ejecución): el instalador, sus textos y la misma carpeta files.
LINUX_SCRIPT = "instalar-linux.sh"
# La ventana del instalador de Linux (install/linux-ui): un ejecutable para x86_64 con .NET dentro.
LINUX_WINDOW = "silkweave-vr-installer"
LINUX_TEXTS = ("LEEME-LINUX.txt", "README-LINUX.txt", "THIRD-PARTY-NOTICES.txt")
# Nada de esto puede ir en el paquete: archivos del juego, otros mods, ajustes, registros ni capturas.
FORBIDDEN = re.compile(r"(?i)(Assembly-CSharp|UnityEngine|_Data[/\\]|unityexplorer|sterallax|SilksongVR_Debug|"
                       r"\.cfg$|\.log$|silksongvr\.perfil|[/\\]cache[/\\]|\.pdb$|Hollow Knight Silksong\.exe)")


def fail(text):
    print("make_package: " + text, file=sys.stderr)
    sys.exit(1)


def find_game():
    roots = []
    try:
        import winreg
        for hive, key, value in ((winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam", "SteamPath"),
                                 (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath")):
            try:
                with winreg.OpenKey(hive, key) as k:
                    roots.append(winreg.QueryValueEx(k, value)[0].replace("/", "\\"))
            except OSError:
                pass
    except ImportError:
        pass
    for steam in list(roots):
        vdf = os.path.join(steam, "steamapps", "libraryfolders.vdf")
        if os.path.isfile(vdf):
            with open(vdf, encoding="utf-8", errors="replace") as f:
                roots += [m.replace("\\\\", "\\") for m in re.findall(r'"path"\s+"([^"]+)"', f.read())]
    for r in roots:
        g = os.path.join(r, "steamapps", "common", "Hollow Knight Silksong")
        if os.path.isfile(os.path.join(g, GAME_EXE)):
            return g
    return None


def md5(path):
    with open(path, "rb") as f:
        return hashlib.md5(f.read()).hexdigest()


def file_version(path):
    quoted = "'" + path.replace("'", "''") + "'"
    out = subprocess.run(["powershell", "-NoProfile", "-Command", "(Get-Item -LiteralPath " + quoted + ").VersionInfo.FileVersion"],
                         capture_output=True, text=True)
    return out.stdout.strip()


def copy_text(src, dst, version, bep_version, eol=b"\r\n"):
    with open(src, "rb") as f:
        text = f.read().replace(b"\r\n", b"\n")
    text = text.replace(b"{VERSION}", version.encode("ascii")).replace(b"{BEPINEX}", bep_version.encode("ascii"))
    with open(dst, "wb") as f:
        f.write(text.replace(b"\n", eol))  # finales de línea de Windows (o de Linux para los .sh), haga lo que haga git


def main():
    game = sys.argv[1] if len(sys.argv) > 1 else find_game()
    if not game or not os.path.isfile(os.path.join(game, GAME_EXE)):
        fail("no encuentro el juego. Pásale la carpeta del juego como argumento.")

    with open(os.path.join(ROOT, "src", "Plugin.cs"), encoding="utf-8") as f:
        m = re.search(r'const string Version = "([0-9.]+)"', f.read())
    if not m:
        fail("no encuentro la versión en src/Plugin.cs.")
    version = m.group(1)

    print("Compilando el plugin (Release)...")
    r = subprocess.run(["dotnet", "build", os.path.join(ROOT, "SilksongVR.csproj"), "-c", "Release", "-p:Deploy=false",
                        "-p:SilksongDir=" + game, "-nologo", "-v:q"], cwd=ROOT)
    if r.returncode != 0:
        fail("la compilación falló.")

    for name in PLUGIN_FILES:
        if not os.path.isfile(os.path.join(BUILD, name)):
            fail("falta build/" + name + ". Compila el nativo con CMake (ver README).")
    native_src = os.path.join(ROOT, "native", "SilksongVRNative.cpp")
    if os.path.getmtime(os.path.join(BUILD, "SilksongVRNative.dll")) < os.path.getmtime(native_src):
        fail("build/SilksongVRNative.dll es más antiguo que native/SilksongVRNative.cpp. Vuelve a compilar el nativo con CMake.")
    loader_ref = os.path.join(ROOT, "external", "openxr_loader_1.1.65", "x64", "bin", "openxr_loader.dll")
    if os.path.isfile(loader_ref) and md5(loader_ref) != md5(os.path.join(BUILD, "openxr_loader.dll")):
        fail("build/openxr_loader.dll no es el loader 1.1.65 de external/.")

    core = os.path.join(game, "BepInEx", "core")
    bep_version = file_version(os.path.join(core, "BepInEx.dll"))
    if not bep_version.startswith("5."):
        fail("el BepInEx del juego no es el 5 (" + (bep_version or "no encontrado") + ").")
    for name in LOADER_FILES:
        if not os.path.isfile(os.path.join(game, name)):
            fail("falta " + name + " en la carpeta del juego.")
    with open(os.path.join(game, "doorstop_config.ini"), encoding="utf-8", errors="replace") as f:
        ini = f.read()
    if not re.search(r"(?m)^enabled\s*=\s*true", ini) or "BepInEx\\core\\BepInEx.Preloader.dll" not in ini:
        fail("doorstop_config.ini del juego no es el de BepInEx sin cambios.")

    pkg = os.path.join(BUILD, "package", "SilkweaveVR")
    if os.path.isdir(pkg):
        shutil.rmtree(pkg)
    files = os.path.join(pkg, "files")
    os.makedirs(files)
    for name in LOADER_FILES:
        shutil.copy2(os.path.join(game, name), files)
    shutil.copytree(core, os.path.join(files, "BepInEx", "core"))
    plugin = os.path.join(files, "BepInEx", "plugins", "SilksongVR")
    os.makedirs(plugin)
    for name in PLUGIN_FILES:
        shutil.copy2(os.path.join(BUILD, name), plugin)

    for name in TEXTS:
        copy_text(os.path.join(HERE, name), os.path.join(pkg, name), version, bep_version)
    for name in SCRIPTS:
        copy_text(os.path.join(HERE, name), os.path.join(pkg, name), version, bep_version, eol=b"\n")
    shutil.copytree(os.path.join(HERE, "licences"), os.path.join(pkg, "licences"))

    zip_path = os.path.join(BUILD, "package", "SilkweaveVR-" + version + ".zip")
    entries = []
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        for root, _, names in os.walk(pkg):
            for n in sorted(names):
                full = os.path.join(root, n)
                arc = os.path.join("SilkweaveVR", os.path.relpath(full, pkg)).replace("\\", "/")
                if n in SCRIPTS:
                    info = zipfile.ZipInfo.from_file(full, arc)
                    info.external_attr = (0o100755 << 16)  # ejecutable al descomprimir en Linux
                    info.compress_type = zipfile.ZIP_DEFLATED
                    with open(full, "rb") as f:
                        z.writestr(info, f.read())
                else:
                    z.write(full, arc)
                entries.append((arc, os.path.getsize(full)))

    bad = [a for a, _ in entries if FORBIDDEN.search(a)]
    if bad:
        os.remove(zip_path)
        fail("el paquete llevaba archivos que no deben ir: " + ", ".join(bad))

    print()
    for arc, size in entries:
        print("  {:>9,}  {}".format(size, arc))
    print()
    print("BepInEx {} del juego, Silkweave VR {}.".format(bep_version, version))
    for name in PLUGIN_FILES:
        print("  {}  {}".format(md5(os.path.join(plugin, name)), name))
    print(zip_path, os.path.getsize(zip_path) // 1024, "KB")
    make_manual_zip(version, bep_version, plugin)
    make_linux_package(version, bep_version, files)


def build_linux_window(pkg):
    print("Compilando la ventana del instalador de Linux...")
    out = os.path.join(BUILD, "linux-ui")
    if os.path.isdir(out):
        shutil.rmtree(out)
    ui = os.path.join(HERE, "linux-ui")
    r = subprocess.run(["dotnet", "publish", os.path.join(ui, "SilkweaveInstaller.csproj"), "-c", "Release", "-r", "linux-x64",
                        "-o", out, "-nologo", "-v:q"], cwd=ui)
    if r.returncode != 0 or os.listdir(out) != [LINUX_WINDOW]:
        fail("la ventana del instalador de Linux no se compiló en un solo archivo.")
    shutil.copy2(os.path.join(out, LINUX_WINDOW), pkg)
    # Licencias de lo que lleva dentro: las nuestras de linux-ui/licences y las que traen los paquetes de NuGet.
    lic = os.path.join(pkg, "licences", "linux-installer")
    shutil.copytree(os.path.join(ui, "licences"), lic)
    nuget = os.environ.get("NUGET_PACKAGES") or os.path.join(os.path.expanduser("~"), ".nuget", "packages")
    for package, label in (("microsoft.netcore.app.runtime.linux-x64", "dotnet"), ("skiasharp", "SkiaSharp"), ("harfbuzzsharp", "HarfBuzzSharp")):
        found = [f for f in glob.glob(os.path.join(nuget, package, "*", "*.*"))
                 if os.path.basename(f).upper() in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT")]
        if not found:
            fail("no encuentro la licencia de " + package + " en " + nuget)
        for f in sorted(found, key=os.path.getmtime):
            shutil.copy2(f, os.path.join(lic, label + "-" + os.path.basename(f).rsplit(".", 1)[0] + ".txt"))


def make_linux_package(version, bep_version, files):
    pkg = os.path.join(BUILD, "package", "linux", "SilkweaveVR")
    if os.path.isdir(os.path.dirname(pkg)):
        shutil.rmtree(os.path.dirname(pkg))
    shutil.copytree(files, os.path.join(pkg, "files"))
    for name in LINUX_TEXTS:
        copy_text(os.path.join(HERE, name), os.path.join(pkg, name), version, bep_version, eol=b"\n")
    copy_text(os.path.join(HERE, LINUX_SCRIPT), os.path.join(pkg, LINUX_SCRIPT), version, bep_version, eol=b"\n")
    shutil.copytree(os.path.join(HERE, "licences"), os.path.join(pkg, "licences"))
    build_linux_window(pkg)
    out = os.path.join(BUILD, "package", "SilkweaveVR-" + version + "-linux.tar.gz")
    names = []

    def norm(info):
        info.uid = info.gid = 0
        info.uname = info.gname = ""
        if info.isdir() or info.name.endswith((".sh", "/" + LINUX_WINDOW)):
            info.mode = 0o755
        else:
            info.mode = 0o644
        names.append(info.name)
        return info

    with tarfile.open(out, "w:gz") as t:
        t.add(pkg, arcname="SilkweaveVR", filter=norm)
    bad = [n for n in names if FORBIDDEN.search(n) or n.lower().endswith((".bat", ".cmd", ".ps1", ".exe", ".zip"))]
    if bad:
        os.remove(out)
        fail("el paquete de Linux llevaba archivos que no deben ir: " + ", ".join(bad))
    print(out, os.path.getsize(out) // 1024, "KB (Linux: instalar-linux.sh, " + str(len(names)) + " entradas)")


# Paquete para Nexus Mods: solo la carpeta del plugin, sin el instalador .bat (lanza PowerShell oculto y los
# escáneres de Nexus lo ponen en cuarentena) y sin BepInEx (en Nexus va como requisito). Se descomprime en la carpeta
# del juego, con BepInEx 5 ya instalado.
MANUAL_README = """Silkweave VR {version} - manual install / instalacion manual

EN
1. Install BepInEx 5 (x64, 5.4.23 or newer) in the game folder and start the game once.
   https://github.com/BepInEx/BepInEx/releases
2. Unzip this file into the game folder (the one with Hollow Knight Silksong.exe), so you get
   BepInEx\\plugins\\SilksongVR\\SilksongVR.dll
3. Start SteamVR (or your headset's OpenXR runtime), then Silksong from Steam. VR starts by itself.
To uninstall, delete the BepInEx\\plugins\\SilksongVR folder. Settings are in BepInEx\\config\\silksongvr.mod.cfg.
Mod menu: hold L3+R3 (or Insert). Recenter: hold LB+RB. Problems: BepInEx\\LogOutput.log.
Source code and the installer version: https://github.com/henricolas/Silksong-silkweave-VR

ES
1. Instala BepInEx 5 (x64, 5.4.23 o posterior) en la carpeta del juego y abre el juego una vez.
2. Descomprime este archivo en la carpeta del juego (la de Hollow Knight Silksong.exe), para que quede
   BepInEx\\plugins\\SilksongVR\\SilksongVR.dll
3. Abre SteamVR (u otro runtime OpenXR) y despues Silksong desde Steam. La VR arranca sola.
Para desinstalar, borra la carpeta BepInEx\\plugins\\SilksongVR. Los ajustes estan en BepInEx\\config\\silksongvr.mod.cfg.
Menu del mod: manten L3+R3 (o Insert). Recentrar: manten LB+RB. Si falla: BepInEx\\LogOutput.log.
"""


def make_manual_zip(version, bep_version, plugin):
    zip_path = os.path.join(BUILD, "package", "SilkweaveVR-" + version + "-manual.zip")
    base = "BepInEx/plugins/SilksongVR/"
    entries = []
    with zipfile.ZipFile(zip_path, "w", zipfile.ZIP_DEFLATED) as z:
        for name in PLUGIN_FILES:
            z.write(os.path.join(plugin, name), base + name)
            entries.append(base + name)
        z.writestr(base + "README-SilkweaveVR.txt", MANUAL_README.format(version=version).replace("\n", "\r\n"))
        entries.append(base + "README-SilkweaveVR.txt")
        z.write(os.path.join(HERE, "THIRD-PARTY-NOTICES.txt"), base + "THIRD-PARTY-NOTICES.txt")
        entries.append(base + "THIRD-PARTY-NOTICES.txt")
        lic = os.path.join(HERE, "licences")
        for root, _, names in os.walk(lic):
            for n in sorted(names):
                arc = base + "licences/" + os.path.relpath(os.path.join(root, n), lic).replace("\\", "/")
                z.write(os.path.join(root, n), arc)
                entries.append(arc)
    bad = [a for a in entries if FORBIDDEN.search(a) or a.lower().endswith((".bat", ".cmd", ".ps1", ".exe", ".zip", ".sh"))]
    if bad:
        os.remove(zip_path)
        fail("el paquete manual llevaba archivos que no deben ir: " + ", ".join(bad))
    print(zip_path, os.path.getsize(zip_path) // 1024, "KB (para Nexus: sin instalador ni BepInEx)")


if __name__ == "__main__":
    main()
