namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.IO;
    using System.Text.Json;

    // Unreal Engine version of a running editor, used to pick the right default shortcuts.
    internal readonly record struct EngineVersion(Int32 Major, Int32 Minor)
    {
        // Used when the version cannot be determined: UE5 shortcuts are the most common.
        public static EngineVersion Default { get; } = new EngineVersion(5, 6);

        public Boolean IsAtLeast(Int32 major, Int32 minor) => this.Major > major || (this.Major == major && this.Minor >= minor);

        public override String ToString() => $"{this.Major}.{this.Minor}";

        // "5.6.1-44394996+++UE5+Release-5.6" -> 5.6
        public static EngineVersion? Parse(String text)
        {
            if (String.IsNullOrEmpty(text))
            {
                return null;
            }

            var parts = text.Split('.', '-');
            return parts.Length >= 2 && Int32.TryParse(parts[0], out var major) && Int32.TryParse(parts[1], out var minor)
                ? new EngineVersion(major, minor)
                : null;
        }

        // <Engine>\Binaries\Win64\UnrealEditor.exe -> <Engine>\Build\Build.version
        public static EngineVersion? FromEditorExecutable(String exePath)
        {
            try
            {
                var win64 = Path.GetDirectoryName(exePath);
                var engine = Path.GetDirectoryName(Path.GetDirectoryName(win64));
                var file = Path.Combine(engine ?? "", "Build", "Build.version");
                if (!File.Exists(file))
                {
                    return null;
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                return new EngineVersion(root.GetProperty("MajorVersion").GetInt32(), root.GetProperty("MinorVersion").GetInt32());
            }
            catch (Exception ex) when (ex is IOException || ex is JsonException || ex is UnauthorizedAccessException || ex is InvalidOperationException || ex is ArgumentException)
            {
                return null;
            }
        }
    }
}
