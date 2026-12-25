namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    // One dial action. Exactly one way to turn it is set:
    //  * Decrease / Increase: catalog actions run once per tick;
    //  * Cycle:   catalog actions the dial steps through;
    //  * ApiDial: a value only the editor plugin can change.
    // ValueKey: the value of the editor status shown next to the dial.
    internal sealed record Dial(
        String Id,
        String Name,
        String Icon,
        String Description,
        String Decrease = null,
        String Increase = null,
        IReadOnlyList<String> Cycle = null,
        String ApiDial = null,
        String ValueKey = null);

    internal static class DialCatalog
    {
        public static IReadOnlyList<Dial> All { get; } = new[]
        {
            new Dial("dial.undo_redo", "Undo / Redo", "arrow-back-up", "Turn left to undo, right to redo.", "edit.undo", "edit.redo"),
            new Dial("dial.tool", "Gizmo Tool", "arrows-move", "Switch between Move, Rotate and Scale.", Cycle: new[] { "tool.move", "tool.rotate", "tool.scale" }),
            new Dial("dial.grid", "Grid Size", "grid-4x4", "Change the position grid size.", "grid.decrease", "grid.increase", ValueKey: "grid"),
            new Dial("dial.rotation_grid", "Rotation Grid", "rotate-2", "Change the rotation snap angle.", "grid.rotation_decrease", "grid.rotation_increase", ValueKey: "rotationGrid"),
            new Dial("dial.gizmo_size", "Gizmo Size", "zoom-in", "Change the size of the transform gizmo.", "gizmo.smaller", "gizmo.bigger"),
            new Dial("dial.camera_speed", "Camera Speed", "brand-speedtest", "Change the viewport camera speed. Needs the InstantActions editor plugin.", ApiDial: "cameraSpeed", ValueKey: "cameraSpeed"),
            new Dial("dial.bookmarks", "Camera Bookmarks", "bookmark", "Fly through the saved camera bookmarks. Needs the InstantActions editor plugin.", ApiDial: "bookmark", ValueKey: "bookmark"),
            new Dial("dial.view_mode", "View Mode", "sun", "Step through the viewport view modes.", Cycle: new[] { "mode.wireframe", "mode.unlit", "mode.lit", "mode.detail_lighting", "mode.lighting_only", "mode.light_complexity", "mode.shader_complexity" }),
            new Dial("dial.view_angle", "View Angle", "perspective", "Step through perspective, top, front and side views.", Cycle: new[] { "cam.perspective", "cam.top", "cam.front", "cam.right", "cam.back", "cam.left", "cam.bottom" }),
        };

        private static readonly Dictionary<String, Dial> ById = All.ToDictionary(d => d.Id);

        public static Boolean TryGet(String id, out Dial dial) => ById.TryGetValue(id ?? "", out dial);
    }
}
