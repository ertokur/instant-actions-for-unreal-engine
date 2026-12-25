**English** · [Русский](README.ru.md)

# Instant Actions for Unreal Engine

A Logi Options+ plugin plus an Unreal Editor plugin that put Unreal Editor actions on the Logitech **Actions Ring** —
on any Logitech device that supports it in Logi Options+: Play/Stop, Save All, Live Coding, console commands, Python,
Editor Utilities and any callback registered from C++ or Blueprint.

Supports **UE 4.27** and **UE 5.6+** from one code base. Requires **Windows** or **macOS**, **Logi Options+** with Logi Plugin Service 6.4+
and the **.NET 10 SDK** (only to build the Logi plugin).

> Status: in development. The macOS version compiles but has not been tested on a Mac yet.

**Hybrid mode.** The Logi plugin works on its own: standard actions send Unreal Editor's default keyboard shortcuts
(UE 4.27, 5.0–5.7 and 5.8+ differences included; the editor must be the active window). With the InstantActions
editor plugin installed the same buttons run through the editor API (also in the background) and gain live state,
MX Master 4 haptics, the folders of levels, assets, layouts and camera bookmarks, and your own actions.

## How it works

```
Mouse → Actions Ring (Options+) → Logi Plugin Service
                                     └─ "Instant Actions for Unreal Engine" (LogiPlugin/, C#)
                                           │ TCP 127.0.0.1, per-session token
                                           ▼
                                InstantActions editor plugin (UnrealPlugin/, C++)
                                           └─ runs the action in the editor
```

1. The **`InstantActions` editor plugin** (editor-only) builds the action list: built-in actions, actions from project
   settings and actions registered from C++/Blueprint. It listens on `127.0.0.1` (port chosen by the OS, every request
   needs a random token) and writes a discovery file `%LOCALAPPDATA%\InstantActionsUnreal\instances\<pid>.json`
   (macOS: `~/Library/Application Support/Epic/InstantActionsUnreal/instances/`).
2. The **Logi plugin** finds running editors through these files, fetches the list and publishes every action to
   Options+ (one command with a parameter per action; the Group field becomes a folder). A press on the ring is sent to
   the editor in the foreground. The last list is cached (`actions-cache.json` in the plugin's data folder under
   `%LOCALAPPDATA%\Logi\LogiPluginService\PluginData\`), so assigned actions survive while Unreal is closed, and the
   built-in actions are visible right after installation.

### System load
* Unreal: one background thread waits for connections and wakes up once a second only to check for shutdown. The editor
  state is read only while the Logi plugin asks for it. Nothing ends up in game builds (the module type is `Editor`).
* Logi plugin: while Unreal is not running it lists the `instances` folder every 3 s and makes no network calls. While it
  runs, a small `ping` every 3 s and a small state request up to three times a second (once a second in the background); the full list is downloaded only when its revision changes.

## Installation

### 1. Unreal Editor plugin
**C++ project:** copy `UnrealPlugin\InstantActions` into `<Project>\Plugins\` and let Unreal build it.

**Prebuilt binaries** (for Blueprint-only projects or an engine-wide install), built with Unreal's own tool:

```powershell
& "C:\Program Files\Epic Games\UE_5.6\Engine\Build\BatchFiles\RunUAT.bat" BuildPlugin -Plugin="<repo>\UnrealPlugin\InstantActions\InstantActions.uplugin" -Package="<output>\InstantActions" -TargetPlatforms=Win64 -Rocket
```

Copy the output folder to `<Project>\Plugins\InstantActions` (skip `Intermediate`), or to
`Engine\Plugins\Marketplace\InstantActions` for every project of that engine version (then set `"EnabledByDefault": true`
in the `.uplugin`). Check Edit → Plugins → "Instant Actions".

### 2. Logi plugin
For development (the build is linked through a `.link` file):

```powershell
cd LogiPlugin\src
dotnet build -c Debug
```

Then in Options+: **Settings → Restart Logi Plugin Service** (once, after the first install).

Package for another PC:

```powershell
cd LogiPlugin\src
dotnet build -c Release
logiplugintool pack ..\bin\Release ..\InstantActionsUnreal.lplug4
logiplugintool install ..\InstantActionsUnreal.lplug4
```

(`logiplugintool`: `dotnet tool install --global LogiPluginTool`.)

### 3. Set up the ring
1. Options+ → your mouse → **Actions Ring**.
2. Pick the **Instant Actions for Unreal Engine** profile at the top (it is created automatically for Unreal Editor).
3. **All Actions → Installed Plugins → Instant Actions for Unreal Engine** → drag actions onto the ring.

## Your own actions

### From settings (no code)
**Edit → Project Settings → Plugins → Instant Actions** (or the console command `InstantActions.Settings`).
Stored per user and project (`Saved/Config/.../EditorPerProjectUserSettings.ini`).

| Field | Meaning |
|---|---|
| Id | Stable id (empty = derived from the name). Options+ stores the id on the ring, so do not change it after assigning. Gets a `user.` prefix in Options+ |
| Display Name | Label on the ring |
| Group | Folder in Options+; `###` for sub-folders (`Lighting###Bake`) |
| Type | `Console Command` (one per line), `Python Code`, `Python Script File`, `Editor Utility` |
| Command | Commands / Python code / arguments for the .py file |
| Script File | `.py` file (for Python Script File) |
| Editor Utility Asset | Editor Utility Blueprint (runs `Run`) or Widget (opens as a tab) |
| Icon File | Optional PNG/SVG for the ring bubble |

Python needs the Python Editor Script Plugin. Multi-line code is saved to `Saved/InstantActions/<id>.py` and run with
`py "<file>"`.

### From C++

```cpp
#include "InstantActionsSubsystem.h"

if (UInstantActionsSubsystem* Ring = GEditor->GetEditorSubsystem<UInstantActionsSubsystem>())
{
    FInstantActionInfo Info;
    Info.Id = TEXT("mygame.rebuild_nav");
    Info.DisplayName = TEXT("Rebuild Navigation");
    Info.Group = TEXT("My Game");
    Ring->RegisterAction(Info, [] { /* ... */ });
}
```

Add `"InstantActions"` to the dependencies of your editor module.

### From Blueprint
In an Editor Utility Blueprint (for example on editor startup): **Get InstantActionsSubsystem → Register Blueprint Action**
and connect a Custom Event to Callback. `Unregister Action`, `Execute Action`, `Get All Actions` and the
`On Action Executed` event are available too.

## Standard actions
158 actions in 11 groups, among them **Play** (Play/Stop, Simulate, Stop, Pause, Possess/Eject, Mouse Control, Play From Here),
**File** (Save, Save All, Save As, New/Open Level, Open Asset), **Edit** (Undo, Redo, Cut, Copy, Paste, Duplicate, Delete,
Rename, Select All/None), **Actors** (Group, Ungroup, Hide/Show, Select by class/children, Snap to Floor, Attach,
Find in Content Browser, Details), **Viewport** (Focus, Game View, Immersive, Realtime, FPS, Stats, screenshots),
**Camera** (Perspective/Front/Back/Top/Bottom/Left/Right), **View Modes** (Lit, Unlit, Wireframe, Lit Wireframe,
lighting and complexity modes), **Transform** (Select/Move/Rotate/Scale, Local/World, grid sizes, snapping, gizmo size),
**Tools** (Live Coding, Build Lighting/All, Recompile Shaders, Profile GPU, Console, Content Browser/Drawer,
Output Log, Fullscreen, Stat FPS/Unit, preferences). Default shortcuts come from the engine sources; the plugin picks
them by the version of the running editor. Each action has its own icon ([Tabler Icons](https://tabler.io/icons), MIT).

### Default presets
All of them are called *Instant Actions For Unreal Engine*:
* **Actions Ring** — Play/Stop, Save All, Compile Status and five nested folders with 8 buttons each: *Actors*,
  *Viewport*, *Blueprint*, *Levels* and *Tools*.
* **MX Creative Keypad** — five pages: Play, Level, Viewport, Project (the folders below) and Blueprint.
* **MX Creative Dialpad** — Play/Stop, Save All, Focus Selected, Compile Status and three dial pages: camera speed and gizmo
  tool, position and rotation grid, undo/redo and camera bookmarks.

### Dials
Undo / Redo, Gizmo Tool, Grid Size, Rotation Grid, Gizmo Size, Camera Speed, Camera Bookmarks, View Mode and View Angle.
Camera Speed and Camera Bookmarks need the editor plugin.

### macOS
Shortcuts follow Unreal's Mac defaults (Ctrl becomes Cmd). Live Coding exists only on Windows. Build the editor plugin on a
Mac with `-TargetPlatforms=Mac`.

The plugin follows the Options+ language: English, German, Spanish, French, Portuguese, Russian, Korean, Simplified
Chinese and Japanese.

With the editor plugin:
* **Live state on the buttons** — Play turns into Stop, Pause and Live Coding light up while active, the current gizmo
  tool, view mode, camera, Game View, Realtime and other toggles are highlighted.
* **Haptics (MX Master 4)** — Play started/stopped, Live Coding succeeded/failed, a new error in the log. Waveforms can be
  changed in Logi Options+.
* **Counters** — *Log Errors* shows the number of errors in the log (a press opens the Output Log and resets it), *Compile
  Status* shows whether the last Live Coding or Blueprint compilation succeeded.
* **Folders** — *Levels* (the open one is highlighted, a press opens a level, asking to save first), *Recent Assets*,
  *Favorites* (assets added with *Add to Favorites* and the Content Browser's favorite folders), *Window Layouts* and
  *Camera Bookmarks* (with a button that saves the current view). Options+ offers such folders only for keypads; for the
  Actions Ring every list also comes as numbered buttons (*Level 1–8*, *Recent Asset 1–8*, …) that show the real names.
  Levels pinned in Project Settings → Plugins → Instant Actions → *Pinned Levels* come first, then the ones opened last.

## Debugging
* `InstantActions.List` prints the actions and the bridge port to the Output Log; `InstantActions.Run <id>` runs one.
* Logi plugin log: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsUnreal.log`.
* Unreal log category: `LogInstantActions`.

## Security
The bridge listens on `127.0.0.1` only; every request must carry the token from the discovery file in the user's profile.
Turn it off with "Enable Bridge".

## Repository layout
```
LogiPlugin/                    Logi Options+ plugin (Logi Actions SDK, C#, .NET 10)
UnrealPlugin/InstantActions/   Unreal Editor plugin (C++, UE 4.27 / 5.x)
```

## Trademarks
This is an independent project, not affiliated with or endorsed by Epic Games or Logitech.
Unreal® and Unreal Engine® are trademarks or registered trademarks of Epic Games, Inc. Logitech, Logi, MX, Options+ and
Actions Ring are trademarks of Logitech.
