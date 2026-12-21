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
        private EngineVersion _version = EngineVersion.Default;

        public EditorActionCommand()
            : base()
        {
            this.DisplayName = "Unreal Editor Action";
            this.GroupName = "Instant Actions";

            foreach (var action in EditorCatalog.All)
            {
                var parameter = this.AddParameter(action.Id, action.Name, action.Group);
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

            return true;
        }

        protected override Boolean OnUnload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged -= this.OnStatusChanged;
            }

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

            return action.State == StateKind.Play && this.Bridge?.Status.IsPlaying == true ? "Stop" : action.Name;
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
            if (!status.Connected && action.NeedsEditorPlugin(this._version))
            {
                color = IconRenderer.Dim;
            }

            return IconRenderer.Render(icon, color, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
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

                    this._version = bridge.CurrentEngineVersion();
                }

                this.SendShortcut(action);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Running '{action.Id}' failed");
            }
        }

        private void SendShortcut(CatalogAction action)
        {
            var shortcut = action.ShortcutFor(this._version);

            // Respect shortcuts the user changed (or removed) in Unreal's Keyboard Shortcuts settings.
            foreach (var command in (action.UiCommand ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries))
            {
                if (UserKeyBindings.TryGetOverride(this._version, command, out var userShortcut))
                {
                    if (userShortcut == null)
                    {
                        PluginLog.Info($"'{action.Name}' has no shortcut in Unreal (removed by the user); nothing sent.");
                        return;
                    }

                    shortcut = userShortcut;
                    break;
                }
            }

            if (shortcut == null)
            {
                PluginLog.Warning($"'{action.Name}' has no default shortcut in UE {this._version}; install the InstantActions editor plugin to use it.");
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

        private void OnStatusChanged()
        {
            foreach (var action in EditorCatalog.All)
            {
                if (action.State != StateKind.None || action.NeedsEditorPlugin(this._version))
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
