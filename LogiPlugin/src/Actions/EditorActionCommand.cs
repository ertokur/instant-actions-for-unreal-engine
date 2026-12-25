namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Threading.Tasks;

    // The standard Unreal Editor actions (EditorCatalog), one parameter per action.
    //
    // Hybrid execution:
    //  * InstantActions editor plugin reachable -> the editor command runs through the editor API
    //    (works while the editor is in the background, buttons show live state);
    //  * otherwise -> the default keyboard shortcut of the running engine version is sent.
    public class EditorActionCommand : PluginDynamicCommand
    {
        private static readonly TimeSpan HintInterval = TimeSpan.FromSeconds(5);

        private EngineVersion _version = EngineVersion.Default;
        private DateTime _lastHint = DateTime.MinValue;

        public EditorActionCommand()
            : base()
        {
            this.DisplayName = "Unreal Editor Action";
            this.GroupName = "Instant Actions";

            foreach (var action in EditorCatalog.All)
            {
                var parameter = this.AddParameter(action.Id, action.Name, action.DisplayGroup);
                parameter.Description = action.Description ?? Describe(action);
            }
        }

        private UnrealBridge Bridge => (this.Plugin as InstantActionsUnrealPlugin)?.Bridge;

        protected override Boolean OnLoad()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged += this.OnStatusChanged;
                this._version = bridge.CurrentEngineVersion();
            }

            this.Plugin.Localization.LanguageChanged += this.OnLanguageChanged;
            return true;
        }

        protected override Boolean OnUnload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged -= this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter)
        {
            if (EditorCatalog.TryGet(actionParameter, out var action))
            {
                _ = this.RunAsync(action);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (!EditorCatalog.TryGet(actionParameter, out var action))
            {
                return actionParameter;
            }

            return action.State == StateKind.Play && this.Bridge?.Status.IsPlaying == true ? this.Plugin.Localize("Stop") : this.Plugin.Localize(action.Name);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (!EditorCatalog.TryGet(actionParameter, out var action))
            {
                return base.GetCommandImage(actionParameter, imageSize);
            }

            var status = this.Bridge?.Status ?? EditorStatus.Disconnected;
            var icon = action.Icon;
            var color = IconRenderer.Normal;

            switch (action.State)
            {
                case StateKind.Play when status.IsPlaying:
                    icon = "player-stop";
                    color = IconRenderer.Danger;
                    break;
                case StateKind.Pause when status.Paused:
                case StateKind.Compile when status.Compiling:
                    color = IconRenderer.Warning;
                    break;
                case StateKind.Checked when status.IsChecked(action.UiCommand):
                    color = IconRenderer.Active;
                    break;
            }

            // Grey when it can neither reach the editor plugin nor fall back to a shortcut.
            if (!status.Connected && this.ResolveShortcut(action) == null)
            {
                color = IconRenderer.Dim;
            }

            // Without a state to show, Options+ draws the symbol from package/actionsymbols itself,
            // in the colours of its current theme, like the standard actions.
            return color == IconRenderer.Normal
                ? base.GetCommandImage(actionParameter, imageSize)
                : IconRenderer.Render(icon, color, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
        }

        private async Task RunAsync(CatalogAction action)
        {
            try
            {
                var bridge = this.Bridge;
                if (bridge != null)
                {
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
                        return;
                    }

                    var version = bridge.CurrentEngineVersion();
                    if (!version.Equals(this._version))
                    {
                        this._version = version;
                        this.ActionImageChanged(); // shortcuts differ between engine versions
                    }
                }

                this.SendShortcut(action);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Running '{action.Id}' failed");
            }
        }

        // The shortcut to send, or null when the action can only run through the editor plugin.
        // Respects shortcuts the user changed, added or removed in Unreal's Keyboard Shortcuts settings.
        private String ResolveShortcut(CatalogAction action)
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

        private void SendShortcut(CatalogAction action)
        {
            var shortcut = this.ResolveShortcut(action);
            if (shortcut == null)
            {
                PluginLog.Info($"'{action.Name}' has no shortcut in UE {this._version} and did not run through the editor plugin.");
                this.ShowHint(action);
                return;
            }

            if (!Shortcut.TryParse(shortcut, out var key, out var modifiers))
            {
                PluginLog.Warning($"Cannot parse shortcut '{shortcut}' of '{action.Id}'");
                return;
            }

            PluginLog.Verbose($"Sending {shortcut} for '{action.Id}' (UE {this._version})");
            this.Plugin.ClientApplication.SendKeyboardShortcut(key, modifiers);
        }

        // Tells the user why nothing happened (a Windows notification).
        private void ShowHint(CatalogAction action)
        {
            var now = DateTime.UtcNow;
            if (now - this._lastHint < HintInterval)
            {
                return;
            }

            this._lastHint = now;
            var text = this.Bridge?.Status.Connected == true
                ? "This action is not available in Unreal Editor right now."
                : "Install the Instant Actions plugin in Unreal Engine, or assign a shortcut to this command in Unreal's Editor Preferences.";
            this.NativeApi?.GetNativeGui()?.ShowBalloonTip(this.Plugin.Localize(action.Name), this.Plugin.Localize(text), BalloonTipIcon.Info);
        }

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        private void OnStatusChanged()
        {
            foreach (var action in EditorCatalog.All)
            {
                if (action.State != StateKind.None || action.ShortcutFor(this._version) == null)
                {
                    this.ActionImageChanged(action.Id);
                }
            }
        }

        private static String Describe(CatalogAction action)
        {
            var parts = new System.Collections.Generic.List<String>();
            if (!String.IsNullOrEmpty(action.Key4) && action.Key4 != "-")
            {
                parts.Add($"UE 4.27: {action.Key4}");
            }

            if (!String.IsNullOrEmpty(action.Key5) && action.Key5 != "-")
            {
                parts.Add($"UE 5: {action.Key5}");
            }

            if (action.Key58 != null && action.Key58 != action.Key5)
            {
                parts.Add(action.Key58 == "-" ? "UE 5.8+: editor plugin only" : $"UE 5.8+: {action.Key58}");
            }

            return parts.Count == 0
                ? "Needs the InstantActions editor plugin."
                : String.Join(", ", parts) + ". With the editor plugin it runs through the editor and shows live state.";
        }
    }
}
