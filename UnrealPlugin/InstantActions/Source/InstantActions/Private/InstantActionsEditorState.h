#pragma once

#include "CoreMinimal.h"
#include "Containers/Ticker.h"
#include "Runtime/Launch/Resources/Version.h"

class FInstantActionsServer;
class FInstantActionsLogCapture;
class UBlueprint;

/**
 * Game-thread helper that feeds the Logi plugin:
 *  - status: PIE state, Live Coding compile state, error count, current level and the check
 *    state of the editor commands the Logi plugin shows on its buttons;
 *  - events: pieStarted / pieStopped / compileSucceeded / compileFailed / logError (haptics);
 *  - levels: the project's maps for the "Levels" folder;
 *  - lists: recent assets, favorites, window layouts and camera bookmarks (InstantActionsLists).
 * Runs on a 0.2 s core ticker; command states are only computed while a client is asking.
 */
class FInstantActionsEditorState
{
public:
	explicit FInstantActionsEditorState(TFunction<TSharedPtr<FInstantActionsServer>()> InGetServer);
	~FInstantActionsEditorState();

	/** "Context.Name" or "A.B|C.D" (first one that executes wins). Game thread only. */
	static bool ExecuteUICommand(const FString& QualifiedCommandNames);

	/** Opens a map by package name. Game thread only. */
	static bool OpenLevel(const FString& PackageName);

	/** Opens the Output Log and starts counting log errors from zero. */
	static void ShowErrors();

private:
	bool Tick(float DeltaTime);
	void UpdateEvents(FInstantActionsServer& Server, const FString& PieState, bool bCompiling);
	void UpdateStatus(FInstantActionsServer& Server, const TArray<FString>& Commands, const FString& PieState, bool bCompiling);
	static TArray<FString> GetPinnedLevels();
	void UpdateLevels(FInstantActionsServer& Server);
	void OnPatchComplete() { bPatchedDuringCompile = true; }
	void OnBlueprintPreCompile(UBlueprint* Blueprint);
	void UpdateCompiledBlueprints();

	TFunction<TSharedPtr<FInstantActionsServer>()> GetServer;
	TSharedPtr<FInstantActionsLogCapture> LogCapture;

#if ENGINE_MAJOR_VERSION >= 5
	FTSTicker::FDelegateHandle TickerHandle;
#else
	FDelegateHandle TickerHandle;
#endif

	FDelegateHandle AssetAddedHandle;
	FDelegateHandle AssetRemovedHandle;
	FDelegateHandle AssetRenamedHandle;
	FDelegateHandle FilesLoadedHandle;
	FDelegateHandle PatchCompleteHandle;
	FDelegateHandle BlueprintPreCompileHandle;

	bool bLevelsDirty = true;
	TArray<FString> PinnedLevels; // package names
	double LastLevelsUpdate = 0.0;
	double LastListsUpdate = 0.0;
	FString LastPieState = TEXT("none");
	bool bWasCompiling = false;
	bool bPatchedDuringCompile = false;
	FString LastCompile = TEXT("none"); // none | succeeded | failed (Live Coding or a Blueprint)
	TArray<TWeakObjectPtr<UBlueprint>> CompiledBlueprints;
	int32 LastErrorCount = 0;
	double LastErrorEventTime = 0.0;
};
