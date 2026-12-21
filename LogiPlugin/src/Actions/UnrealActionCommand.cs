namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.IO;

    // One dynamic command whose parameters are the Unreal actions. Each parameter shows up in
    // Logi Options+ as a separate action (grouped by its folder) that can be dropped on the Actions Ring.
    public class UnrealActionCommand : PluginDynamicCommand
    {
        private readonly ConcurrentDictionary<String, BitmapImage> _icons = new ConcurrentDictionary<String, BitmapImage>();
        private readonly Object _rebuildLock = new Object();

        public UnrealActionCommand()
            : base()
        {
            this.DisplayName = "Instant Action";
            this.GroupName = "Instant Actions";
            PluginLog.Info("UnrealActionCommand created");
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
            if (bridge == null || !bridge.TryGetAction(actionParameter, out var action) || String.IsNullOrEmpty(action.Icon))
            {
                return base.GetCommandImage(actionParameter, imageSize);
            }

            return this._icons.GetOrAdd(action.Icon, LoadIcon) ?? base.GetCommandImage(actionParameter, imageSize);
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
                foreach (var action in bridge.GetActions())
                {
                    this.AddParameter(action.Id, action.Name, String.IsNullOrEmpty(action.Group) ? "Custom" : action.Group);
                }

                this.ParametersChanged();
                PluginLog.Info($"Published {this.GetParameters().Length} Unreal actions to Logi Options+");
            }
        }
    }
}
