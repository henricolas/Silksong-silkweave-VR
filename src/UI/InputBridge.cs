using System;
using HarmonyLib;
using InControl;
using UnityEngine;

namespace SilksongVR
{
    // Entrada del mod: teclado (Input clásico de Unity) y mando (InControl, el mismo que usa el juego).
    // También bloquea la entrada del juego mientras el menú del mod está abierto, desactivando su HeroActions
    // (el PlayerActionSet por el que pasa toda la entrada del juego, de mando y de teclado).
    internal static class InputBridge
    {
        public enum Nav { None, Up, Down, Left, Right, TabPrev, TabNext, Accept, Back, Reset }

        // Tiempo que hay que mantener L3+R3 a la vez para abrir o cerrar el menú.
        const float ComboHold = 0.35f;
        const float RepeatDelay = 0.40f, RepeatRate = 0.07f;

        static float comboTimer;
        static bool comboFired;
        static Nav heldNav;
        static float heldSince, nextRepeat;
        static bool legacyInputBroken;

        static PlayerActionSet blockedSet;
        static bool waitingRelease;
        static System.Reflection.FieldInfo inputActionsField;

        public static KeyCode MenuKey = KeyCode.Insert;

        public static InputDevice Pad
        {
            get { try { return InputManager.ActiveDevice; } catch { return null; } }
        }

        // Lectura segura del teclado: si el juego desactiva el Input clásico, Unity lanza una excepción en cada llamada.
        public static bool KeyDown(KeyCode k)
        {
            if (legacyInputBroken) return false;
            try { return Input.GetKeyDown(k); }
            catch (InvalidOperationException) { legacyInputBroken = true; Plugin.Log.LogWarning("El Input clásico de Unity no está disponible: teclado del mod desactivado, usa el mando."); return false; }
        }

        public static bool Key(KeyCode k)
        {
            if (legacyInputBroken) return false;
            try { return Input.GetKey(k); }
            catch (InvalidOperationException) { legacyInputBroken = true; return false; }
        }

        static bool AnyKey()
        {
            if (legacyInputBroken) return false;
            try { return Input.anyKey; } catch (InvalidOperationException) { return false; }
        }

        // true en el frame en que se pide abrir/cerrar el menú (tecla o L3+R3 mantenidos).
        public static bool MenuTogglePressed()
        {
            if (KeyDown(MenuKey)) return true;
            var pad = Pad;
            if (pad == null) return false;
            bool both = pad.LeftStickButton.IsPressed && pad.RightStickButton.IsPressed;
            if (!both) { comboTimer = 0f; comboFired = false; return false; }
            comboTimer += Time.unscaledDeltaTime;
            if (!comboFired && comboTimer >= ComboHold) { comboFired = true; return true; }
            return false;
        }

        // Recentrar: Inicio o 0 del teclado numérico, o LB+RB mantenidos 1 s en el mando.
        static float recenterTimer;
        static bool recenterFired;
        public static bool RecenterPressed()
        {
            if (KeyDown(KeyCode.Home) || KeyDown(KeyCode.Keypad0)) return true;
            var pad = Pad;
            if (pad == null) return false;
            bool both = pad.LeftBumper.IsPressed && pad.RightBumper.IsPressed;
            if (!both) { recenterTimer = 0f; recenterFired = false; return false; }
            recenterTimer += Time.unscaledDeltaTime;
            if (!recenterFired && recenterTimer >= 1f) { recenterFired = true; return true; }
            return false;
        }

        // Una pulsación de navegación por frame, con autorrepetición al mantener (solo direcciones).
        public static Nav ReadNav(out bool fast)
        {
            fast = false;
            Nav now = CurrentHeld();
            Nav result = Nav.None;
            if (now != heldNav)
            {
                heldNav = now;
                heldSince = Time.unscaledTime;
                nextRepeat = Time.unscaledTime + RepeatDelay;
                result = now;
            }
            else if (now >= Nav.Up && now <= Nav.Right && Time.unscaledTime >= nextRepeat)
            {
                nextRepeat = Time.unscaledTime + RepeatRate;
                result = now;
                fast = Time.unscaledTime - heldSince > 1.5f;
            }
            // Teclas de un solo golpe que no pasan por la autorrepetición.
            if (KeyDown(KeyCode.Return) || KeyDown(KeyCode.KeypadEnter)) result = Nav.Accept;
            if (KeyDown(KeyCode.Escape) || KeyDown(KeyCode.Backspace)) result = Nav.Back;
            if (KeyDown(KeyCode.PageUp)) result = Nav.TabPrev;
            if (KeyDown(KeyCode.PageDown)) result = Nav.TabNext;
            if (KeyDown(KeyCode.Delete)) result = Nav.Reset;
            return result;
        }

        static Nav CurrentHeld()
        {
            if (Key(KeyCode.UpArrow)) return Nav.Up;
            if (Key(KeyCode.DownArrow)) return Nav.Down;
            if (Key(KeyCode.LeftArrow)) return Nav.Left;
            if (Key(KeyCode.RightArrow)) return Nav.Right;
            var pad = Pad;
            if (pad == null) return Nav.None;
            const float dead = 0.6f;
            if (pad.DPadUp.IsPressed || pad.LeftStickY.Value > dead) return Nav.Up;
            if (pad.DPadDown.IsPressed || pad.LeftStickY.Value < -dead) return Nav.Down;
            if (pad.DPadLeft.IsPressed || pad.LeftStickX.Value < -dead) return Nav.Left;
            if (pad.DPadRight.IsPressed || pad.LeftStickX.Value > dead) return Nav.Right;
            if (pad.LeftBumper.IsPressed) return Nav.TabPrev;
            if (pad.RightBumper.IsPressed) return Nav.TabNext;
            if (pad.Action1.IsPressed) return Nav.Accept;
            if (pad.Action2.IsPressed) return Nav.Back;
            if (pad.Action4.IsPressed) return Nav.Reset;  // Y (triángulo en PlayStation)
            return Nav.None;
        }

        static bool AnythingHeld()
        {
            if (AnyKey()) return true;
            var pad = Pad;
            if (pad == null) return false;
            return pad.AnyButtonIsPressed || pad.LeftStick.Vector.magnitude > 0.3f || pad.DPad.Vector.magnitude > 0.3f;
        }

        static PlayerActionSet FindHeroActions()
        {
            var handler = UnityEngine.Object.FindFirstObjectByType<InputHandler>();
            if (handler == null) return null;
            if (inputActionsField == null) inputActionsField = AccessTools.Field(typeof(InputHandler), "inputActions");
            return inputActionsField?.GetValue(handler) as PlayerActionSet;
        }

        // Bloquea la entrada del juego (menú abierto).
        public static void BlockGame()
        {
            waitingRelease = false;
            if (blockedSet != null) return;
            blockedSet = FindHeroActions();
            if (blockedSet == null) { Plugin.Log.LogWarning("No se encontró HeroActions: el juego seguirá recibiendo entrada con el menú abierto."); return; }
            blockedSet.Enabled = false;
            blockedSet.ClearInputState();
        }

        // Pide devolver la entrada al juego; se hace cuando se sueltan todas las teclas y botones,
        // para que el botón con el que se cerró el menú no llegue al juego.
        public static void ReleaseGame() { waitingRelease = true; }

        public static void Tick()
        {
            if (!waitingRelease || blockedSet == null) return;
            if (AnythingHeld()) return;
            blockedSet.ClearInputState();
            blockedSet.Enabled = true;
            blockedSet = null;
            waitingRelease = false;
        }
    }
}
