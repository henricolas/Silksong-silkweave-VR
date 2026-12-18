using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace SilksongVR
{
    // Dónde corre el juego: Windows de verdad o Proton/Wine (Linux, Steam Deck, Steam Frame sin PC). En Proton ntdll exporta
    // wine_get_version y wine_get_host_version; en Windows no existen. Solo informa: el mod hace lo mismo en los dos.
    internal static class Platform
    {
        [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetModuleHandleA(string name);
        [DllImport("kernel32", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate IntPtr WineVersionFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate void WineHostFn(out IntPtr sysname, out IntPtr release);

        public static readonly string Wine;   // versión de Wine, o null en Windows
        public static readonly string Host;   // sistema anfitrión con Wine (p. ej. «Linux 6.11»)

        static Platform()
        {
            try
            {
                IntPtr ntdll = GetModuleHandleA("ntdll.dll");
                if (ntdll == IntPtr.Zero) return;
                IntPtr ver = GetProcAddress(ntdll, "wine_get_version");
                if (ver == IntPtr.Zero) return;
                Wine = Marshal.PtrToStringAnsi(Marshal.GetDelegateForFunctionPointer<WineVersionFn>(ver)()) ?? "?";
                IntPtr host = GetProcAddress(ntdll, "wine_get_host_version");
                if (host != IntPtr.Zero)
                {
                    Marshal.GetDelegateForFunctionPointer<WineHostFn>(host)(out IntPtr sys, out IntPtr rel);
                    Host = (Marshal.PtrToStringAnsi(sys) + " " + Marshal.PtrToStringAnsi(rel)).Trim();
                }
            }
            catch (Exception) { }
        }

        public static bool IsProton => Wine != null;

        // Steam Frame sin PC: Proton con la GPU Adreno del Snapdragon (en el registro sale «Turnip Adreno (TM) 750»). Ahí
        // vienen activados de serie el fondo y el HUD compartidos; en un PC con Linux, no.
        public static bool IsSteamFrame => IsProton && (SystemInfo.graphicsDeviceName ?? "").IndexOf("Adreno", StringComparison.OrdinalIgnoreCase) >= 0;

        // Una línea corta para el menú.
        public static string Short => IsProton ? "Proton/Wine " + Wine + (Host != null ? " · " + Host : "") : "Windows";

        // Todo lo que ayuda a saber en qué máquina corre, para el registro.
        public static string Describe()
        {
            return Short + " · CPU " + SystemInfo.processorType + " (" + SystemInfo.processorCount + ")"
                + " · GPU " + SystemInfo.graphicsDeviceName + " · " + SystemInfo.graphicsDeviceVersion
                + " · " + SystemInfo.systemMemorySize + " MB · " + SystemInfo.operatingSystem;
        }
    }
}
