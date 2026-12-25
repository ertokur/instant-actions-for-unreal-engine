#pragma once

#include "CoreMinimal.h"

class FJsonObject;

/**
 * Lists behind the ring folders (recent assets, favorites, window layouts, camera bookmarks) and the
 * values changed by dials. Game thread only.
 */
namespace InstantActionsLists
{
	/** {"recent":[{"id","name"}],"favorites":[...],"layouts":[...],"bookmarks":[...]} */
	FString BuildJson();

	/** Opens / applies an item of a list. "bookmarks" also accepts "add": saves the view to the first free slot. */
	bool Run(const FString& List, const FString& Id);

	/** Adds the assets selected in the Content Browser to the favorites, or removes them when all are there already. */
	void ToggleSelectedFavorites();

	/** Turns a dial by Delta steps: "cameraSpeed" or "bookmark". */
	bool TurnDial(const FString& Dial, int32 Delta);

	/** Current values shown next to the dials. */
	TSharedRef<FJsonObject> BuildDialValues();
}
