#pragma once

#include "CoreMinimal.h"
#include "Engine/DeveloperSettings.h"
#include "InstantActionsTypes.h"
#include "UObject/SoftObjectPath.h"
#include "UObject/SoftObjectPtr.h"
#include "InstantActionsSettings.generated.h"

class UWorld;

/**
 * Editor Preferences / Project Settings page: Plugins > Instant Actions.
 * Stored per user and per project (Saved/Config/.../EditorPerProjectUserSettings.ini).
 */
UCLASS(config = EditorPerProjectUserSettings, meta = (DisplayName = "Instant Actions"))
class INSTANTACTIONS_API UInstantActionsSettings : public UDeveloperSettings
{
	GENERATED_BODY()

public:
	virtual FName GetContainerName() const override { return TEXT("Project"); }
	virtual FName GetCategoryName() const override { return TEXT("Plugins"); }
	virtual FName GetSectionName() const override { return TEXT("InstantActions"); }

#if WITH_EDITOR
	virtual FText GetSectionText() const override { return NSLOCTEXT("InstantActions", "SectionText", "Instant Actions"); }
	virtual FText GetSectionDescription() const override { return NSLOCTEXT("InstantActions", "SectionDesc", "Actions exposed to the Logitech Options+ Actions Ring."); }
#endif

	/** Accept connections from the Logi plugin (localhost only, token protected). */
	UPROPERTY(config, EditAnywhere, Category = "General")
	bool bEnableBridge = true;

	/** Expose the built-in editor actions (Play/Stop, Save All, Live Coding, ...). */
	UPROPERTY(config, EditAnywhere, Category = "General")
	bool bIncludeBuiltInActions = true;

	/** Show a small editor toast when an action is triggered from the ring. */
	UPROPERTY(config, EditAnywhere, Category = "General")
	bool bShowNotifications = true;

	/** Levels that always come first in the Levels list of the ring, in this order. The levels opened last follow them. */
	UPROPERTY(config, EditAnywhere, Category = "Levels")
	TArray<TSoftObjectPtr<UWorld>> PinnedLevels;

	/** Assets in the Favorites folder of the ring (Content Browser favorite folders are shown there too). */
	UPROPERTY(config, EditAnywhere, Category = "Favorites")
	TArray<FSoftObjectPath> FavoriteAssets;

	/** Your own actions. */
	UPROPERTY(config, EditAnywhere, Category = "Actions", meta = (TitleProperty = "DisplayName"))
	TArray<FInstantActionDefinition> Actions;
};
