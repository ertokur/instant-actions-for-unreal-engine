#pragma once

#include "CoreMinimal.h"
#include "Engine/EngineTypes.h"
#include "InstantActionsTypes.generated.h"

/** What a user-defined action does when it is triggered from the Actions Ring. */
UENUM(BlueprintType)
enum class EInstantActionType : uint8
{
	/** One or more console commands (one per line). */
	ConsoleCommand UMETA(DisplayName = "Console Command"),
	/** Python code (single or multi-line). Requires the Python Editor Script Plugin. */
	PythonCode UMETA(DisplayName = "Python Code"),
	/** A .py file on disk. Requires the Python Editor Script Plugin. */
	PythonFile UMETA(DisplayName = "Python Script File"),
	/** Editor Utility Blueprint (runs it) or Editor Utility Widget (opens its tab). */
	EditorUtility UMETA(DisplayName = "Editor Utility (Blueprint / Widget)"),
};

/** An action defined in Project Settings > Plugins > Instant Actions. */
USTRUCT(BlueprintType)
struct INSTANTACTIONS_API FInstantActionDefinition
{
	GENERATED_BODY()

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	bool bEnabled = true;

	/** Stable unique id. Logi Options+ stores this id in the ring, so do not change it after assigning the action. Leave empty to derive it from the display name. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString Id;

	/** Name shown in Logi Options+ and on the Actions Ring bubble. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString DisplayName;

	/** Folder in the Logi Options+ action list. Use ### for sub-folders, e.g. "Lighting###Bake". */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString Group = TEXT("Custom");

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString Description;

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	EInstantActionType Type = EInstantActionType::ConsoleCommand;

	/** Console commands (one per line) or Python code, depending on Type. For Python File this is an optional argument string. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action", meta = (MultiLine = true, EditCondition = "Type != EInstantActionType::EditorUtility"))
	FString Command;

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action", meta = (FilePathFilter = "py", EditCondition = "Type == EInstantActionType::PythonFile"))
	FFilePath ScriptFile;

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action", meta = (AllowedClasses = "/Script/Blutility.EditorUtilityBlueprint,/Script/Blutility.EditorUtilityWidgetBlueprint", EditCondition = "Type == EInstantActionType::EditorUtility"))
	FSoftObjectPath EditorUtilityAsset;

	/** Optional PNG/SVG icon shown on the ring bubble (absolute path, or relative to the project directory). */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action", meta = (FilePathFilter = "Icon files (*.png;*.svg)|*.png;*.svg"))
	FFilePath IconFile;
};

/** Public description of an action, as it is sent to the Logi plugin. Used for C++/Blueprint registration. */
USTRUCT(BlueprintType)
struct INSTANTACTIONS_API FInstantActionInfo
{
	GENERATED_BODY()

	/** Stable unique id. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString Id;

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString DisplayName;

	/** Folder in the Logi Options+ action list. Use ### for sub-folders. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString Group = TEXT("Custom");

	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString Description;

	/** Optional absolute path to a PNG/SVG icon. */
	UPROPERTY(EditAnywhere, BlueprintReadWrite, Category = "Action")
	FString IconPath;
};
