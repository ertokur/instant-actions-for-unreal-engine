namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;
    using System.Linq;

    // Your own actions from the InstantActions editor plugin (project settings, C++ and Blueprint),
    // one parameter each. The standard editor actions live in EditorActionCommand.
    public class UnrealActionCommand : PluginDynamicCommand
    {
        private readonly ConcurrentDictionary<String, BitmapImage> _icons = new ConcurrentDictionary<String, BitmapImage>();
        private readonly Object _rebuildLock = new Object();

        public UnrealActionCommand()
            : base()
        {
            this.DisplayName = "Custom Action";
            this.GroupName = "Instant Actions";
        }

        private UnrealBridge Bridge => (this.Plugin as InstantActionsUnrealPlugin)?.Bridge;

        protected override Boolean OnLoad()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.ActionsChanged += this.RebuildParameters;
            }

            this.RebuildParameters();
            return true;
        }

        protected override Boolean OnUnload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.ActionsChanged -= this.RebuildParameters;
            }

            return true;
        }

        protected override void RunCommand(String actionParameter) => this.Bridge?.Run(actionParameter);

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            var bridge = this.Bridge;
            return bridge != null && bridge.TryGetAction(actionParameter, out var action) ? action.Name : actionParameter;
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var bridge = this.Bridge;
            if (bridge == null || !bridge.TryGetAction(actionParameter, out var action))
            {
                return base.GetCommandImage(actionParameter, imageSize);
            }

            var custom = String.IsNullOrEmpty(action.Icon) ? null : this._icons.GetOrAdd(action.Icon, LoadIcon);
            return custom ?? IconRenderer.Render("bolt", bridge.Status.Connected ? IconRenderer.Normal : IconRenderer.Dim, imageSize);
        }

        private static BitmapImage LoadIcon(String path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return null;
                }

                return path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)
                    ? BitmapImage.FromSvg(File.ReadAllText(path))
                    : BitmapImage.FromFile(path);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Cannot load icon {path}");
                return null;
            }
        }

        private void RebuildParameters()
        {
            var bridge = this.Bridge;
            if (bridge == null)
            {
                return;
            }

            lock (this._rebuildLock)
            {
                this._icons.Clear();
                this.RemoveAllParameters();
                // "ue.*" built-ins of the editor plugin are part of the EditorActionCommand catalog.
                foreach (var action in bridge.GetActions().Where(a => !a.Id.StartsWith("ue.", StringComparison.Ordinal)))
                {
                    this.AddParameter(action.Id, action.Name, String.IsNullOrEmpty(action.Group) ? this.Plugin.Localize("Custom") : action.Group);
                }

                this.ParametersChanged();
                PluginLog.Info($"Published {this.GetParameters().Length} custom Unreal actions to Logi Options+");
            }
        }
    }
}
