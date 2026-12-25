namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Threading.Tasks;

    // Runs catalog actions: through the editor plugin when it is reachable, otherwise as the default
    // keyboard shortcut of the running engine version. Shared by the buttons and the dials.
    internal sealed class ActionRunner
    {
        private static readonly TimeSpan HintInterval = TimeSpan.FromSeconds(5);

        private readonly InstantActionsUnrealPlugin _plugin;
        private EngineVersion _version = EngineVersion.Default;
        private DateTime _lastHint = DateTime.MinValue;

        public ActionRunner(InstantActionsUnrealPlugin plugin) => this._plugin = plugin;

        // Shortcuts differ between engine versions, so buttons redraw when another version comes to front.
        public event Action VersionChanged;

        public EngineVersion Version => this._version;

        public void RefreshVersion()
        {
            var version = this._plugin.Bridge.CurrentEngineVersion();
            if (!version.Equals(this._version))
            {
                this._version = version;
                this.VersionChanged?.Invoke();
            }
        }

        // False when nothing was done (no editor plugin and no shortcut).
        public async Task<Boolean> RunAsync(CatalogAction action)
        {
            try
            {
                var bridge = this._plugin.Bridge;
                Boolean? result = null;
                if (action.ApiId != null)
                {
                    result = await bridge.TryRunActionAsync(action.ApiId);
                }
                else if (action.UiCommand != null)
                {
                    var command = action.State == StateKind.Play && bridge.Status.IsPlaying ? "PlayWorld.StopPlaySession" : action.UiCommand;
                    result = await bridge.TryRunUiCommandAsync(command);
                }

                if (result == true)
                {
                    return true;
                }

                this.RefreshVersion();
                return this.SendShortcut(action);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Running '{action.Id}' failed");
                return false;
            }
        }

        // The shortcut to send, or null when the action can only run through the editor plugin.
        // Respects shortcuts the user changed, added or removed in Unreal's Keyboard Shortcuts settings.
        public String ResolveShortcut(CatalogAction action)
        {
            foreach (var command in (action.UiCommand ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                if (UserKeyBindings.TryGetOverride(this._version, command, out var userShortcut))
                {
                    return userShortcut;
                }
            }

            return action.ShortcutFor(this._version);
        }

        // Tells the user why nothing happened (a system notification).
        public void ShowHint(String title)
        {
            var now = DateTime.UtcNow;
            if (now - this._lastHint < HintInterval)
            {
                return;
            }

            this._lastHint = now;
            var text = this._plugin.Bridge.Status.Connected
                ? "This action is not available in Unreal Editor right now."
                : "Install the Instant Actions plugin in Unreal Engine, or assign a shortcut to this command in Unreal's Editor Preferences.";
            this._plugin.NativeApi?.GetNativeGui()?.ShowBalloonTip(this._plugin.Localize(title), this._plugin.Localize(text), BalloonTipIcon.Info);
        }

        private Boolean SendShortcut(CatalogAction action)
        {
            var shortcut = this.ResolveShortcut(action);
            if (shortcut == null)
            {
                PluginLog.Info($"'{action.Name}' has no shortcut in UE {this._version} and did not run through the editor plugin.");
                this.ShowHint(action.Name);
                return false;
            }

            if (!Shortcut.TryParse(shortcut, out var key, out var modifiers))
            {
                PluginLog.Warning($"Cannot parse shortcut '{shortcut}' of '{action.Id}'");
                return false;
            }

            PluginLog.Verbose($"Sending {shortcut} for '{action.Id}' (UE {this._version})");
            this._plugin.ClientApplication.SendKeyboardShortcut(key, modifiers);
            return true;
        }
    }
}
