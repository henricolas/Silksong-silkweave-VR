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
        public string Tab, Key, Label, Description;
        // Fase en la que la opción empieza a tener efecto. Mientras no haya llegado, el menú la muestra como pendiente.
        public int Phase;
        public bool Pending => Phase > Settings.CurrentPhase;
        public event Action Changed;

        public abstract string Display { get; }
        // dir: -1 izquierda, +1 derecha. fast: el usuario mantiene pulsado (pasos más grandes).
        public abstract void Step(int dir, bool fast);
        public abstract void ResetToDefault();
        // Enter / botón A. Por defecto equivale a un paso a la derecha.
        public virtual void Activate() { Step(1, false); }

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
        public const int CurrentPhase = 8;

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
            foreach (var s in All) if (s.Tab == tab) yield return s;
        }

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
