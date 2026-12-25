namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;

    // A folder with the project's levels (from the InstantActions editor plugin). The open level is
    // highlighted; pressing a level opens it (the editor asks to save changes first).
    public class LevelsFolder : PluginDynamicFolder
    {
        private const String NoneKey = "none";
        private Dictionary<String, LevelInfo> _items = new Dictionary<String, LevelInfo>();

        public LevelsFolder()
        {
            this.DisplayName = "Levels";
            this.GroupName = "Instant Actions";
            this.Description = "Open a level of the current project. Needs the InstantActions editor plugin.";
        }

        private UnrealBridge Bridge => (this.Plugin as InstantActionsUnrealPlugin)?.Bridge;

        public override Boolean Load()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.LevelsChanged += this.OnLevelsChanged;
                bridge.StatusChanged += this.OnStatusChanged;
            }

            this.Rebuild();
            return true;
        }

        public override Boolean Unload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.LevelsChanged -= this.OnLevelsChanged;
                bridge.StatusChanged -= this.OnStatusChanged;
            }

            return true;
        }

        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType deviceType) => PluginDynamicFolderNavigation.ButtonArea;

        public override String GetButtonDisplayName(PluginImageSize imageSize) => this.Plugin.Localize("Levels");

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => IconRenderer.Render("map", IconRenderer.Normal, imageSize);

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType deviceType) =>
            this._items.Count > 0
                ? this._items.Keys.Select(this.CreateCommandName)
                : new[] { this.CreateCommandName(NoneKey) };

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (this._items.TryGetValue(actionParameter, out var level))
            {
                return level.Name;
            }

            return this.Plugin.Localize(this.Bridge?.Status.Connected == true ? "No levels" : "Editor plugin needed");
        }

        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (!this._items.TryGetValue(actionParameter, out var level))
            {
                return IconRenderer.Render("plug-x", IconRenderer.Dim, imageSize);
            }

            var current = String.Equals(this.Bridge?.Status.Level, level.Path, StringComparison.OrdinalIgnoreCase);
            return IconRenderer.Render("map", current ? IconRenderer.Active : IconRenderer.Normal, imageSize);
        }

        public override void RunCommand(String actionParameter)
        {
            if (this._items.TryGetValue(actionParameter, out var level))
            {
                _ = this.Bridge?.TryOpenLevelAsync(level.Path);
            }
        }

        private void OnLevelsChanged()
        {
            this.Rebuild();
            this.ButtonActionNamesChanged();
        }

        private void OnStatusChanged()
        {
            foreach (var key in this._items.Keys)
            {
                this.CommandImageChanged(key);
            }
        }

        private void Rebuild()
        {
            var levels = this.Bridge?.Levels ?? Array.Empty<LevelInfo>();
            this._items = levels.GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        }

        // Level paths contain '/', which Options+ uses in action names, so buttons are keyed by a hash.
        private static String Key(LevelInfo level) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(level.Path)), 0, 6).ToLowerInvariant();
    }
}
