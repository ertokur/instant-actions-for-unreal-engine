#include "InstantActionsBuiltIns.h"

#include "InstantActionsLog.h"

#include "Editor.h"
#include "Editor/EditorEngine.h"
#include "EditorModeManager.h"
#include "Engine/Selection.h"
#include "FileHelpers.h"
#include "Framework/Docking/TabManager.h"
#include "GameFramework/Actor.h"
#include "IAssetViewport.h"
#include "LevelEditor.h"
#include "LevelEditorViewport.h"
#include "Misc/OutputDeviceRedirector.h"
#include "Modules/ModuleManager.h"
#include "PlayInEditorDataTypes.h"
#include "Runtime/Launch/Resources/Version.h"

#if ENGINE_MAJOR_VERSION >= 5
#include "UnrealWidgetFwd.h"
#define LOGI_WIDGET_MODE(Mode) UE::Widget::Mode
#else
#include "UnrealWidget.h"
#define LOGI_WIDGET_MODE(Mode) FWidget::Mode
#endif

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

	static void TogglePlaySession(EPlaySessionWorldType WorldType)
	{
		if (!GEditor)
		{
			return;
		}

		if (GEditor->PlayWorld || GEditor->IsPlaySessionInProgress())
		{
			GEditor->RequestEndPlayMap();
			return;
		}

		FRequestPlaySessionParams Params;
		Params.WorldType = WorldType;

		FLevelEditorModule& LevelEditor = FModuleManager::LoadModuleChecked<FLevelEditorModule>(TEXT("LevelEditor"));
		TSharedPtr<IAssetViewport> Viewport = LevelEditor.GetFirstActiveViewport();
		if (Viewport.IsValid())
		{
			Params.DestinationSlateViewport = Viewport;
		}

		GEditor->RequestPlaySession(Params);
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

		// --- Play ---
		Actions.Add(Make(TEXT("ue.play.toggle"), TEXT("Play / Stop"), TEXT("Play"), TEXT("Start Play In Editor in the active viewport, or stop the running session."),
			[] { TogglePlaySession(EPlaySessionWorldType::PlayInEditor); }));
		Actions.Add(Make(TEXT("ue.play.simulate"), TEXT("Simulate / Stop"), TEXT("Play"), TEXT("Start Simulate In Editor, or stop the running session."),
			[] { TogglePlaySession(EPlaySessionWorldType::SimulateInEditor); }));
		Actions.Add(Make(TEXT("ue.play.pause"), TEXT("Pause / Resume PIE"), TEXT("Play"), TEXT("Pause or resume the running Play In Editor session."),
			[] {
				if (GEditor && GEditor->PlayWorld)
				{
					// Same as the editor's Pause/Resume toolbar buttons (works in UE4 and UE5).
					const bool bPause = !GEditor->PlayWorld->bDebugPauseExecution;
					GEditor->PlayWorld->bDebugPauseExecution = bPause;
					if (bPause)
					{
						GEditor->PlaySessionPaused();
					}
					else
					{
						GEditor->PlaySessionResumed();
					}
				}
			}));

		// --- Editing ---
		Actions.Add(Make(TEXT("ue.edit.save_all"), TEXT("Save All"), TEXT("Editing"), TEXT("Save all modified maps and assets without prompting."),
			[] { FEditorFileUtils::SaveDirtyPackages(/*bPromptUserToSave*/ false, /*bSaveMapPackages*/ true, /*bSaveContentPackages*/ true); }));
		Actions.Add(Make(TEXT("ue.edit.undo"), TEXT("Undo"), TEXT("Editing"), TEXT("Undo the last transaction."),
			[] { if (GEditor) { GEditor->UndoTransaction(); } }));
		Actions.Add(Make(TEXT("ue.edit.redo"), TEXT("Redo"), TEXT("Editing"), TEXT("Redo the last undone transaction."),
			[] { if (GEditor) { GEditor->RedoTransaction(); } }));

		// --- Viewport ---
		Actions.Add(Make(TEXT("ue.viewport.focus"), TEXT("Focus Selection"), TEXT("Viewport"), TEXT("Move the active viewport camera to the selected actors."),
			[] {
				if (!GEditor)
				{
					return;
				}
				TArray<AActor*> Selected;
				for (FSelectionIterator It(GEditor->GetSelectedActorIterator()); It; ++It)
				{
					if (AActor* Actor = Cast<AActor>(*It))
					{
						Selected.Add(Actor);
					}
				}
				if (Selected.Num() > 0)
				{
					GEditor->MoveViewportCamerasToActor(Selected, /*bActiveViewportOnly*/ true);
				}
			}));
		Actions.Add(Make(TEXT("ue.viewport.game_view"), TEXT("Toggle Game View"), TEXT("Viewport"), TEXT("Hide/show editor-only gizmos and icons in the active level viewport."),
			[] {
				if (GCurrentLevelEditingViewportClient)
				{
					GCurrentLevelEditingViewportClient->SetGameView(!GCurrentLevelEditingViewportClient->IsInGameView());
				}
			}));
		Actions.Add(Make(TEXT("ue.viewport.translate"), TEXT("Move Tool"), TEXT("Viewport"), TEXT("Switch the gizmo to Translate."),
			[] { GLevelEditorModeTools().SetWidgetMode(LOGI_WIDGET_MODE(WM_Translate)); }));
		Actions.Add(Make(TEXT("ue.viewport.rotate"), TEXT("Rotate Tool"), TEXT("Viewport"), TEXT("Switch the gizmo to Rotate."),
			[] { GLevelEditorModeTools().SetWidgetMode(LOGI_WIDGET_MODE(WM_Rotate)); }));
		Actions.Add(Make(TEXT("ue.viewport.scale"), TEXT("Scale Tool"), TEXT("Viewport"), TEXT("Switch the gizmo to Scale."),
			[] { GLevelEditorModeTools().SetWidgetMode(LOGI_WIDGET_MODE(WM_Scale)); }));
		Actions.Add(Make(TEXT("ue.viewport.screenshot"), TEXT("High-Res Screenshot"), TEXT("Viewport"), TEXT("Take a high resolution screenshot (HighResShot 1)."),
			[] { ExecConsoleCommand(TEXT("HighResShot 1")); }));

		// --- Tools ---
		Actions.Add(Make(TEXT("ue.tools.live_coding"), TEXT("Live Coding Compile"), TEXT("Tools"), TEXT("Recompile C++ with Live Coding."),
			[] { ExecConsoleCommand(TEXT("LiveCoding.Compile")); }));
		Actions.Add(Make(TEXT("ue.tools.stat_fps"), TEXT("Stat FPS"), TEXT("Tools"), TEXT("Toggle the FPS counter."),
			[] { ExecConsoleCommand(TEXT("stat fps")); }));
		Actions.Add(Make(TEXT("ue.tools.stat_unit"), TEXT("Stat Unit"), TEXT("Tools"), TEXT("Toggle frame/game/draw/GPU timings."),
			[] { ExecConsoleCommand(TEXT("stat unit")); }));
		Actions.Add(Make(TEXT("ue.tools.output_log"), TEXT("Output Log"), TEXT("Tools"), TEXT("Open the Output Log tab."),
			[] { InvokeTab(TEXT("OutputLog")); }));
		Actions.Add(Make(TEXT("ue.tools.content_browser"), TEXT("Content Browser"), TEXT("Tools"), TEXT("Open the first Content Browser tab."),
			[] { InvokeTab(TEXT("ContentBrowserTab1")); }));
		Actions.Add(Make(TEXT("ue.tools.project_settings"), TEXT("Instant Actions Settings"), TEXT("Tools"), TEXT("Open Project Settings > Plugins > Instant Actions."),
			[] { ExecConsoleCommand(TEXT("InstantActions.Settings")); }));

		return Actions;
	}
}

#undef LOGI_WIDGET_MODE
