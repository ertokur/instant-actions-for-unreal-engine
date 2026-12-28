**English** · [Русский](README.ru.md)

# Instant Actions for Unreal Engine

Run the Unreal Editor from your Logitech mouse or console. This Logi Options+ plugin brings **158 editor actions**, each
with its own icon, plus **9 dials** and **ready-made presets** to the Actions Ring, MX Creative Keypad and MX Creative
Dialpad.

It works right after installation by pressing Unreal's keyboard shortcuts, including the ones you changed in the editor. Add the free [editor plugin](#2-editor-plugin-optional)
and the buttons talk to the editor directly: they show live state, work while Unreal is in the background, list your
levels and assets, and make an MX Master 4 vibrate when a build ends or an error appears.

**Unreal Engine 4.27 and 5.6 or newer** · Windows · macOS (experimental, not tested on a Mac yet) · 9 languages

## What you get

| | Logi plugin alone | With the editor plugin |
|---|:---:|:---:|
| Play, save, transform, view modes, cameras, Blueprint and other standard actions | ✓ | ✓ |
| Presets, icons, dials | ✓ | ✓ |
| Actions that have no shortcut in Unreal (groups marked *UE plugin*) | – | ✓ |
| Works while another window is active | – | ✓ |
| Live state: Play becomes Stop, active tools and view modes are highlighted | – | ✓ |
| *Compile Status* and *Log Errors* counter | – | ✓ |
| Levels, recent assets, favorites, window layouts, camera bookmarks | – | ✓ |
| Your own actions: console commands, Python, Editor Utilities, C++, Blueprint | – | ✓ |
| MX Master 4 haptics | – | ✓ |

## Installation

### 1. Logi plugin
Download `InstantActionsUnreal_1_0_0.lplug4` from [Releases](../../releases/latest) and double-click it. You need
**Logi Options+** with Logi Plugin Service 6.4 or newer. The preset is added together with the *Unreal Editor* profile and
switches on when Unreal is in front.

To change it: Options+ → your device → **Actions Ring** → the Unreal profile → **All Actions → Instant Actions for Unreal
Engine**, then drag actions onto the ring.

### 2. Editor plugin (optional)
1. Download the archive for your engine version from [Releases](../../releases/latest), for example
   `InstantActions_UE5.6_Win64.zip`.
2. Unpack it into `<Project>\Plugins\`, so that you get `<Project>\Plugins\InstantActions\InstantActions.uplugin`.
3. Restart the editor and check **Edit → Plugins → Instant Actions**.

Archives are available for **UE 4.27, 5.6 and 5.8** on Windows and also work in Blueprint-only projects. For UE 5.7, copy
`UnrealPlugin\InstantActions` into the `Plugins` folder of a C++ project and let Unreal build it (not tested there yet). The plugin is editor-only: nothing from it ends
up in a packaged game.

## Presets

| Device | Layout |
|---|---|
| Actions Ring | Play/Stop, Save All, Compile Status and five folders of 8 buttons: *Actors*, *Viewport*, *Blueprint*, *Levels*, *Tools* |
| MX Creative Keypad | 5 pages: Play, Level, Viewport, Project, Blueprint |
| MX Creative Dialpad | Play/Stop, Save All, Focus Selected, Compile Status and 3 dial pages |

The Keypad and Dialpad presets have not been tried on the devices themselves yet; feedback is welcome in
[Issues](../../issues).

**Dials:** Undo / Redo, Gizmo Tool, Grid Size, Rotation Grid, Gizmo Size, Camera Speed, Camera Bookmarks, View Mode, View Angle.

## Project lists

*Levels*, *Recent Assets*, *Favorites*, *Window Layouts* and *Camera Bookmarks* are filled from the open project. On the
Actions Ring they are numbered buttons (*Level 1–8* and so on) that show the real names; on the keypad they are folders.

* **Levels** — the open level is highlighted. Choose the ones that always come first in *Project Settings → Plugins →
  Instant Actions → Pinned Levels*; after them come the levels opened last.
* **Favorites** — assets added with the *Add to Favorites* action, plus the Content Browser's favorite folders.
* **Camera Bookmarks** — *Save View* stores the current camera in a free bookmark.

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

## How it works

```
Mouse → Actions Ring (Options+) → Logi Plugin Service
                                     └─ "Instant Actions for Unreal Engine" (LogiPlugin/, C#)
                                           │ TCP 127.0.0.1, per-session token
                                           ▼
                                InstantActions editor plugin (UnrealPlugin/, C++)
                                           └─ runs the action in the editor
```

The editor plugin listens on `127.0.0.1` only. Every request must carry a random token, stored in a file in your user
profile and renewed with each editor start. Nothing is sent to the internet and no usage data is collected. The bridge can
be switched off with *Enable Bridge* in the settings.

### System load
* Unreal: one background thread waits for connections and wakes up once a second only to check for shutdown. The editor
  state is read only while the Logi plugin asks for it. Nothing ends up in game builds (the module type is `Editor`).
* Logi plugin: while Unreal is not running it lists the `instances` folder every 3 s and makes no network calls. While it
  runs, a small `ping` every 3 s and a small state request up to three times a second (once a second in the background); the full list is downloaded only when its revision changes.

## Troubleshooting
* `InstantActions.List` prints the actions and the bridge port to the Output Log; `InstantActions.Run <id>` runs one.
* Logi plugin log: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsUnreal.log`.
* Unreal log category: `LogInstantActions`.

## Building from source

The repository holds both parts: `LogiPlugin/` (C#, .NET 10 SDK, Logi Actions SDK) and `UnrealPlugin/InstantActions/` (C++).

```powershell
# Logi plugin: Debug links the build into Options+, Release makes the package
dotnet build -c Release LogiPlugin\src
logiplugintool pack LogiPlugin\bin\Release InstantActionsUnreal.lplug4

# Editor plugin for one engine version
& "C:\Program Files\Epic Games\UE_5.6\Engine\Build\BatchFiles\RunUAT.bat" BuildPlugin -Plugin="<repo>\UnrealPlugin\InstantActions\InstantActions.uplugin" -Package="<output>\InstantActions" -TargetPlatforms=Win64 -Rocket
```

`logiplugintool` is installed with `dotnet tool install --global LogiPluginTool`. In a C++ project you can simply copy
`UnrealPlugin\InstantActions` into `Plugins\` and let Unreal build it. On a Mac use `-TargetPlatforms=Mac`.

## License

The source code is under the [MIT License](LICENSE); the packaged plugins are covered by a short [EULA](EULA.md).
Action icons: [Tabler Icons](https://tabler.io/icons), MIT.

Unreal®, Unreal Engine®, and the Unreal Engine® logo are trademarks or registered trademarks of Epic Games, Inc. in the
United States of America and elsewhere. Logitech, Logi, MX, Options+ and Actions Ring are trademarks of Logitech. Other
brands or product names are the trademarks of their respective owners. This is an independent project, not affiliated with
or endorsed by Epic Games or Logitech.
