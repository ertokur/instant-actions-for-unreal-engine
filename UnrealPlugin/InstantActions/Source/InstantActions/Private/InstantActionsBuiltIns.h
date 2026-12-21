#pragma once

#include "CoreMinimal.h"
#include "InstantActionsTypes.h"

class UWorld;

struct FInstantBuiltInAction
{
	FInstantActionInfo Info;
	TFunction<void()> Execute;
};

namespace InstantActionsBuiltIns
{
	/** Built-in editor actions (ids start with "ue."). */
	const TArray<FInstantBuiltInAction>& Get();

	/** PIE world if playing, editor world otherwise. */
	UWorld* GetCommandWorld();

	/** Executes a console command in the best world context (PIE first). */
	void ExecConsoleCommand(const FString& Command);
}
