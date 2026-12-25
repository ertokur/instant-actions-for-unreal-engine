namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;

    // Shortcuts the user changed in Unreal (Editor Preferences > Keyboard Shortcuts), read from
    // %LOCALAPPDATA%\UnrealEngine\<version>\Saved\Config\<Windows|WindowsEditor>\EditorKeyBindings.ini,
    // (macOS: ~/Library/Application Support/Epic/UnrealEngine/<version>/Saved/Config/<Mac|MacEditor>),
    // section [UserDefinedChords] - the same file the editor writes (FUserDefinedChords::SaveChords).
    internal static class UserKeyBindings
    {
        private static readonly Object Lock = new Object();
        private static readonly Dictionary<String, (DateTime Stamp, Dictionary<String, String> Map)> Cache =
            new Dictionary<String, (DateTime, Dictionary<String, String>)>();

        // Unreal FKey names -> the key names Shortcut.TryParse understands.
        private static readonly Dictionary<String, String> KeyNames = new Dictionary<String, String>(StringComparer.OrdinalIgnoreCase)
        {
            ["SpaceBar"] = "Space", ["Escape"] = "Esc", ["Delete"] = "Delete", ["End"] = "End", ["Pause"] = "Pause",
            ["Tab"] = "Tab", ["Tilde"] = "`", ["LeftBracket"] = "[", ["RightBracket"] = "]", ["Semicolon"] = ";",
            ["BackSpace"] = "Backspace", ["Period"] = ".", ["Comma"] = ",", ["Hyphen"] = "-", ["Equals"] = "=",
            ["Zero"] = "0", ["One"] = "1", ["Two"] = "2", ["Three"] = "3", ["Four"] = "4",
            ["Five"] = "5", ["Six"] = "6", ["Seven"] = "7", ["Eight"] = "8", ["Nine"] = "9",
        };

        // Returns true when the user changed the primary shortcut of "Context.Name".
        // shortcut is then the new one in "Ctrl+Shift+K" form, or null when the user removed it.
        public static Boolean TryGetOverride(EngineVersion version, String qualifiedCommand, out String shortcut)
        {
            shortcut = null;
            var map = Load(version);
            return map != null && map.TryGetValue(qualifiedCommand, out shortcut);
        }

        private static Dictionary<String, String> Load(EngineVersion version)
        {
            var file = FindFile(version);
            if (file == null)
            {
                return null;
            }

            lock (Lock)
            {
                var stamp = File.GetLastWriteTimeUtc(file);
                if (Cache.TryGetValue(file, out var cached) && cached.Stamp == stamp)
                {
                    return cached.Map;
                }

                var map = Parse(file);
                Cache[file] = (stamp, map);
                return map;
            }
        }

        private static String FindFile(EngineVersion version)
        {
            var saved = Path.Combine(EditorPaths.UserSettings, "UnrealEngine", version.ToString(), "Saved", "Config");
            var platforms = OperatingSystem.IsMacOS() ? new[] { "MacEditor", "Mac" } : new[] { "WindowsEditor", "Windows" };
            foreach (var platform in platforms)
            {
                var file = Path.Combine(saved, platform, "EditorKeyBindings.ini");
                if (File.Exists(file))
                {
                    return file;
                }
            }

            return null;
        }

        private static Dictionary<String, String> Parse(String file)
        {
            var map = new Dictionary<String, String>(StringComparer.Ordinal);
            try
            {
                var inSection = false;
                foreach (var raw in File.ReadLines(file))
                {
                    var line = raw.Trim();
                    if (line.StartsWith("[", StringComparison.Ordinal))
                    {
                        inSection = line.Equals("[UserDefinedChords]", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }

                    var eq = line.IndexOf('=');
                    if (!inSection || eq < 0 || !line.TrimStart('+', '.').StartsWith("UserDefinedChords", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var json = Unescape(line.Substring(eq + 1).Trim().Trim('"'));
                    using var doc = JsonDocument.Parse(json);
                    var chord = doc.RootElement;
                    if (chord.TryGetProperty("ChordIndex", out var index) && index.GetDouble() != 0)
                    {
                        continue; // only the primary shortcut is used
                    }

                    var command = $"{chord.GetProperty("BindingContext").GetString()}.{chord.GetProperty("CommandName").GetString()}";
                    map[command] = ToShortcut(chord);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is KeyNotFoundException || ex is InvalidOperationException)
            {
                PluginLog.Warning(ex, $"Cannot read Unreal key bindings from {file}");
            }

            return map;
        }

        private static String ToShortcut(JsonElement chord)
        {
            var key = chord.TryGetProperty("Key", out var k) ? k.GetString() : null;
            if (String.IsNullOrEmpty(key) || key.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                return null; // unbound by the user
            }

            var parts = new List<String>();
            if (IsTrue(chord, "Control"))
            {
                parts.Add("Ctrl");
            }

            if (OperatingSystem.IsMacOS() && IsTrue(chord, "Command"))
            {
                parts.Add("MacCtrl");
            }

            if (IsTrue(chord, "Alt"))
            {
                parts.Add("Alt");
            }

            if (IsTrue(chord, "Shift"))
            {
                parts.Add("Shift");
            }

            parts.Add(KeyNames.TryGetValue(key, out var mapped) ? mapped : key);
            return String.Join("+", parts);
        }

        private static Boolean IsTrue(JsonElement chord, String name) =>
            chord.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

        // Inverse of FRemoteConfig::ReplaceIniCharWithSpecialChar + ReplaceCharWithEscapedChar.
        private static String Unescape(String value) => value
            .Replace("\\\"", "\"").Replace("\\\\", "\\")
            .Replace("~OpenBracket~", "{").Replace("~CloseBracket~", "}")
            .Replace("~Quote~", "\"").Replace("~Backslash~", "\\")
            .Replace("~Forwardslash~", "/").Replace("~Bar~", "|");
    }
}
