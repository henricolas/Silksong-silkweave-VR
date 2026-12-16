using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace SilksongVR
{
    // Perfiles propios: tres huecos donde guardar los ajustes que tengas y volver a ellos (por ejemplo «sentado»,
    // «tumbado» y «cine»), además de los perfiles fijos de «Perfil». Cada hueco es un archivo de texto junto al .cfg
    // (silksongvr.perfil1.txt...) con una línea «Pestaña.Clave=valor» por opción. No se guardan las opciones del menú, de
    // los atajos ni de desarrollo (son tuyas, no de una forma de jugar), ni «Perfil» (al cargar queda en «Personalizado»).
    internal static class Profiles
    {
        public const int Slots = 3;

        static string PathOf(int slot) => Path.Combine(BepInEx.Paths.ConfigPath, "silksongvr.perfil" + slot + ".txt");

        static bool Included(Setting s)
        {
            if (s.Save() == null) return false;
            string k = s.Tab + "." + s.Key;
            return s.Tab != "Menú" && s.Tab != "Desarrollo" && s.Tab != "Atajos" && k != "Stage.Preset";
        }

        public static string Status(int slot)
        {
            string p = PathOf(slot);
            if (!File.Exists(p)) return Loc.T("vacío");
            return Loc.T("guardado el") + " " + File.GetLastWriteTime(p).ToString("dd/MM HH:mm");
        }

        public static void Save(int slot)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("# " + Plugin.DisplayName + ": perfil propio " + slot + ", guardado el " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                int n = 0;
                foreach (var s in Settings.All)
                {
                    if (!Included(s)) continue;
                    sb.Append(s.Tab).Append('.').Append(s.Key).Append('=').AppendLine(s.Save());
                    n++;
                }
                File.WriteAllText(PathOf(slot), sb.ToString(), Encoding.UTF8);
                Plugin.Log.LogInfo("Perfil propio " + slot + " guardado: " + n + " opciones en " + PathOf(slot));
                MenuUI.Toast(Loc.T("Perfil propio") + " " + slot + ": " + Loc.T("guardado"));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("No se pudo guardar el perfil propio " + slot + ": " + e.Message);
                MenuUI.Toast(Loc.T("No se pudo guardar el perfil"));
            }
        }

        public static void Load(int slot)
        {
            string p = PathOf(slot);
            if (!File.Exists(p)) { MenuUI.Toast(Loc.T("Perfil propio") + " " + slot + ": " + Loc.T("vacío")); return; }
            try
            {
                int applied = 0;
                var skipped = new List<string>();
                foreach (var raw in File.ReadAllLines(p, Encoding.UTF8))
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = line.Substring(0, eq), value = line.Substring(eq + 1);
                    var s = Settings.Get<Setting>(key);
                    if (s != null && Included(s) && s.Load(value)) applied++;
                    else skipped.Add(key);
                }
                Settings.MarkDirty();
                Plugin.Log.LogInfo("Perfil propio " + slot + " cargado: " + applied + " opciones"
                    + (skipped.Count > 0 ? "; sin aplicar (ya no existen o el valor no vale): " + string.Join(", ", skipped.ToArray()) : ""));
                MenuUI.Toast(Loc.T("Perfil propio") + " " + slot + ": " + Loc.T("cargado"));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("No se pudo cargar el perfil propio " + slot + ": " + e.Message);
                MenuUI.Toast(Loc.T("No se pudo cargar el perfil"));
            }
        }
    }
}
