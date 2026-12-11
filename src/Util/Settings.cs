using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;

namespace SilksongVR
{
    // Registro único de ajustes. Cada opción se declara una vez aquí (pestaña, nombre, rango, paso, valor por defecto,
    // descripción) y de ese registro salen el menú del mod, el archivo .cfg de BepInEx y los atajos.
    // Regla del proyecto: cada fase nueva añade sus opciones con Settings.Add* y aparecen solas en el menú.
    internal abstract class Setting
    {
        // Tab es la sección del .cfg (y la primera parte de la clave «Tab.Key»); MenuTab, la pestaña del menú donde se ve.
        // Están separadas para poder reordenar el menú sin que nadie pierda los valores guardados.
        public string Tab, Key, Label, Description;
        string menuTab;
        public string MenuTab { get => menuTab ?? Tab; set => menuTab = value; }
        // Fase en la que la opción empieza a tener efecto. Mientras no haya llegado, el menú la muestra como pendiente.
        public int Phase;
        public bool Pending => Phase > Settings.CurrentPhase;
        // Nivel del menú en el que se ve: 1 fácil, 2 medio, 3 avanzado (las opciones sin nivel asignado, en avanzado).
        public int Level = 3;
        public bool Visible => Level <= Settings.MenuLevel;
        public event Action Changed;

        public abstract string Display { get; }
        // dir: -1 izquierda, +1 derecha. fast: el usuario mantiene pulsado (pasos más grandes).
        public abstract void Step(int dir, bool fast);
        public abstract void ResetToDefault();
        // Si tiene su valor por defecto (las acciones y los datos informativos, siempre).
        public virtual bool IsDefault => true;
        // Enter / botón A. Por defecto equivale a un paso a la derecha.
        public virtual void Activate() { Step(1, false); }
        // Para los perfiles propios: el valor como texto (null si la fila no guarda nada) y volver a ponerlo.
        public virtual string Save() => null;
        public virtual bool Load(string text) => false;

        protected void RaiseChanged()
        {
            try { Changed?.Invoke(); }
            catch (Exception e) { Plugin.Log.LogError("Error al aplicar '" + Key + "': " + e); }
            Settings.MarkDirty();
        }
    }

    internal sealed class FloatSetting : Setting
    {
        public ConfigEntry<float> Entry;
        public float Min, Max, StepSize;
        public string Format = "0.00", Unit = "";
        public float Value
        {
            get => Entry.Value;
            set { float v = Mathf.Clamp(value, Min, Max); if (!Mathf.Approximately(v, Entry.Value)) { Entry.Value = v; RaiseChanged(); } }
        }
        public override string Display => Value.ToString(Format, CultureInfo.InvariantCulture) + Unit;
        public override void Step(int dir, bool fast)
        {
            float step = StepSize * (fast ? 5f : 1f);
            // Redondea al múltiplo del paso para que no se acumulen errores de coma flotante.
            Value = Mathf.Round((Value + dir * step) / StepSize) * StepSize;
        }
        public override void ResetToDefault() { Value = (float)Entry.DefaultValue; }
        public override bool IsDefault => Mathf.Abs(Value - Mathf.Clamp((float)Entry.DefaultValue, Min, Max)) < 1e-5f;
        // G7 da «1.3» donde R daba «1.30000007»; si no vuelve al mismo valor, con todas las cifras.
        public override string Save()
        {
            string s = Value.ToString("G7", CultureInfo.InvariantCulture);
            return float.Parse(s, CultureInfo.InvariantCulture) == Value ? s : Value.ToString("G9", CultureInfo.InvariantCulture);
        }
        public override bool Load(string text)
        {
            if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float v)) return false;
            Value = v;
            return true;
        }
    }

    internal sealed class IntSetting : Setting
    {
        public ConfigEntry<int> Entry;
        public int Min, Max, StepSize = 1;
        public string Unit = "";
        public int Value
        {
            get => Entry.Value;
            set { int v = Mathf.Clamp(value, Min, Max); if (v != Entry.Value) { Entry.Value = v; RaiseChanged(); } }
        }
        public override string Display => Value.ToString(CultureInfo.InvariantCulture) + Unit;
        public override void Step(int dir, bool fast) { Value += dir * StepSize * (fast ? 5 : 1); }
        public override void ResetToDefault() { Value = (int)Entry.DefaultValue; }
        public override bool IsDefault => Value == (int)Entry.DefaultValue;
        public override string Save() => Value.ToString(CultureInfo.InvariantCulture);
        public override bool Load(string text)
        {
            if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)) return false;
            Value = v;
            return true;
        }
    }

    internal sealed class BoolSetting : Setting
    {
        public ConfigEntry<bool> Entry;
        public bool Value
        {
            get => Entry.Value;
            set { if (value != Entry.Value) { Entry.Value = value; RaiseChanged(); } }
        }
        public override string Display => Value ? "Sí" : "No";
        public override void Step(int dir, bool fast) { Value = !Value; }
        public override void ResetToDefault() { Value = (bool)Entry.DefaultValue; }
        public override bool IsDefault => Value == (bool)Entry.DefaultValue;
        public override string Save() => Value ? "true" : "false";
        public override bool Load(string text)
        {
            if (!bool.TryParse(text, out bool v)) return false;
            Value = v;
            return true;
        }
    }

    internal sealed class ChoiceSetting : Setting
    {
        public ConfigEntry<string> Entry;
        public string[] Options;
        public int Index
        {
            get { int i = Array.IndexOf(Options, Entry.Value); return i < 0 ? 0 : i; }
            set { int i = ((value % Options.Length) + Options.Length) % Options.Length; if (Options[i] != Entry.Value) { Entry.Value = Options[i]; RaiseChanged(); } }
        }
        public string Value => Options[Index];
        public override string Display => Value;
        public override void Step(int dir, bool fast) { Index += dir; }
        public override void ResetToDefault() { Entry.Value = (string)Entry.DefaultValue; RaiseChanged(); }
        public override bool IsDefault => Entry.Value == (string)Entry.DefaultValue;
        public override string Save() => Value;
        public override bool Load(string text)
        {
            int i = Array.IndexOf(Options, text);
            if (i < 0) return false;
            Index = i;
            return true;
        }
    }

    // Una fila que ejecuta algo (recentrar, volcar diagnóstico...). No se guarda en el .cfg.
    internal sealed class ActionSetting : Setting
    {
        public Action Run;
        public string ButtonText = "Ejecutar";
        public override string Display => ButtonText;
        public override void Step(int dir, bool fast) { }
        public override void Activate()
        {
            try { Run?.Invoke(); }
            catch (Exception e) { Plugin.Log.LogError("Error en la acción '" + Key + "': " + e); }
        }
        public override void ResetToDefault() { }
    }

    // Una fila de solo lectura (estado de VR, FPS...). No se guarda en el .cfg.
    internal sealed class InfoSetting : Setting
    {
        public Func<string> Value;
        public override string Display { get { try { return Value(); } catch (Exception e) { return "(" + e.GetType().Name + ")"; } } }
        public override void Step(int dir, bool fast) { }
        public override void Activate() { }
        public override void ResetToDefault() { }
    }

    internal static class Settings
    {
        // Fase de desarrollo actual: las opciones de fases posteriores se muestran como pendientes.
        public const int CurrentPhase = 9;

        public static readonly List<string> Tabs = new List<string>();
        public static readonly List<Setting> All = new List<Setting>();
        static readonly Dictionary<string, Setting> byKey = new Dictionary<string, Setting>();
        static ConfigFile config;
        static bool dirty;
        static float saveAt;

        public static void Init(ConfigFile file)
        {
            config = file;
            // Se guarda con un pequeño retardo en lugar de en cada pulsación.
            config.SaveOnConfigSet = false;
        }

        public static IEnumerable<Setting> InTab(string tab)
        {
            foreach (var s in All) if (s.MenuTab == tab) yield return s;
        }

        // Nivel del menú elegido (1 fácil, 2 medio, 3 avanzado): el menú solo enseña las opciones de ese nivel o menos, y las
        // pestañas que se quedan sin ninguna no salen. Las opciones ocultas siguen funcionando igual (y sus atajos también).
        public static int MenuLevel = 3;

        public static List<string> VisibleTabs()
        {
            var list = new List<string>();
            foreach (var t in Tabs)
                foreach (var s in All)
                    if (s.MenuTab == t && s.Visible) { list.Add(t); break; }
            return list;
        }

        public static List<Setting> VisibleRows(string tab)
        {
            var list = new List<Setting>();
            foreach (var s in All) if (s.MenuTab == tab && s.Visible) list.Add(s);
            return list;
        }

        // Nivel en el que se ven las opciones dadas.
        public static void Levels(int level, params string[] keys)
        {
            foreach (var k in keys)
            {
                if (!byKey.TryGetValue(k, out var s)) { Plugin.Log.LogWarning("Menú: no existe la opción " + k); continue; }
                s.Level = level;
            }
        }

        // Reparto del menú en pestañas: cada llamada crea (o amplía) una pestaña con las opciones dadas, en ese orden.
        // FinishLayout pone las pestañas en el orden de las llamadas; lo que no se haya colocado queda en su pestaña original.
        static readonly List<string> layoutTabs = new List<string>();
        static readonly List<Setting> layoutOrder = new List<Setting>();

        public static void Layout(string menuTab, params string[] keys)
        {
            if (!layoutTabs.Contains(menuTab)) layoutTabs.Add(menuTab);
            foreach (var k in keys)
            {
                if (!byKey.TryGetValue(k, out var s)) { Plugin.Log.LogWarning("Menú: no existe la opción " + k); continue; }
                s.MenuTab = menuTab;
                layoutOrder.Remove(s);
                layoutOrder.Add(s);
            }
        }

        public static void FinishLayout()
        {
            var ordered = new List<Setting>();
            foreach (var t in layoutTabs)
                foreach (var s in layoutOrder) if (s.MenuTab == t) ordered.Add(s);
            foreach (var s in All) if (!ordered.Contains(s)) ordered.Add(s);
            All.Clear();
            All.AddRange(ordered);
            Tabs.Clear();
            foreach (var s in All) if (!Tabs.Contains(s.MenuTab)) Tabs.Add(s.MenuTab);
        }

        // Entrada del .cfg que no sale como fila del menú (por ejemplo, la tecla de cada atajo).
        public static ConfigEntry<T> BindRaw<T>(string section, string key, T def, string description) => config.Bind(section, key, def, description);

        public static T Get<T>(string key) where T : Setting => byKey.TryGetValue(key, out var s) ? s as T : null;

        static T Register<T>(T s) where T : Setting
        {
            if (!Tabs.Contains(s.Tab)) Tabs.Add(s.Tab);
            All.Add(s);
            byKey[s.Tab + "." + s.Key] = s;
            return s;
        }

        public static FloatSetting AddFloat(string tab, string key, string label, float def, float min, float max, float step,
            string description, int phase = 0, string format = "0.00", string unit = "")
        {
            var e = config.Bind(tab, key, def, new ConfigDescription(description, new AcceptableValueRange<float>(min, max)));
            return Register(new FloatSetting { Tab = tab, Key = key, Label = label, Description = description, Phase = phase,
                Entry = e, Min = min, Max = max, StepSize = step, Format = format, Unit = unit });
        }

        public static IntSetting AddInt(string tab, string key, string label, int def, int min, int max, int step,
            string description, int phase = 0, string unit = "")
        {
            var e = config.Bind(tab, key, def, new ConfigDescription(description, new AcceptableValueRange<int>(min, max)));
            return Register(new IntSetting { Tab = tab, Key = key, Label = label, Description = description, Phase = phase,
                Entry = e, Min = min, Max = max, StepSize = step, Unit = unit });
        }

        public static BoolSetting AddBool(string tab, string key, string label, bool def, string description, int phase = 0)
        {
            var e = config.Bind(tab, key, def, description);
            return Register(new BoolSetting { Tab = tab, Key = key, Label = label, Description = description, Phase = phase, Entry = e });
        }

        public static ChoiceSetting AddChoice(string tab, string key, string label, string def, string[] options,
            string description, int phase = 0)
        {
            var e = config.Bind(tab, key, def, new ConfigDescription(description, new AcceptableValueList<string>(options)));
            return Register(new ChoiceSetting { Tab = tab, Key = key, Label = label, Description = description, Phase = phase,
                Entry = e, Options = options });
        }

        public static ActionSetting AddAction(string tab, string key, string label, string buttonText, Action run,
            string description, int phase = 0)
        {
            return Register(new ActionSetting { Tab = tab, Key = key, Label = label, Description = description, Phase = phase,
                ButtonText = buttonText, Run = run });
        }

        public static InfoSetting AddInfo(string tab, string key, string label, Func<string> value, string description, int phase = 0)
        {
            return Register(new InfoSetting { Tab = tab, Key = key, Label = label, Description = description, Phase = phase, Value = value });
        }

        public static void ResetAll()
        {
            foreach (var s in All) s.ResetToDefault();
            Plugin.Log.LogInfo("Todos los ajustes vuelven a sus valores por defecto");
        }

        public static void MarkDirty()
        {
            dirty = true;
            saveAt = Time.unscaledTime + 1f;
        }

        // Llamado cada frame desde Plugin.Update.
        public static void Tick()
        {
            if (dirty && Time.unscaledTime >= saveAt) SaveNow();
        }

        // force: escribe aunque no haya cambios (al arrancar, para que el .cfg exista con todos los valores).
        public static void SaveNow(bool force = false)
        {
            if (!dirty && !force) return;
            dirty = false;
            try { config.Save(); }
            catch (Exception e) { Plugin.Log.LogWarning("No se pudo guardar la configuración: " + e.Message); }
        }
    }
}
