namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    // One action as reported by the Unreal plugin ("list" command).
    internal sealed class UnrealAction
    {
        [JsonPropertyName("id")]
        public String Id { get; set; }

        [JsonPropertyName("name")]
        public String Name { get; set; }

        [JsonPropertyName("group")]
        public String Group { get; set; }

        [JsonPropertyName("description")]
        public String Description { get; set; }

        [JsonPropertyName("icon")]
        public String Icon { get; set; }

        public Boolean SameAs(UnrealAction other) =>
            other != null && this.Id == other.Id && this.Name == other.Name && this.Group == other.Group
            && this.Description == other.Description && this.Icon == other.Icon;
    }

    // Built-in Unreal actions, known before Unreal has ever been started so they can be assigned right away.
    // Must match InstantActionsBuiltIns.cpp.
    internal static class BuiltInActions
    {
        public static IReadOnlyList<UnrealAction> All { get; } = new[]
        {
            Make("ue.play.toggle", "Play / Stop", "Play"),
            Make("ue.play.simulate", "Simulate / Stop", "Play"),
            Make("ue.play.pause", "Pause / Resume PIE", "Play"),
            Make("ue.edit.save_all", "Save All", "Editing"),
            Make("ue.edit.undo", "Undo", "Editing"),
            Make("ue.edit.redo", "Redo", "Editing"),
            Make("ue.viewport.focus", "Focus Selection", "Viewport"),
            Make("ue.viewport.game_view", "Toggle Game View", "Viewport"),
            Make("ue.viewport.translate", "Move Tool", "Viewport"),
            Make("ue.viewport.rotate", "Rotate Tool", "Viewport"),
            Make("ue.viewport.scale", "Scale Tool", "Viewport"),
            Make("ue.viewport.screenshot", "High-Res Screenshot", "Viewport"),
            Make("ue.tools.live_coding", "Live Coding Compile", "Tools"),
            Make("ue.tools.stat_fps", "Stat FPS", "Tools"),
            Make("ue.tools.stat_unit", "Stat Unit", "Tools"),
            Make("ue.tools.output_log", "Output Log", "Tools"),
            Make("ue.tools.content_browser", "Content Browser", "Tools"),
            Make("ue.tools.project_settings", "Instant Actions Settings", "Tools"),
        };

        private static UnrealAction Make(String id, String name, String group) =>
            new UnrealAction { Id = id, Name = name, Group = "Built-in###" + group, Description = "", Icon = "" };
    }
}
