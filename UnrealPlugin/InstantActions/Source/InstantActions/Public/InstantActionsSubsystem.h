#pragma once

#include "CoreMinimal.h"
#include "EditorSubsystem.h"
#include "InstantActionsTypes.h"
#include "InstantActionsSubsystem.generated.h"

class FInstantActionsServer;
struct FPropertyChangedEvent;

DECLARE_DYNAMIC_DELEGATE(FInstantActionDynamicDelegate);
DECLARE_DYNAMIC_MULTICAST_DELEGATE_OneParam(FOnInstantActionExecuted, const FString&, ActionId);

/**
 * Owns the action registry and the localhost bridge to the Logi Options+ plugin.
 *
 * C++:
 *   GEditor->GetEditorSubsystem<UInstantActionsSubsystem>()->RegisterAction(Info, []{ ... });
 * Blueprint (Editor Utility):
 *   Get InstantActionsSubsystem -> Register Blueprint Action (bind a Custom Event).
 */
UCLASS()
class INSTANTACTIONS_API UInstantActionsSubsystem : public UEditorSubsystem
{
	GENERATED_BODY()

public:
	virtual void Initialize(FSubsystemCollectionBase& Collection) override;
	virtual void Deinitialize() override;

	/** Registers (or replaces) an action implemented in C++. */
	void RegisterAction(const FInstantActionInfo& Info, TFunction<void()> Callback);

	/** Registers (or replaces) an action implemented in Blueprint. */
	UFUNCTION(BlueprintCallable, Category = "Instant Actions")
	void RegisterBlueprintAction(const FInstantActionInfo& Info, FInstantActionDynamicDelegate Callback);

	/** Removes an action registered from C++ or Blueprint. */
	UFUNCTION(BlueprintCallable, Category = "Instant Actions")
	bool UnregisterAction(const FString& Id);

	/** Runs an action by id (built-in, settings or registered). */
	UFUNCTION(BlueprintCallable, Category = "Instant Actions")
	bool ExecuteAction(const FString& Id);

	/** All actions currently exposed to the Actions Ring. */
	UFUNCTION(BlueprintCallable, Category = "Instant Actions")
	TArray<FInstantActionInfo> GetAllActions() const;

	/** Loopback port the bridge listens on (0 if disabled). */
	UFUNCTION(BlueprintPure, Category = "Instant Actions")
	int32 GetBridgePort() const;

	/** Fired after an action was executed from the ring (or ExecuteAction). */
	UPROPERTY(BlueprintAssignable, Category = "Instant Actions")
	FOnInstantActionExecuted OnActionExecuted;

	/** Re-sends the action list to the bridge. Called automatically. */
	void RefreshActions();

	/**
	 * Runs an editor UI command by its binding context and name, e.g. "LevelEditor.Save" or
	 * "EditorViewport.LitMode". Alternatives can be separated by '|'. Returns false when no
	 * editor command list could execute it.
	 */
	bool ExecuteUICommand(const FString& QualifiedCommandNames);

	/** Opens a level by package name (e.g. /Game/Maps/Main), asking to save modified packages first. */
	bool OpenLevel(const FString& PackageName);

private:
	/** Editor status, events and levels for the Logi plugin (InstantActionsEditorState.cpp). */
	TSharedPtr<class FInstantActionsEditorState> EditorState;
	struct FRegisteredAction
	{
		FInstantActionInfo Info;
		TFunction<void()> Native;
		FInstantActionDynamicDelegate Dynamic;
	};

	void HandleSettingsChanged(UObject* Settings, FPropertyChangedEvent& Event);
	void UpdateBridgeState();
	void Notify(const FString& Text) const;

	TMap<FString, FRegisteredAction> RegisteredActions;
	TSharedPtr<FInstantActionsServer> Server;
	FDelegateHandle SettingsChangedHandle;
};
