"""Monta el paquete de Silkweave VR en build/package a partir de lo compilado. Se ejecuta con Python 3:

    python install/make_package.py [carpeta del juego]

- Compila el plugin de C# en Release (sin copiarlo al juego).
- El DLL nativo y openxr_loader.dll salen de build/ (el nativo se compila aparte con CMake, ver README).
- BepInEx 5 se toma de la carpeta del juego: solo el cargador (winhttp.dll y su configuración) y BepInEx/core,
  nunca la configuración, los registros ni otros mods.
- Sin carpeta, busca el juego en Steam.

El zip queda en local. Publicarlo es aparte.
"""
import hashlib
import os
import re
import shutil
import subprocess
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.normpath(os.path.join(HERE, ".."))
BUILD = os.path.join(ROOT, "build")
GAME_EXE = "Hollow Knight Silksong.exe"
PLUGIN_FILES = ("SilksongVR.dll", "SilksongVRNative.dll", "openxr_loader.dll")
LOADER_FILES = ("winhttp.dll", "doorstop_config.ini", ".doorstop_version")
TEXTS = ("Instalar Silkweave VR.bat", "LEEME.txt", "README.txt", "THIRD-PARTY-NOTICES.txt")
# Para SteamOS y Linux: finales de línea de Linux y permiso de ejecución en el zip. Vacío mientras la versión sin PC
# del Steam Frame esté aparcada (install/instalar-steamos.sh se queda en el repositorio para retomarla).
SCRIPTS = ()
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


if __name__ == "__main__":
    main()
