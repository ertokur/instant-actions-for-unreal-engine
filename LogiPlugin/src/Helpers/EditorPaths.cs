namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.IO;

    internal static class EditorPaths
    {
        // FPlatformProcess::UserSettingsDir of the editor: %LOCALAPPDATA% on Windows,
        // ~/Library/Application Support/Epic on macOS.
        public static String UserSettings { get; } = OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support", "Epic")
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    }
}
