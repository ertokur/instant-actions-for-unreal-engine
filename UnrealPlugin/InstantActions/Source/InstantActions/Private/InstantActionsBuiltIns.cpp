#include "InstantActionsBuiltIns.h"

#include "InstantActionsEditorState.h"
#include "InstantActionsLists.h"
#include "InstantActionsLog.h"

#include "Editor.h"
#include "Editor/EditorEngine.h"
#include "Framework/Docking/TabManager.h"
#include "Misc/OutputDeviceRedirector.h"

// Built-in actions that have no editor UI command behind them. Everything that does
// (Play, Save, view modes, gizmo tools, ...) is run by the Logi plugin's catalog through
// ExecuteUICommand, or as a keyboard shortcut when this plugin is not installed.
namespace InstantActionsBuiltIns
{
	UWorld* GetCommandWorld()
	{
		if (!GEditor)
		{
			return nullptr;
		}
		if (GEditor->PlayWorld)
		{
			return GEditor->PlayWorld;
		}
		return GEditor->GetEditorWorldContext().World();
	}

	void ExecConsoleCommand(const FString& Command)
	{
		if (GEngine && !Command.IsEmpty())
		{
			UE_LOG(LogInstantActions, Log, TEXT("Exec: %s"), *Command);
			GEngine->Exec(GetCommandWorld(), *Command, *GLog);
		}
	}

	static void InvokeTab(const TCHAR* TabName)
	{
		FGlobalTabmanager::Get()->TryInvokeTab(FTabId(FName(TabName)));
	}

	static FInstantBuiltInAction Make(const TCHAR* Id, const TCHAR* Name, const TCHAR* Group, const TCHAR* Description, TFunction<void()> Fn)
	{
		FInstantBuiltInAction Action;
		Action.Info.Id = Id;
		Action.Info.DisplayName = Name;
		Action.Info.Group = FString(TEXT("Built-in###")) + Group;
		Action.Info.Description = Description;
		Action.Execute = MoveTemp(Fn);
		return Action;
	}

	const TArray<FInstantBuiltInAction>& Get()
	{
		static TArray<FInstantBuiltInAction> Actions;
		if (Actions.Num() > 0)
		{
			return Actions;
		}

		Actions.Add(Make(TEXT("ue.tools.live_coding"), TEXT("Live Coding Compile"), TEXT("Tools"), TEXT("Recompile C++ with Live Coding."),
			[] { ExecConsoleCommand(TEXT("LiveCoding.Compile")); }));
		Actions.Add(Make(TEXT("ue.viewport.screenshot"), TEXT("High-Res Screenshot"), TEXT("Viewport"), TEXT("Take a high resolution screenshot (HighResShot 1)."),
			[] { ExecConsoleCommand(TEXT("HighResShot 1")); }));
		Actions.Add(Make(TEXT("ue.tools.stat_fps"), TEXT("Stat FPS"), TEXT("Tools"), TEXT("Toggle the FPS counter."),
			[] { ExecConsoleCommand(TEXT("stat fps")); }));
		Actions.Add(Make(TEXT("ue.tools.stat_unit"), TEXT("Stat Unit"), TEXT("Tools"), TEXT("Toggle frame/game/draw/GPU timings."),
			[] { ExecConsoleCommand(TEXT("stat unit")); }));
		Actions.Add(Make(TEXT("ue.tools.output_log"), TEXT("Output Log"), TEXT("Tools"), TEXT("Open the Output Log tab."),
			[] { InvokeTab(TEXT("OutputLog")); }));
		Actions.Add(Make(TEXT("ue.tools.project_settings"), TEXT("Instant Actions Settings"), TEXT("Tools"), TEXT("Open Project Settings > Plugins > Instant Actions."),
			[] { ExecConsoleCommand(TEXT("InstantActions.Settings")); }));

		Actions.Add(Make(TEXT("ue.tools.show_errors"), TEXT("Log Errors"), TEXT("Tools"), TEXT("Open the Output Log and reset the error counter."),
			[] { FInstantActionsEditorState::ShowErrors(); }));
		Actions.Add(Make(TEXT("ue.assets.toggle_favorite"), TEXT("Add to Favorites"), TEXT("Assets"), TEXT("Add the selected assets to the Favorites folder, or remove them."),
			[] { InstantActionsLists::ToggleSelectedFavorites(); }));

		return Actions;
	}
}
