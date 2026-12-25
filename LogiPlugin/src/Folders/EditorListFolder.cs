namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;

    // A folder filled from a list the InstantActions editor plugin reports. Ids are paths, and '/' is a
    // separator in Options+ action names, so the buttons are keyed by a hash of the id.
    // Options+ offers such folders only for keypads; on the Actions Ring EditorListCommand takes their place.
    public abstract class EditorListFolder : PluginDynamicFolder
    {
        private const String NoneKey = "none";

        private readonly String _list;
        private readonly String _emptyText;
        private Dictionary<String, ListItem> _items = new Dictionary<String, ListItem>();

        private protected EditorListFolder(String list, String displayName, String description, String icon, String emptyText)
        {
            this._list = list;
            this._emptyText = emptyText;
            this.Icon = icon;
            this.DisplayName = displayName;
            this.Description = description;
            this.GroupName = "Folders";
        }

        private protected String Icon { get; }

        private protected UnrealBridge Bridge => (this.Plugin as InstantActionsUnrealPlugin)?.Bridge;

        public override Boolean Load()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.ListsChanged += this.OnListsChanged;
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
                bridge.ListsChanged -= this.OnListsChanged;
                bridge.StatusChanged -= this.OnStatusChanged;
            }

            return true;
        }

        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType deviceType) => PluginDynamicFolderNavigation.ButtonArea;

        public override String GetButtonDisplayName(PluginImageSize imageSize) => this.Plugin.Localize(this.DisplayName);

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => IconRenderer.Render(this.Icon, IconRenderer.Normal, imageSize);

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType deviceType) =>
            this._items.Count > 0
                ? this._items.Keys.Select(this.CreateCommandName).ToArray()
                : new[] { this.CreateCommandName(NoneKey) };

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize) =>
            this._items.TryGetValue(actionParameter, out var item)
                ? this.LabelOf(item)
                : this.Plugin.Localize(this.Bridge?.Status.Connected == true ? this._emptyText : "Editor plugin needed");

        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize) =>
            this._items.TryGetValue(actionParameter, out var item)
                ? IconRenderer.Render(this.IconOf(item), this.IsCurrent(item) ? IconRenderer.Active : IconRenderer.Normal, imageSize)
                : IconRenderer.Render(this.Bridge?.Status.Connected == true ? this.Icon : "plug-x", IconRenderer.Dim, imageSize);

        public override void RunCommand(String actionParameter)
        {
            if (this._items.TryGetValue(actionParameter, out var item))
            {
                _ = this.Bridge?.TryRunListItemAsync(this._list, item.Id);
            }
        }

        private protected virtual IEnumerable<ListItem> ExtraItems => Array.Empty<ListItem>();

        private protected virtual String LabelOf(ListItem item) => item.Name;

        private protected virtual String IconOf(ListItem item) => this.Icon;

        private protected virtual Boolean IsCurrent(ListItem item) => false;

        private void OnListsChanged(String list)
        {
            if (list == this._list)
            {
                this.Rebuild();
                this.ButtonActionNamesChanged();
            }
        }

        private void OnStatusChanged()
        {
            foreach (var key in this._items.Keys.Append(NoneKey))
            {
                this.CommandImageChanged(key);
            }
        }

        private void Rebuild()
        {
            var items = this.Bridge?.GetList(this._list) ?? Array.Empty<ListItem>();
            this._items = items.Concat(this.Bridge?.HasLists == true ? this.ExtraItems : Array.Empty<ListItem>())
                .GroupBy(Key).ToDictionary(g => g.Key, g => g.First());
        }

        private static String Key(ListItem item) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(item.Id)), 0, 6).ToLowerInvariant();
    }
}
