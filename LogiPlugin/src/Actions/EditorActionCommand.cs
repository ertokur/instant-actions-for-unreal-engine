namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;

    // The standard Unreal Editor actions (EditorCatalog), one parameter per action.
    //
    // Hybrid execution:
    //  * InstantActions editor plugin reachable -> the editor command runs through the editor API
    //    (works while the editor is in the background, buttons show live state);
    //  * otherwise -> the default keyboard shortcut of the running engine version is sent.
    public class EditorActionCommand : PluginDynamicCommand
    {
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

        private ActionRunner Runner => (this.Plugin as InstantActionsUnrealPlugin)?.Runner;

        protected override Boolean OnLoad()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged += this.OnStatusChanged;
                this.Runner.RefreshVersion();
                this.Runner.VersionChanged += this.OnVersionChanged;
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
                this.Runner.VersionChanged -= this.OnVersionChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter)
        {
            if (EditorCatalog.TryGet(actionParameter, out var action))
            {
                _ = this.Runner?.RunAsync(action);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (!EditorCatalog.TryGet(actionParameter, out var action))
            {
                return actionParameter;
            }

            var status = this.Bridge?.Status ?? EditorStatus.Disconnected;
            return action.State switch
            {
                StateKind.Play when status.IsPlaying => this.Plugin.Localize("Stop"),
                StateKind.Errors when status.Connected => $"{this.Plugin.Localize("Errors")}: {status.Errors}",
                StateKind.CompileResult when status.Compiling => this.Plugin.Localize("Compiling..."),
                StateKind.CompileResult when status.Compile == "succeeded" => this.Plugin.Localize("Compiled"),
                StateKind.CompileResult when status.Compile == "failed" => this.Plugin.Localize("Compile Failed"),
                _ => this.Plugin.Localize(action.Name),
            };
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
            var badge = 0;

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
                case StateKind.CompileResult when status.Compiling:
                    icon = "progress";
                    color = IconRenderer.Warning;
                    break;
                case StateKind.CompileResult when status.Compile == "succeeded":
                    color = IconRenderer.Success;
                    break;
                case StateKind.CompileResult when status.Compile == "failed":
                    icon = "circle-x";
                    color = IconRenderer.Danger;
                    break;
                case StateKind.Errors when status.Errors > 0:
                    color = IconRenderer.Danger;
                    badge = status.Errors;
                    break;
                case StateKind.Checked when status.IsChecked(action.UiCommand):
                    color = IconRenderer.Active;
                    break;
            }

            // Grey when it can neither reach the editor plugin nor fall back to a shortcut.
            if (!status.Connected && this.Runner?.ResolveShortcut(action) == null)
            {
                color = IconRenderer.Dim;
            }

            // Without a state to show, Options+ draws the symbol from package/actionsymbols itself,
            // in the colours of its current theme, like the standard actions.
            return color == IconRenderer.Normal
                ? base.GetCommandImage(actionParameter, imageSize)
                : IconRenderer.Render(icon, color, imageSize, badge) ?? base.GetCommandImage(actionParameter, imageSize);
        }

        private void OnVersionChanged() => this.ActionImageChanged();

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        private void OnStatusChanged()
        {
            var version = this.Runner?.Version ?? EngineVersion.Default;
            foreach (var action in EditorCatalog.All)
            {
                if (action.State != StateKind.None || action.ShortcutFor(version) == null)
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
