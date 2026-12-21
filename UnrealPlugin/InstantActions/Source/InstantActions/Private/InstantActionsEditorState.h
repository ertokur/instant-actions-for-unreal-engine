#pragma once

#include "CoreMinimal.h"
#include "Containers/Ticker.h"
#include "Runtime/Launch/Resources/Version.h"

class FInstantActionsServer;
class FInstantActionsLogCapture;

/**
 * Game-thread helper that feeds the Logi plugin:
 *  - status: PIE state, Live Coding compile state, error count, current level and the check
 *    state of the editor commands the Logi plugin shows on its buttons;
 *  - events: pieStarted / pieStopped / compileSucceeded / compileFailed / logError (haptics);
 *  - levels: the project's maps for the "Levels" folder.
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

private:
	bool Tick(float DeltaTime);
	void UpdateEvents(FInstantActionsServer& Server, const FString& PieState, bool bCompiling);
	void UpdateStatus(FInstantActionsServer& Server, const TArray<FString>& Commands, const FString& PieState, bool bCompiling);
	void UpdateLevels(FInstantActionsServer& Server);
	void OnPatchComplete() { bPatchedDuringCompile = true; }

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

	bool bLevelsDirty = true;
	double LastLevelsUpdate = 0.0;
	FString LastPieState = TEXT("none");
	bool bWasCompiling = false;
	bool bPatchedDuringCompile = false;
	int32 LastErrorCount = 0;
	double LastErrorEventTime = 0.0;
};
