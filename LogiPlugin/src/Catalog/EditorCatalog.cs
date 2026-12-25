namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    // How a button reflects live editor state (needs the InstantActions editor plugin).
    internal enum StateKind
    {
        None,
        Checked, // highlighted while the editor command is checked (view mode, gizmo tool, toggles)
        Play,    // Play turns into Stop while a PIE/SIE session runs
        Pause,   // highlighted while PIE is paused
        Compile, // highlighted while Live Coding compiles
        CompileResult, // compiling / compiled / failed
        Errors,  // number of errors in the log
    }

    // One standard Unreal Editor action.
    //  * UiCommand: editor command "Context.Name" (alternatives "A|B") run through the editor plugin.
    //  * ApiId:     an editor plugin action id for things that have no editor command.
    //  * Key4 / Key5 / Key58: default shortcut in UE 4.27 / UE 5.0-5.7 / UE 5.8+ ("-" = none,
    //    Key58 null = same as Key5). Taken from the engine sources (UI_COMMAND default chords).
    //    Used when the editor plugin is not installed.
    internal sealed record CatalogAction(
        String Id,
        String Name,
        String Group,
        String Icon,
        String UiCommand,
        String Key4,
        String Key5,
        String Key58 = null,
        StateKind State = StateKind.None,
        String ApiId = null,
        String Description = null)
    {
        public String ShortcutFor(EngineVersion version)
        {
            if (OperatingSystem.IsMacOS() && EditorCatalog.MacShortcuts.TryGetValue(this.Id, out var mac))
            {
                return IsNone(mac) ? null
                    : version.Major <= 4 && this.Id == "edit.duplicate" ? "MacCtrl+W"
                    : mac;
            }

            var key = version.Major <= 4 ? this.Key4
                : version.IsAtLeast(5, 8) ? (this.Key58 ?? this.Key5)
                : this.Key5;
            return IsNone(key) ? null : key;
        }

        // Actions without a default shortcut in any engine version are listed apart from the others.
        public String DisplayGroup => IsNone(this.Key4) && IsNone(this.Key5) && IsNone(this.Key58) ? $"{this.Group} (UE plugin)" : this.Group;

        private static Boolean IsNone(String key) => String.IsNullOrEmpty(key) || key == "-";
    }

    internal static class EditorCatalog
    {
        private const String Play = "Play";
        private const String File = "File";
        private const String Edit = "Edit";
        private const String Actors = "Actors";
        private const String Viewport = "Viewport";
        private const String Camera = "Camera";
        private const String ViewModes = "View Modes";
        private const String Transform = "Transform";
        private const String Modes = "Editor Modes";
        private const String Blueprint = "Blueprint";
        private const String Tools = "Tools";

        public static IReadOnlyList<CatalogAction> All { get; } = new[]
        {
            // --- Play (PIE) ---
            new CatalogAction("play.toggle", "Play / Stop", Play, "player-play", "PlayWorld.RepeatLastPlay", "Alt+P", "Alt+P", State: StateKind.Play),
            new CatalogAction("play.simulate", "Simulate", Play, "player-track-next", "PlayWorld.Simulate", "Alt+S", "Alt+S"),
            new CatalogAction("play.stop", "Stop", Play, "player-stop", "PlayWorld.StopPlaySession", "Esc", "Esc"),
            new CatalogAction("play.pause", "Pause / Resume", Play, "player-pause", "PlayWorld.TogglePlayPauseOfPlaySession", "Pause", "Pause", State: StateKind.Pause),
            new CatalogAction("play.eject", "Possess / Eject", Play, "user-share", "PlayWorld.PossessEjectPlayer", "F8", "F8"),
            new CatalogAction("play.mouse", "Mouse Control", Play, "mouse", "PlayWorld.GetMouseControl", "Shift+F1", "Shift+F1"),
            new CatalogAction("play.from_here", "Play From Here", Play, "map-pin", "LevelEditor.PlayFromHere", "-", "-", "Alt+Shift+P"),
            new CatalogAction("play.new_window", "Play in New Window", Play, "app-window", "PlayWorld.PlayInEditorFloating", "-", "-"),
            new CatalogAction("play.standalone", "Play Standalone Game", Play, "device-desktop", "PlayWorld.PlayInNewProcess", "-", "-"),
            new CatalogAction("play.vr", "VR Preview", Play, "badge-vr", "PlayWorld.PlayInVR", "-", "-"),
            new CatalogAction("play.frame_advance", "Frame Advance", Play, "player-skip-forward", "PlayWorld.SingleFrameAdvance", "-", "-"),
            new CatalogAction("play.keep_changes", "Keep Simulation Changes", Play, "checklist", "LevelEditor.KeepSimulationChanges", "K", "K"),

            // --- File ---
            new CatalogAction("file.save", "Save Current Level", File, "device-floppy", "LevelEditor.Save", "Ctrl+S", "Ctrl+S"),
            new CatalogAction("file.save_all", "Save All", File, "files", "MainFrame.SaveAll", "Ctrl+Shift+S", "Ctrl+Shift+S"),
            new CatalogAction("file.save_as", "Save Current As", File, "file-export", "LevelEditor.SaveAs", "Ctrl+Alt+S", "Ctrl+Alt+S"),
            new CatalogAction("file.new_level", "New Level", File, "file-plus", "LevelEditor.NewLevel", "Ctrl+N", "Ctrl+N"),
            new CatalogAction("file.open_level", "Open Level", File, "folder-open", "LevelEditor.OpenLevel|SystemWideCommands.OpenLevel", "Ctrl+O", "Ctrl+O"),
            new CatalogAction("file.open_asset", "Open Asset", File, "search", "SystemWideCommands.SummonOpenAssetDialog", "Ctrl+P", "Ctrl+P"),
            new CatalogAction("file.choose_save", "Choose Files to Save", File, "copy-check", "MainFrame.ChooseFilesToSave", "-", "Ctrl+Alt+Shift+S"),

            new CatalogAction("file.toggle_favorite", "Add to Favorites", File, "star", null, "-", "-", ApiId: "ue.assets.toggle_favorite", Description: "Adds the assets selected in the Content Browser to the Favorites folder, or removes them. Needs the InstantActions editor plugin."),

            // --- Edit ---
            new CatalogAction("edit.undo", "Undo", Edit, "arrow-back-up", "GenericCommands.Undo", "Ctrl+Z", "Ctrl+Z"),
            new CatalogAction("edit.redo", "Redo", Edit, "arrow-forward-up", "GenericCommands.Redo", "Ctrl+Y", "Ctrl+Y"),
            new CatalogAction("edit.cut", "Cut", Edit, "cut", "GenericCommands.Cut", "Ctrl+X", "Ctrl+X"),
            new CatalogAction("edit.copy", "Copy", Edit, "copy", "GenericCommands.Copy", "Ctrl+C", "Ctrl+C"),
            new CatalogAction("edit.paste", "Paste", Edit, "clipboard", "GenericCommands.Paste", "Ctrl+V", "Ctrl+V"),
            new CatalogAction("edit.duplicate", "Duplicate", Edit, "copy-plus", "GenericCommands.Duplicate", "Ctrl+W", "Ctrl+D"),
            new CatalogAction("edit.delete", "Delete", Edit, "trash", "GenericCommands.Delete", "Delete", "Delete"),
            new CatalogAction("edit.rename", "Rename", Edit, "pencil", "GenericCommands.Rename", "F2", "F2"),
            new CatalogAction("edit.select_all", "Select All", Edit, "select-all", "GenericCommands.SelectAll", "Ctrl+A", "Ctrl+A"),
            new CatalogAction("edit.select_none", "Unselect All", Edit, "square-off", "LevelEditor.SelectNone", "Esc", "Esc"),

            // --- Actors ---
            new CatalogAction("actor.group", "Group", Actors, "box-multiple", "LevelEditor.RegroupActors", "Ctrl+G", "Ctrl+G"),
            new CatalogAction("actor.ungroup", "Ungroup", Actors, "box", "LevelEditor.UngroupActors", "Shift+G", "Shift+G"),
            new CatalogAction("actor.hide", "Hide Selected", Actors, "eye-off", "LevelEditor.HideSelected", "H", "H", "-"),
            new CatalogAction("actor.show_selected", "Show Selected", Actors, "eye", "LevelEditor.ShowSelected", "Shift+H", "Shift+H", "-"),
            new CatalogAction("actor.show_all", "Show All", Actors, "eye-check", "LevelEditor.ShowAll", "Ctrl+H", "Ctrl+H"),
            new CatalogAction("actor.select_class", "Select All of Same Class", Actors, "category", "LevelEditor.SelectAllActorsOfSameClass", "Ctrl+Shift+A", "Ctrl+Shift+A"),
            new CatalogAction("actor.select_children", "Select Immediate Children", Actors, "hierarchy", "LevelEditor.SelectImmediateChildren", "Ctrl+Alt+D", "Ctrl+Alt+D"),
            new CatalogAction("actor.snap_floor", "Snap to Floor", Actors, "arrow-bar-to-down", "LevelEditor.SnapToFloor", "End", "End"),
            new CatalogAction("actor.snap_pivot_floor", "Snap Pivot to Floor", Actors, "arrow-down-circle", "LevelEditor.SnapPivotToFloor", "Alt+End", "Alt+End"),
            new CatalogAction("actor.attach", "Attach Selected", Actors, "link", "LevelEditor.AttachSelectedActors", "Alt+B", "Alt+B"),
            new CatalogAction("actor.find_in_cb", "Find in Content Browser", Actors, "folder-search", "SystemWideCommands.FindInContentBrowser", "Ctrl+B", "Ctrl+B"),
            new CatalogAction("actor.details", "Actor Details", Actors, "list-details", "LevelEditor.ShowSelectedDetails", "F4", "F4"),
            new CatalogAction("actor.edit_asset", "Edit Asset", Actors, "edit", "LevelEditor.EditAsset", "Ctrl+E", "Ctrl+E"),
            new CatalogAction("actor.attach_interactive", "Attach Interactive", Actors, "paperclip", "LevelEditor.AttachActorIteractive", "Alt+A", "Alt+A"),
            new CatalogAction("actor.detach", "Detach", Actors, "unlink", "LevelEditor.DetachFromParent", "-", "-"),
            new CatalogAction("actor.snap_origin_grid", "Snap Origin to Grid", Actors, "grid-pattern", "LevelEditor.SnapOriginToGrid", "Ctrl+End", "Ctrl+End"),
            new CatalogAction("actor.snap_bottom_floor", "Snap Bottom to Floor", Actors, "arrow-bar-down", "LevelEditor.SnapBottomCenterBoundsToFloor", "Shift+End", "Shift+End"),
            new CatalogAction("actor.select_descendants", "Select All Descendants", Actors, "sitemap", "LevelEditor.SelectAllDescendants", "Ctrl+Shift+D", "Ctrl+Shift+D"),
            new CatalogAction("actor.select_same_mesh", "Select Same Static Mesh", Actors, "stack-2", "LevelEditor.SelectStaticMeshesAllClasses", "Shift+E", "Shift+E"),
            new CatalogAction("actor.select_same_material", "Select Same Material", Actors, "palette", "LevelEditor.SelectAllWithSameMaterial", "-", "-"),
            new CatalogAction("actor.invert_selection", "Invert Selection", Actors, "switch-3", "LevelEditor.InvertSelection", "-", "-"),
            new CatalogAction("actor.group_selection", "Allow Group Selection", Actors, "users-group", "LevelEditor.AllowGroupSelection", "Ctrl+Shift+G", "Ctrl+Shift+G", State: StateKind.Checked),
            new CatalogAction("actor.translucent_selection", "Translucent Selection", Actors, "droplet-half", "LevelEditor.AllowTranslucentSelection", "T", "T", State: StateKind.Checked),
            new CatalogAction("actor.show_only_selected", "Show Only Selected", Actors, "eye-pin", "LevelEditor.ShowSelectedOnly", "-", "-"),
            new CatalogAction("actor.reference_viewer", "Reference Viewer", Actors, "schema", "LevelEditor.OpenActorInReferenceViewer", "-", "Alt+Shift+R"),
            new CatalogAction("actor.camera_to_object", "Move Camera to Object", Actors, "camera-pin", "LevelEditor.SnapCameraToObject", "-", "-"),
            new CatalogAction("actor.object_to_camera", "Move Object to Camera", Actors, "camera-plus", "LevelEditor.SnapObjectToCamera", "-", "-"),
            new CatalogAction("actor.reset_pivot", "Reset Pivot Offset", Actors, "crosshair", "LevelEditor.ResetPrePivot", "-", "-"),
            new CatalogAction("actor.convert_blueprint", "Convert to Blueprint", Actors, "puzzle", "LevelEditor.ConvertSelectionToBlueprint", "-", "-"),

            // --- Viewport ---
            new CatalogAction("view.focus", "Focus Selected", Viewport, "focus-centered", "EditorViewport.FocusViewportToSelection", "F", "F"),
            new CatalogAction("view.focus_all", "Focus in All Viewports", Viewport, "focus-2", "EditorViewport.FocusAllViewportsToSelection|LevelEditor.FocusAllViewportsToSelection", "Shift+F", "Shift+F"),
            new CatalogAction("view.focus_clip", "Focus and Clip", Viewport, "focus", "EditorViewport.FocusAndClipViewportToSelection", "-", "-", "Ctrl+Alt+F"),
            new CatalogAction("view.game_view", "Game View", Viewport, "device-gamepad-2", "LevelViewport.ToggleGameView", "G", "G", State: StateKind.Checked),
            new CatalogAction("view.immersive", "Immersive Mode", Viewport, "arrows-maximize", "LevelViewport.ToggleImmersive", "F11", "F11", State: StateKind.Checked),
            new CatalogAction("view.realtime", "Realtime", Viewport, "clock-play", "EditorViewport.ToggleRealTime", "Ctrl+R", "Ctrl+R", State: StateKind.Checked),
            new CatalogAction("view.fps", "Show FPS", Viewport, "gauge", "EditorViewport.ToggleFPS", "Ctrl+Shift+H", "Ctrl+Shift+H", State: StateKind.Checked),
            new CatalogAction("view.stats", "Show Stats", Viewport, "chart-bar", "EditorViewport.ToggleStats", "Shift+L", "Shift+L", State: StateKind.Checked),
            new CatalogAction("view.screen_capture", "Screen Capture", Viewport, "camera", "EditorViewport.ScreenCapture", "F9", "F9"),
            new CatalogAction("view.highres_shot", "High-Res Screenshot", Viewport, "photo", null, "-", "-", ApiId: "ue.viewport.screenshot"),
            new CatalogAction("view.maximize", "Maximize Viewport", Viewport, "arrows-diagonal-2", "LevelViewport.ToggleMaximize", "-", "-", State: StateKind.Checked),
            new CatalogAction("view.toolbar", "Viewport Toolbar", Viewport, "layout-navbar", "LevelViewport.ToggleViewportToolbar", "Ctrl+Shift+T", "Ctrl+Shift+T", State: StateKind.Checked),

            // --- Camera ---
            new CatalogAction("cam.perspective", "Perspective", Camera, "perspective", "EditorViewport.Perspective", "Alt+G", "Alt+G", State: StateKind.Checked),
            new CatalogAction("cam.front", "Front", Camera, "arrow-big-up", "EditorViewport.Front", "Alt+H", "Alt+H", State: StateKind.Checked),
            new CatalogAction("cam.back", "Back", Camera, "arrow-big-down", "EditorViewport.Back", "Alt+Shift+H", "Alt+Shift+H", State: StateKind.Checked),
            new CatalogAction("cam.top", "Top", Camera, "arrow-big-down-lines", "EditorViewport.Top", "Alt+J", "Alt+J", State: StateKind.Checked),
            new CatalogAction("cam.bottom", "Bottom", Camera, "arrow-big-up-lines", "EditorViewport.Bottom", "Alt+Shift+J", "Alt+Shift+J", State: StateKind.Checked),
            new CatalogAction("cam.left", "Left", Camera, "arrow-big-right", "EditorViewport.Left", "Alt+K", "Alt+K", State: StateKind.Checked),
            new CatalogAction("cam.right", "Right", Camera, "arrow-big-left", "EditorViewport.Right", "Alt+Shift+K", "Alt+Shift+K", State: StateKind.Checked),
            new CatalogAction("cam.pilot", "Pilot Actor", Camera, "plane", "LevelViewport.PilotSelectedActor", "Ctrl+Shift+P", "Ctrl+Shift+P"),
            new CatalogAction("cam.pilot_view", "Pilot Camera View", Camera, "video", "LevelViewport.ToggleActorPilotCameraView", "Ctrl+Shift+C", "Ctrl+Shift+C", State: StateKind.Checked),
            new CatalogAction("cam.bookmark_1", "Go to Bookmark 1", Camera, "circle-number-1", "LevelViewport.JumpToBookmark1", "1", "1"),
            new CatalogAction("cam.bookmark_2", "Go to Bookmark 2", Camera, "circle-number-2", "LevelViewport.JumpToBookmark2", "2", "2"),
            new CatalogAction("cam.bookmark_3", "Go to Bookmark 3", Camera, "circle-number-3", "LevelViewport.JumpToBookmark3", "3", "3"),
            new CatalogAction("cam.set_bookmark_1", "Set Bookmark 1", Camera, "square-rounded-number-1", "LevelViewport.SetBookmark1", "Ctrl+1", "Ctrl+1"),
            new CatalogAction("cam.set_bookmark_2", "Set Bookmark 2", Camera, "square-rounded-number-2", "LevelViewport.SetBookmark2", "Ctrl+2", "Ctrl+2"),
            new CatalogAction("cam.set_bookmark_3", "Set Bookmark 3", Camera, "square-rounded-number-3", "LevelViewport.SetBookmark3", "Ctrl+3", "Ctrl+3"),

            // --- View modes ---
            new CatalogAction("mode.lit", "Lit", ViewModes, "sun", "EditorViewport.LitMode", "Alt+4", "Alt+4", State: StateKind.Checked),
            new CatalogAction("mode.unlit", "Unlit", ViewModes, "sun-off", "EditorViewport.UnlitMode", "Alt+3", "Alt+3", State: StateKind.Checked),
            new CatalogAction("mode.wireframe", "Wireframe", ViewModes, "box-model-2", "EditorViewport.WireframeMode", "Alt+2", "Alt+2", State: StateKind.Checked),
            new CatalogAction("mode.lit_wireframe", "Lit Wireframe", ViewModes, "box-model", "EditorViewport.LitWireframeMode", "-", "Alt+9", "-", State: StateKind.Checked),
            new CatalogAction("mode.detail_lighting", "Detail Lighting", ViewModes, "bulb", "EditorViewport.DetailLightingMode", "Alt+5", "Alt+5", State: StateKind.Checked),
            new CatalogAction("mode.lighting_only", "Lighting Only", ViewModes, "lamp", "EditorViewport.LightingOnlyMode", "Alt+6", "Alt+6", State: StateKind.Checked),
            new CatalogAction("mode.light_complexity", "Light Complexity", ViewModes, "chart-dots", "EditorViewport.LightComplexityMode", "Alt+7", "Alt+7", State: StateKind.Checked),
            new CatalogAction("mode.shader_complexity", "Shader Complexity", ViewModes, "flame", "EditorViewport.ShaderComplexityMode", "Alt+8", "Alt+8", State: StateKind.Checked),
            new CatalogAction("mode.lightmap_density", "Lightmap Density", ViewModes, "grid-dots", "EditorViewport.LightmapDensityMode", "Alt+0", "Alt+0", State: StateKind.Checked),
            new CatalogAction("mode.path_tracing", "Path Tracing", ViewModes, "route", "EditorViewport.PathTracingMode", "-", "-", State: StateKind.Checked),
            new CatalogAction("mode.quad_overdraw", "Quad Overdraw", ViewModes, "grid-pattern", "EditorViewport.QuadOverdrawMode", "-", "-", State: StateKind.Checked),
            new CatalogAction("mode.player_collision", "Player Collision", ViewModes, "shield", "EditorViewport.CollisionPawn", "-", "-", State: StateKind.Checked),
            new CatalogAction("mode.reflections", "Reflections", ViewModes, "flip-horizontal", "EditorViewport.ReflectionOverrideMode", "-", "-", State: StateKind.Checked),

            // --- Transform and snapping ---
            new CatalogAction("tool.select", "Select Mode", Transform, "pointer", "EditorViewport.SelectMode", "-", "Q", State: StateKind.Checked),
            new CatalogAction("tool.move", "Move", Transform, "arrows-move", "EditorViewport.TranslateMode", "W", "W", State: StateKind.Checked),
            new CatalogAction("tool.rotate", "Rotate", Transform, "rotate-clockwise", "EditorViewport.RotateMode", "E", "E", State: StateKind.Checked),
            new CatalogAction("tool.scale", "Scale", Transform, "arrows-diagonal", "EditorViewport.ScaleMode", "R", "R", State: StateKind.Checked),
            new CatalogAction("tool.cycle", "Cycle Gizmo", Transform, "arrows-shuffle", "EditorViewport.CycleTransformGizmos", "Space", "Space"),
            new CatalogAction("tool.coord_system", "Local / World", Transform, "world", "EditorViewport.CycleTransformGizmoCoordSystem", "Ctrl+`", "Ctrl+`"),
            new CatalogAction("grid.increase", "Grid Size +", Transform, "grid-4x4", "EditorViewport.IncrementPositionGridSize", "]", "]"),
            new CatalogAction("grid.decrease", "Grid Size -", Transform, "grid-3x3", "EditorViewport.DecrementPositionGridSize", "[", "["),
            new CatalogAction("grid.rotation_increase", "Rotation Grid +", Transform, "rotate-2", "EditorViewport.IncrementRotationGridSize", "Shift+]", "Shift+]"),
            new CatalogAction("grid.rotation_decrease", "Rotation Grid -", Transform, "rotate", "EditorViewport.DecrementRotationGridSize", "Shift+[", "Shift+["),
            new CatalogAction("snap.actor", "Actor Snapping", Transform, "magnet", "LevelEditor.EnableActorSnap", "Ctrl+Shift+K", "Ctrl+Shift+K", State: StateKind.Checked),
            new CatalogAction("snap.surface", "Surface Snapping", Transform, "layers-intersect", "EditorViewport.SurfaceSnapping|LevelEditor.SurfaceSnapping", "-", "-", "Z", State: StateKind.Checked),
            new CatalogAction("snap.current_tool", "Toggle Tool Snapping", Transform, "magnet-off", "EditorViewport.CurrentTRSSnapToggle|LevelEditor.CurrentTRSSnapToggle", "-", "-", "X"),
            new CatalogAction("gizmo.bigger", "Gizmo Size +", Transform, "zoom-in", "EditorViewport.IncreaseGizmoSize", "-", "-", "Shift+="),
            new CatalogAction("gizmo.smaller", "Gizmo Size -", Transform, "zoom-out", "EditorViewport.DecreaseGizmoSize", "-", "-", "Shift+-"),
            new CatalogAction("gizmo.reset", "Gizmo Size Reset", Transform, "zoom-reset", "EditorViewport.ResetGizmoSize", "-", "-", "="),
            new CatalogAction("snap.grid", "Grid Snap", Transform, "ruler-2", "EditorViewport.LocationGridSnap", "-", "-", State: StateKind.Checked),
            new CatalogAction("snap.rotation", "Rotation Snap", Transform, "angle", "EditorViewport.RotationGridSnap", "-", "-", State: StateKind.Checked),
            new CatalogAction("snap.scale", "Scale Snap", Transform, "resize", "EditorViewport.ScaleGridSnap", "-", "-", State: StateKind.Checked),

            // --- Editor modes (shortcuts follow the order of the modes list) ---
            new CatalogAction("edmode.landscape", "Landscape Mode", Modes, "mountain", "LevelEditorModes.EditorMode.EM_Landscape", "Shift+2", "Shift+2", State: StateKind.Checked),
            new CatalogAction("edmode.foliage", "Foliage Mode", Modes, "plant", "LevelEditorModes.EditorMode.EM_Foliage", "Shift+3", "Shift+3", State: StateKind.Checked),
            new CatalogAction("edmode.mesh_paint", "Mesh Paint Mode", Modes, "brush", "LevelEditorModes.EditorMode.MeshPaintMode", "Shift+4", "Shift+4", State: StateKind.Checked),

            // --- Blueprint editor (its window must be active) ---
            new CatalogAction("bp.compile", "Compile Blueprint", Blueprint, "hammer", "FullBlueprintEditor.CompileBlueprint|BlueprintEditor.CompileBlueprint", "F7", "F7"),
            new CatalogAction("bp.find", "Find in Blueprint", Blueprint, "zoom-code", "BlueprintEditor.FindInBlueprint", "Ctrl+F", "Ctrl+F"),
            new CatalogAction("bp.find_all", "Find in All Blueprints", Blueprint, "file-search", "BlueprintEditor.FindInBlueprints", "Ctrl+Shift+F", "Ctrl+Shift+F"),
            new CatalogAction("bp.find_references", "Find References", Blueprint, "zoom-scan", "GraphEditor.FindReferences", "Alt+Shift+F", "Alt+Shift+F"),
            new CatalogAction("bp.go_definition", "Go to Definition", Blueprint, "external-link", "GraphEditor.GoToDefinition", "Alt+G", "Alt+G"),
            new CatalogAction("bp.breakpoint", "Toggle Breakpoint", Blueprint, "circle-dot", "GraphEditor.ToggleBreakpoint", "F9", "F9"),
            new CatalogAction("bp.step_over", "Step Over", Blueprint, "arrow-ramp-right", "PlayWorld.StepOver", "F10", "F10"),
            new CatalogAction("bp.step_into", "Step Into", Blueprint, "corner-right-down", "PlayWorld.StepInto", "F11", "F11"),
            new CatalogAction("bp.step_out", "Step Out", Blueprint, "corner-right-up", "PlayWorld.StepOut", "Alt+Shift+F11", "Alt+Shift+F11"),
            new CatalogAction("bp.straighten", "Straighten Connections", Blueprint, "line", "GraphEditor.StraightenConnections", "Q", "Q"),
            new CatalogAction("bp.comment", "Create Comment", Blueprint, "message", "GraphEditor.CreateComment", "C", "C"),
            new CatalogAction("bp.align_top", "Align Nodes Top", Blueprint, "layout-align-top", "GraphEditor.AlignNodesTop", "Shift+W", "Shift+W"),
            new CatalogAction("bp.align_left", "Align Nodes Left", Blueprint, "layout-align-left", "GraphEditor.AlignNodesLeft", "Shift+A", "Shift+A"),

            // --- Tools and windows ---
            new CatalogAction("tools.live_coding", "Live Coding Compile", Tools, "code", null, "Ctrl+Alt+F11", "Ctrl+Alt+F11", State: StateKind.Compile, ApiId: "ue.tools.live_coding"),
            new CatalogAction("tools.compile_status", "Compile Status", Tools, "circle-check", null, "Ctrl+Alt+F11", "Ctrl+Alt+F11", State: StateKind.CompileResult, ApiId: "ue.tools.live_coding", Description: "Shows whether the last Live Coding or Blueprint compilation succeeded. A press starts Live Coding."),
            new CatalogAction("tools.log_errors", "Log Errors", Tools, "bug", null, "-", "-", State: StateKind.Errors, ApiId: "ue.tools.show_errors", Description: "Counts the errors written to the log. A press opens the Output Log and resets the counter. Needs the InstantActions editor plugin."),
            new CatalogAction("tools.build_lighting", "Build Lighting", Tools, "sparkles", "LevelEditor.BuildLightingOnly", "Ctrl+Shift+;", "Ctrl+Shift+;"),
            new CatalogAction("tools.build_all", "Build All", Tools, "building", "LevelEditor.Build", "-", "-"),
            new CatalogAction("tools.recompile_shaders", "Recompile Shaders", Tools, "refresh", "LevelEditor.RecompileShaders", "Ctrl+Shift+.", "Ctrl+Shift+."),
            new CatalogAction("tools.profile_gpu", "Profile GPU", Tools, "cpu", "LevelEditor.ProfileGPU", "Ctrl+Shift+,", "Ctrl+Shift+,"),
            new CatalogAction("tools.console", "Console", Tools, "terminal-2", "SystemWideCommands.OpenConsoleCommandBox", "`", "`"),
            new CatalogAction("tools.content_browser", "Content Browser", Tools, "folders", "LevelEditor.OpenContentBrowser", "Ctrl+Shift+F", "Ctrl+Shift+F"),
            new CatalogAction("tools.content_drawer", "Content Drawer", Tools, "layout-bottombar", "SystemWideCommands.OpenContentBrowserDrawer", "-", "Ctrl+Space"),
            new CatalogAction("tools.output_log_drawer", "Output Log Drawer", Tools, "terminal", "SystemWideCommands.OpenOutputLogDrawer", "-", "Alt+`"),
            new CatalogAction("tools.output_log", "Output Log", Tools, "file-text", null, "-", "-", ApiId: "ue.tools.output_log"),
            new CatalogAction("tools.fullscreen", "Editor Fullscreen", Tools, "maximize", "MainFrame.ToggleFullscreen", "Shift+F11", "Shift+F11", State: StateKind.Checked),
            new CatalogAction("tools.stat_fps", "Stat FPS", Tools, "gauge", null, "-", "-", ApiId: "ue.tools.stat_fps"),
            new CatalogAction("tools.stat_unit", "Stat Unit", Tools, "stopwatch", null, "-", "-", ApiId: "ue.tools.stat_unit"),
            new CatalogAction("tools.documentation", "Documentation", Tools, "help", "SystemWideCommands.OpenDocumentation", "F1", "F1", "Shift+F1"),
            new CatalogAction("tools.editor_preferences", "Editor Preferences", Tools, "adjustments", "SystemWideCommands.OpenEditorPreferences", "-", "-", "Ctrl+Alt+E"),
            new CatalogAction("tools.project_settings", "Project Settings", Tools, "settings", "SystemWideCommands.OpenProjectSettings", "-", "-", "Ctrl+Alt+P"),
            new CatalogAction("tools.keyboard_shortcuts", "Keyboard Shortcuts", Tools, "keyboard", "SystemWideCommands.OpenKeyboardShortcuts", "-", "-", "Ctrl+Alt+K"),
            new CatalogAction("tools.sidebar_tabs", "Sidebar All Tabs", Tools, "layout-sidebar", "LevelViewport.ToggleSidebarAllTabs", "-", "F10"),
            new CatalogAction("tools.level_blueprint", "Level Blueprint", Tools, "git-branch", "LevelEditor.OpenLevelBlueprint", "-", "-"),
            new CatalogAction("tools.world_settings", "World Settings", Tools, "world-cog", "LevelEditor.WorldProperties", "-", "-"),
            new CatalogAction("tools.open_ide", "Open IDE", Tools, "brand-visual-studio", "MainFrame.OpenIDE", "-", "-"),
            new CatalogAction("tools.instant_actions_settings", "Instant Actions Settings", Tools, "settings-cog", null, "-", "-", ApiId: "ue.tools.project_settings"),
        };

        private static readonly Dictionary<String, CatalogAction> ById = All.ToDictionary(a => a.Id);

        // Where the default differs on macOS. "Ctrl" is what Unreal calls Control, i.e. the Command key of a
        // Mac keyboard; "MacCtrl" is its physical Control key, used where macOS reserves the Command shortcut.
        public static IReadOnlyDictionary<String, String> MacShortcuts { get; } = new Dictionary<String, String>
        {
            ["edit.duplicate"] = "MacCtrl+D", // UE 4.27: MacCtrl+W, see ShortcutFor
            ["edit.delete"] = "Backspace",
            ["actor.show_all"] = "MacCtrl+H",
            ["view.immersive"] = "Ctrl+F11",
            ["bp.step_into"] = "Ctrl+F11",
            ["tool.coord_system"] = "MacCtrl+`",
            ["tools.live_coding"] = "-",
            ["tools.compile_status"] = "-",
            ["tools.fullscreen"] = "-",
        };

        public static Boolean TryGet(String id, out CatalogAction action) => ById.TryGetValue(id ?? "", out action);

        // Editor commands whose check/enabled state is shown on the buttons.
        public static IReadOnlyList<String> WatchedCommands { get; } =
            All.Where(a => a.State == StateKind.Checked && a.UiCommand != null).Select(a => a.UiCommand).Distinct().ToArray();
    }
}
