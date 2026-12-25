namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    // The lists of the editor (levels, recent assets, ...) as numbered buttons: "Level 1" shows and opens the first level.
    // Options+ does not offer plugin folders for the Actions Ring, so there the lists are built from these buttons.
    public class EditorListCommand : PluginDynamicCommand
    {
        private const Int32 SlotCount = 8;
        private const String SaveView = "bookmarks.add";
        private const String RecentLevelsSetting = "RecentLevels";
        private const Int32 MaxRecentLevels = 50;

        private static readonly SlotList[] Lists =
        {
            new SlotList("levels", "Levels", "Level", "map", "Open a level of the current project. Needs the InstantActions editor plugin."),
            new SlotList("recent", "Recent Assets", "Recent Asset", "history", "Open an asset you worked on recently. Needs the InstantActions editor plugin."),
            new SlotList("favorites", "Favorites", "Favorite", "star", "Open your favorite assets and Content Browser folders. Needs the InstantActions editor plugin."),
            new SlotList("layouts", "Window Layouts", "Window Layout", "layout-dashboard", "Switch the editor window layout. Needs the InstantActions editor plugin."),
            new SlotList("bookmarks", "Camera Bookmarks", "Bookmark", "bookmark", "Jump to a camera bookmark or save the current view. Needs the InstantActions editor plugin."),
        };

        private readonly Object _recentLock = new Object();
        private List<String> _recentLevels = new List<String>();
        private Boolean _wasConnected;
        private String _shownLevel;

        public EditorListCommand()
            : base()
        {
            this.DisplayName = "Unreal Editor List";
            this.GroupName = "Levels";

            foreach (var list in Lists)
            {
                for (var slot = 1; slot <= SlotCount; slot++)
                {
                    this.AddParameter($"{list.Id}.{slot}", $"{list.Item} {slot}", list.Group).Description = list.Description;
                }
            }

            this.AddParameter(SaveView, "Save View", "Camera Bookmarks").Description = Lists.Last().Description;
        }

        private InstantActionsUnrealPlugin Owner => this.Plugin as InstantActionsUnrealPlugin;

        private UnrealBridge Bridge => this.Owner?.Bridge;

        protected override Boolean OnLoad()
        {
            if (this.Plugin.TryGetPluginSetting(RecentLevelsSetting, out var saved) && !String.IsNullOrEmpty(saved))
            {
                this._recentLevels = saved.Split('|').ToList();
            }

            if (this.Bridge != null)
            {
                this.Bridge.ListsChanged += this.OnListsChanged;
                this.Bridge.StatusChanged += this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged += this.OnLanguageChanged;
            return true;
        }

        protected override Boolean OnUnload()
        {
            if (this.Bridge != null)
            {
                this.Bridge.ListsChanged -= this.OnListsChanged;
                this.Bridge.StatusChanged -= this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter)
        {
            if (actionParameter == SaveView)
            {
                _ = this.Bridge?.TryRunListItemAsync("bookmarks", "add");
            }
            else if (this.TryGetItem(actionParameter, out var list, out _, out var item) && item != null)
            {
                _ = this.Bridge?.TryRunListItemAsync(list.Id, item.Id);
            }
            else if (this.Bridge?.Status.Connected != true)
            {
                this.Owner?.Runner.ShowHint(list?.Group ?? this.DisplayName);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (actionParameter == SaveView)
            {
                return this.Plugin.Localize("Save View");
            }

            if (!this.TryGetItem(actionParameter, out var list, out var slot, out var item))
            {
                return base.GetCommandDisplayName(actionParameter, imageSize);
            }

            var name = this.Plugin.Localize(list.Item);
            return item == null ? $"{name} {slot}" : list.Id == "bookmarks" ? $"{name} {item.Name}" : item.Name;
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var status = this.Bridge?.Status ?? EditorStatus.Disconnected;
            if (!this.TryGetItem(actionParameter, out var list, out _, out var item))
            {
                return status.Connected
                    ? base.GetCommandImage(actionParameter, imageSize)
                    : IconRenderer.Render("bookmark-plus", IconRenderer.Dim, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
            }

            var color = item == null ? IconRenderer.Dim
                : list.Id == "levels" && IsSame(item.Id, status.Level) ? IconRenderer.Active
                : IconRenderer.Normal;
            return color == IconRenderer.Normal
                ? base.GetCommandImage(actionParameter, imageSize)
                : IconRenderer.Render(list.Icon, color, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
        }

        private static Boolean IsSame(String a, String b) => String.Equals(a, b, StringComparison.OrdinalIgnoreCase);

        // False when the parameter is not a slot; item is null for an empty slot.
        private Boolean TryGetItem(String actionParameter, out SlotList list, out Int32 slot, out ListItem item)
        {
            item = null;
            slot = 0;
            var parts = (actionParameter ?? "").Split('.');
            list = Lists.FirstOrDefault(l => l.Id == parts[0]);
            if (list == null || parts.Length != 2 || !Int32.TryParse(parts[1], out slot))
            {
                return false;
            }

            if (this.Bridge?.Status.Connected == true)
            {
                IEnumerable<ListItem> items = this.Bridge.GetList(list.Id);
                item = (list.Id == "levels" ? this.RecentFirst(items) : items).ElementAtOrDefault(slot - 1);
            }

            return true;
        }

        // A project can have far more levels than there are buttons: the ones pinned in the
        // project settings come first (the editor sends them in their order), then the ones opened last.
        private IEnumerable<ListItem> RecentFirst(IEnumerable<ListItem> levels)
        {
            lock (this._recentLock)
            {
                var recent = this._recentLevels.ToList();
                return levels.OrderBy(l => l.Pinned ? -1 : recent.FindIndex(r => IsSame(r, l.Id)) is var i && i >= 0 ? i : Int32.MaxValue).ToList();
            }
        }

        private void OnListsChanged(String list)
        {
            this.Redraw(list);
        }

        private void OnStatusChanged()
        {
            var level = this.Bridge?.Status.Level;
            lock (this._recentLock)
            {
                if (!String.IsNullOrEmpty(level) && !level.StartsWith("/Temp/", StringComparison.Ordinal)
                    && !IsSame(this._recentLevels.FirstOrDefault(), level))
                {
                    this._recentLevels.RemoveAll(l => IsSame(l, level));
                    this._recentLevels.Insert(0, level);
                    this._recentLevels = this._recentLevels.Take(MaxRecentLevels).ToList();
                    this.Plugin.SetPluginSetting(RecentLevelsSetting, String.Join("|", this._recentLevels), false);
                }
            }

            var connected = this.Bridge?.Status.Connected == true;
            if (connected != this._wasConnected)
            {
                this._wasConnected = connected;
                this.ActionImageChanged();
            }
            else if (level != this._shownLevel)
            {
                this.Redraw("levels");
            }

            this._shownLevel = level;
        }

        private void Redraw(String list)
        {
            for (var slot = 1; slot <= SlotCount; slot++)
            {
                this.ActionImageChanged($"{list}.{slot}");
            }
        }

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        private sealed record SlotList(String Id, String Group, String Item, String Icon, String Description);
    }
}
