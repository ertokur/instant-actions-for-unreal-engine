namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;

    // The project's levels; the open one is highlighted. The editor asks to save changes before opening another.
    public class LevelsFolder : EditorListFolder
    {
        public LevelsFolder()
            : base("levels", "Levels", "Open a level of the current project. Needs the InstantActions editor plugin.", "map", "No levels")
        {
        }

        private protected override Boolean IsCurrent(ListItem item) =>
            String.Equals(this.Bridge?.Status.Level, item.Id, StringComparison.OrdinalIgnoreCase);
    }

    public class RecentAssetsFolder : EditorListFolder
    {
        public RecentAssetsFolder()
            : base("recent", "Recent Assets", "Open an asset you worked on recently. Needs the InstantActions editor plugin.", "history", "No recent assets")
        {
        }
    }

    // Assets added with "Add to Favorites" and the favorite folders of the Content Browser.
    public class FavoritesFolder : EditorListFolder
    {
        public FavoritesFolder()
            : base("favorites", "Favorites", "Open your favorite assets and Content Browser folders. Needs the InstantActions editor plugin.", "star", "No favorites")
        {
        }

        private protected override String IconOf(ListItem item) =>
            item.Id.StartsWith("folder:", StringComparison.Ordinal) ? "folder" : this.Icon;
    }

    public class LayoutsFolder : EditorListFolder
    {
        public LayoutsFolder()
            : base("layouts", "Window Layouts", "Switch the editor window layout. Needs the InstantActions editor plugin.", "layout-dashboard", "No layouts")
        {
        }
    }

    // The camera bookmarks of the open level, plus a button that saves the current view.
    public class BookmarksFolder : EditorListFolder
    {
        private static readonly ListItem Add = new ListItem("add", "Save View");

        public BookmarksFolder()
            : base("bookmarks", "Camera Bookmarks", "Jump to a camera bookmark or save the current view. Needs the InstantActions editor plugin.", "bookmark", "No bookmarks")
        {
        }

        private protected override IEnumerable<ListItem> ExtraItems => new[] { Add };

        private protected override String LabelOf(ListItem item) =>
            item.Id == Add.Id ? this.Plugin.Localize(item.Name) : $"{this.Plugin.Localize("Bookmark")} {item.Name}";

        private protected override String IconOf(ListItem item) => item.Id == Add.Id ? "bookmark-plus" : this.Icon;
    }
}
