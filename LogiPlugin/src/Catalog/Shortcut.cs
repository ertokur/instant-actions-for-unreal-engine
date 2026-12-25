namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;

    // "Ctrl+Shift+S" -> (VirtualKeyCode.KeyS, ModifierKey.Control | ModifierKey.Shift)
    internal static class Shortcut
    {
        private static readonly Dictionary<String, VirtualKeyCode> NamedKeys = new Dictionary<String, VirtualKeyCode>(StringComparer.OrdinalIgnoreCase)
        {
            ["Esc"] = VirtualKeyCode.Escape,
            ["Pause"] = VirtualKeyCode.Pause,
            ["Space"] = VirtualKeyCode.Space,
            ["End"] = VirtualKeyCode.End,
            ["Delete"] = VirtualKeyCode.Delete,
            ["Backspace"] = VirtualKeyCode.Back,
            ["Tab"] = VirtualKeyCode.Tab,
            ["`"] = VirtualKeyCode.Oem3,
            ["["] = VirtualKeyCode.Oem4,
            ["]"] = VirtualKeyCode.Oem6,
            [";"] = VirtualKeyCode.Oem1,
            ["."] = VirtualKeyCode.Period,
            [","] = VirtualKeyCode.Comma,
            ["-"] = VirtualKeyCode.Minus,
            ["="] = VirtualKeyCode.Equals,
        };

        public static Boolean TryParse(String text, out VirtualKeyCode key, out ModifierKey modifiers)
        {
            key = default;
            modifiers = ModifierKey.None;
            if (String.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            // The key itself may be "+" free symbols such as "]" or "=", so split only on '+' between tokens.
            var tokens = text.Split('+');
            for (var i = 0; i < tokens.Length - 1; i++)
            {
                switch (tokens[i].Trim().ToLowerInvariant())
                {
                    case "ctrl":
                        // Unreal swaps Control and Command on macOS: its "Ctrl" is the Command key there.
                        modifiers |= OperatingSystem.IsMacOS() ? ModifierKey.Command : ModifierKey.Control;
                        break;
                    case "macctrl":
                        modifiers |= ModifierKey.Control;
                        break;
                    case "alt":
                        modifiers |= ModifierKey.Alt;
                        break;
                    case "shift":
                        modifiers |= ModifierKey.Shift;
                        break;
                    default:
                        return false;
                }
            }

            var name = tokens[^1].Trim();
            if (NamedKeys.TryGetValue(name, out key))
            {
                return true;
            }

            if (name.Length == 1 && Char.IsLetter(name[0]))
            {
                return Enum.TryParse("Key" + Char.ToUpperInvariant(name[0]), out key);
            }

            if (name.Length == 1 && Char.IsDigit(name[0]))
            {
                return Enum.TryParse("Key" + name, out key);
            }

            return Enum.TryParse(name, ignoreCase: true, out key); // F1..F24
        }
    }
}
