using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.DualShock;

namespace SubGame
{
    /// <summary>
    /// The player's last-used device and the glyph text for an action's binding on it (playtest pass C, UI-004):
    /// keyboard keys as their key name ("E"), mouse buttons as LMB/RMB, pads as Xbox letters or PlayStation names.
    /// Prompts, terminal footers and the pause plate all read from here, so they switch the moment the player does.
    /// </summary>
    public static class DeviceGlyphs
    {
        public static bool UsingGamepad { get; private set; }

        /// <summary>Called once per frame by GameUI: any real input on a device makes it the current one.</summary>
        public static void Tick()
        {
            Gamepad pad = Gamepad.current;
            if (pad != null && pad.wasUpdatedThisFrame && PadActive(pad)) UsingGamepad = true;
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if ((kb != null && kb.anyKey.wasPressedThisFrame)
                || (mouse != null && (mouse.delta.ReadValue().sqrMagnitude > 4f || mouse.leftButton.wasPressedThisFrame))) UsingGamepad = false;
        }

        private static bool PadActive(Gamepad pad)
        {
            if (pad.leftStick.ReadValue().sqrMagnitude > 0.09f || pad.rightStick.ReadValue().sqrMagnitude > 0.09f) return true;
            foreach (InputControl c in pad.allControls)
            {
                if (c is UnityEngine.InputSystem.Controls.ButtonControl b && b.wasPressedThisFrame) return true;
            }

            return false;
        }

        private static readonly System.Collections.Generic.Dictionary<(InputAction, bool, bool), string> Cache =
            new System.Collections.Generic.Dictionary<(InputAction, bool, bool), string>();

        /// <summary>Forget cached glyphs (after a rebinding).</summary>
        public static void ClearCache()
        {
            Cache.Clear();
            AxisCache.Clear();
        }

        /// <summary>The glyph for the action's first binding on the current device, e.g. "E", "LMB", "X", "SQUARE".
        /// Cached per action and device, so prompts can ask every frame without allocating.</summary>
        public static string For(InputAction action)
        {
            if (action == null) return "?";
            bool ps = Gamepad.current is DualShockGamepad;
            if (Cache.TryGetValue((action, UsingGamepad, ps), out string cached)) return cached;
            string glyph = Resolve(action);
            Cache[(action, UsingGamepad, ps)] = glyph;
            return glyph;
        }

        private static string Resolve(InputAction action)
        {
            string fallback = null;
            foreach (InputBinding b in action.bindings)
            {
                if (b.isComposite || string.IsNullOrEmpty(b.effectivePath)) continue;
                string path = b.effectivePath;
                bool padBinding = path.StartsWith("<Gamepad>");
                bool kbm = path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");
                if (UsingGamepad && padBinding) return PadGlyph(path);
                if (!UsingGamepad && kbm) return KeyGlyph(path);
                fallback ??= padBinding ? PadGlyph(path) : kbm ? KeyGlyph(path) : null;
            }

            return fallback ?? "?";
        }

        private static readonly System.Collections.Generic.Dictionary<(InputAction, bool, bool, bool), string> AxisCache =
            new System.Collections.Generic.Dictionary<(InputAction, bool, bool, bool), string>();

        /// <summary>The glyphs of a 1D axis on the current device, e.g. "W/S", "A/D" (negativeFirst), "RT/LT", "LS" or
        /// "D-PAD". Cached like <see cref="For"/>.</summary>
        public static string Axis(InputAction action, bool negativeFirst = false)
        {
            if (action == null) return "?";
            bool ps = Gamepad.current is DualShockGamepad;
            var key = (action, UsingGamepad, ps, negativeFirst);
            if (AxisCache.TryGetValue(key, out string cached)) return cached;
            string pos = null, neg = null, single = null;
            foreach (InputBinding b in action.bindings)
            {
                if (b.isComposite || string.IsNullOrEmpty(b.effectivePath)) continue;
                string path = b.effectivePath;
                bool pad = path.StartsWith("<Gamepad>");
                bool kbm = path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");
                if (UsingGamepad ? !pad : !kbm) continue;
                string g = pad ? PadGlyph(path) : KeyGlyph(path);
                if (b.isPartOfComposite)
                {
                    if (b.name == "positive" && pos == null) pos = g;
                    else if (b.name == "negative" && neg == null) neg = g;
                }
                else if (single == null)
                {
                    single = g;
                }
            }

            string glyph;
            if (pos != null && neg != null)
                glyph = pos.StartsWith("D-PAD") && neg.StartsWith("D-PAD") ? "D-PAD" : negativeFirst ? neg + "/" + pos : pos + "/" + neg;
            else
                glyph = single ?? For(action);
            AxisCache[key] = glyph;
            return glyph;
        }

        public static string Confirm => UsingGamepad ? PadGlyph("<Gamepad>/buttonSouth") : "E";
        public static string Back => UsingGamepad ? PadGlyph("<Gamepad>/buttonEast") : "ESC";
        public static string Move => UsingGamepad ? "D-PAD" : "W/S";
        public static string Adjust => UsingGamepad ? "D-PAD" : "A/D";
        public static string Tabs => UsingGamepad ? "LB/RB" : "Q/E";

        private static string KeyGlyph(string path)
        {
            string control = path.Substring(path.IndexOf('/') + 1);
            switch (control)
            {
                case "leftButton": return "LMB";
                case "rightButton": return "RMB";
                case "middleButton": return "MMB";
                case "space": return "SPACE";
                case "leftCtrl": case "rightCtrl": return "CTRL";
                case "leftShift": case "rightShift": return "SHIFT";
                case "escape": return "ESC";
                case "enter": return "ENTER";
                case "tab": return "TAB";
                default: return control.ToUpperInvariant();
            }
        }

        private static string PadGlyph(string path)
        {
            string control = path.Substring(path.IndexOf('/') + 1);
            bool ps = Gamepad.current is DualShockGamepad;
            switch (control)
            {
                case "buttonSouth": return ps ? "CROSS" : "A";
                case "buttonEast": return ps ? "CIRCLE" : "B";
                case "buttonWest": return ps ? "SQUARE" : "X";
                case "buttonNorth": return ps ? "TRIANGLE" : "Y";
                case "leftShoulder": return ps ? "L1" : "LB";
                case "rightShoulder": return ps ? "R1" : "RB";
                case "leftTrigger": return ps ? "L2" : "LT";
                case "rightTrigger": return ps ? "R2" : "RT";
                case "start": return ps ? "OPTIONS" : "MENU";
                case "select": return ps ? "SHARE" : "VIEW";
                case "leftStickPress": return ps ? "L3" : "LS";
                case "rightStickPress": return ps ? "R3" : "RS";
                case "leftStick/x": case "leftStick/y": case "leftStick": return ps ? "L-STICK" : "LS";
                case "rightStick/x": case "rightStick/y": case "rightStick": return ps ? "R-STICK" : "RS";
                case "dpad/up": return "D-PAD UP";
                case "dpad/down": return "D-PAD DOWN";
                case "dpad/left": return "D-PAD LEFT";
                case "dpad/right": return "D-PAD RIGHT";
                default: return control.ToUpperInvariant();
            }
        }
    }
}
