namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Runtime.Versioning;

    using Microsoft.Win32;

    // Links the plugin to Unreal Editor so an Unreal-specific Actions Ring profile can be configured.
    public class UnrealEditorApplication : ClientApplication
    {
        private const String MacEngines = "/Users/Shared/Epic Games";
        private static readonly String[] EditorNames = { "UnrealEditor", "UE4Editor" };

        private ClientApplicationStatus? _status;

        // UE5: UnrealEditor.exe, UE4: UE4Editor.exe (+ DebugGame/Debug variants).
        protected override String[] GetProcessNames() => new[]
        {
            "UnrealEditor",
            "UnrealEditor-Win64-DebugGame",
            "UnrealEditor-Win64-Debug",
            "UE4Editor",
            "UE4Editor-Win64-DebugGame",
            "UE4Editor-Win64-Debug",
        };

        protected override String GetBundleName() => "com.epicgames.UnrealEditor";

        protected override String[] GetBundleNames() => new[] { "com.epicgames.UnrealEditor", "com.epicgames.UE4Editor" };

        // Options+ only offers an application profile for applications reported as installed.
        public override ClientApplicationStatus GetApplicationStatus()
        {
            // On macOS an editor outside the default folder is found only while it runs, so keep looking.
            if (this._status == null || (OperatingSystem.IsMacOS() && this._status != ClientApplicationStatus.Installed))
            {
                this._status = IsAnyEditorInstalled() ? ClientApplicationStatus.Installed : ClientApplicationStatus.NotInstalled;
                PluginLog.Info($"Unreal Editor application status: {this._status}");
            }

            return this._status.Value;
        }

        private static Boolean IsAnyEditorInstalled()
        {
            if (OperatingSystem.IsMacOS())
            {
                // The Epic Games Launcher installs engines here by default. An editor that is running counts too
                // (source builds, other folders).
                return (Directory.Exists(MacEngines) && Directory.GetDirectories(MacEngines, "UE_*").Any(HasEditor))
                    || EditorNames.Any(name => Process.GetProcessesByName(name).Length > 0);
            }

            return OperatingSystem.IsWindows() && IsInstalledOnWindows();
        }

        [SupportedOSPlatform("windows")]
        private static Boolean IsInstalledOnWindows()
        {
            try
            {
                // Launcher installs: HKLM\SOFTWARE\EpicGames\Unreal Engine\<version>\InstalledDirectory
                using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\EpicGames\Unreal Engine"))
                {
                    if (key != null && key.GetSubKeyNames().Any(v => HasEditor(key.OpenSubKey(v)?.GetValue("InstalledDirectory") as String)))
                    {
                        return true;
                    }
                }

                // Source builds: HKCU\Software\Epic Games\Unreal Engine\Builds (value = engine root)
                using (var builds = Registry.CurrentUser.OpenSubKey(@"Software\Epic Games\Unreal Engine\Builds"))
                {
                    if (builds != null && builds.GetValueNames().Any(n => HasEditor(builds.GetValue(n) as String)))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Cannot read Unreal Engine install locations from the registry");
            }

            // Default launcher location as a last resort.
            var epic = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games");
            return Directory.Exists(epic) && Directory.GetDirectories(epic, "UE_*").Any(HasEditor);
        }

        private static Boolean HasEditor(String engineRoot)
        {
            if (String.IsNullOrWhiteSpace(engineRoot))
            {
                return false;
            }

            var binaries = Path.Combine(engineRoot, "Engine", "Binaries");
            return OperatingSystem.IsMacOS()
                ? EditorNames.Any(name => Directory.Exists(Path.Combine(binaries, "Mac", name + ".app")))
                : EditorNames.Any(name => File.Exists(Path.Combine(binaries, "Win64", name + ".exe")));
        }
    }
}
