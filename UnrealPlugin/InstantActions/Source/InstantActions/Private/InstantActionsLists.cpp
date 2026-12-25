#include "InstantActionsLists.h"

#include "InstantActionsEditorState.h"
#include "InstantActionsLog.h"
#include "InstantActionsSettings.h"

#if ENGINE_MAJOR_VERSION >= 5
#include "AssetRegistry/AssetData.h"
#include "AssetRegistry/AssetRegistryModule.h"
#else
#include "AssetData.h"
#include "AssetRegistryModule.h"
#endif
#include "Bookmarks/IBookmarkTypeTools.h"
#include "Containers/Ticker.h"
#include "ContentBrowserModule.h"
#include "Dom/JsonObject.h"
#include "Editor.h"
#include "Engine/BookmarkBase.h"
#include "Engine/World.h"
#include "Framework/Docking/TabManager.h"
#include "HAL/FileManager.h"
#include "IContentBrowserSingleton.h"
#include "LevelEditor.h"
#include "LevelEditorViewport.h"
#include "MRUFavoritesList.h"
#include "Misc/ConfigCacheIni.h"
#include "Misc/PackageName.h"
#include "Misc/Paths.h"
#include "Modules/ModuleManager.h"
#include "Policies/CondensedJsonPrintPolicy.h"
#include "SLevelViewport.h"
#include "Serialization/JsonSerializer.h"
#include "Serialization/JsonWriter.h"
#include "Subsystems/AssetEditorSubsystem.h"
#include "UnrealEdGlobals.h"
#include "UnrealEdMisc.h"
#include "UObject/UnrealType.h"

// The camera speed became a plain number (it was an index of a preset) in UE 5.7.
#define INSTANTACTIONS_FLOAT_CAMERA_SPEED (ENGINE_MAJOR_VERSION > 5 || (ENGINE_MAJOR_VERSION == 5 && ENGINE_MINOR_VERSION >= 7))

namespace InstantActionsLists
{
	static const TCHAR* FolderPrefix = TEXT("folder:");
	static const TCHAR* AssetPrefix = TEXT("asset:");
	static const TCHAR* AddBookmarkId = TEXT("add");
	static constexpr int32 MaxRecentAssets = 24;

	using FJsonItems = TArray<TSharedPtr<FJsonValue>>;

	static void AddItem(FJsonItems& Items, const FString& Id, const FString& Name)
	{
		TSharedRef<FJsonObject> Item = MakeShared<FJsonObject>();
		Item->SetStringField(TEXT("id"), Id);
		Item->SetStringField(TEXT("name"), Name);
		Items.Add(MakeShared<FJsonValueObject>(Item));
	}

	static FLevelEditorViewportClient* GetViewportClient()
	{
		if (!FModuleManager::Get().IsModuleLoaded(TEXT("LevelEditor")))
		{
			return nullptr;
		}
		TSharedPtr<SLevelViewport> Viewport = FModuleManager::GetModuleChecked<FLevelEditorModule>(TEXT("LevelEditor")).GetFirstActiveLevelViewport();
		return Viewport.IsValid() ? &Viewport->GetLevelViewportClient() : nullptr;
	}

	// ------------------------------------------------------------------ assets

	static TArray<FAssetData> FindAssets(const FString& PackageName)
	{
		TArray<FAssetData> Assets;
		FModuleManager::LoadModuleChecked<FAssetRegistryModule>(TEXT("AssetRegistry")).Get().GetAssetsByPackageName(FName(*PackageName), Assets);
		return Assets;
	}

	static FMainMRUFavoritesList* GetRecentList()
	{
#if ENGINE_MAJOR_VERSION >= 5
		UAssetEditorSubsystem* AssetEditors = GEditor->GetEditorSubsystem<UAssetEditorSubsystem>();
		return AssetEditors ? AssetEditors->GetRecentlyOpenedAssets() : nullptr;
#else
		return FModuleManager::LoadModuleChecked<FContentBrowserModule>(TEXT("ContentBrowser")).GetRecentlyOpenedAssets();
#endif
	}

	static void GatherRecent(FJsonItems& Items)
	{
		const FMainMRUFavoritesList* Recent = GetRecentList();
		for (int32 Index = 0; Recent && Index < Recent->GetNumItems() && Items.Num() < MaxRecentAssets; ++Index)
		{
			const FString& PackageName = Recent->GetMRUItem(Index);
			if (FindAssets(PackageName).Num() > 0) // skip deleted assets
			{
				AddItem(Items, PackageName, FPackageName::GetShortName(PackageName));
			}
		}
	}

	/** Folders marked as favorites in the Content Browser. */
	static TArray<FString> GetFavoriteFolders()
	{
		TArray<FString> Folders;

		// UE 5.8: a config object of the ContentBrowser module (private class, hence reflection).
		if (const UClass* SettingsClass = FindObject<UClass>(nullptr, TEXT("/Script/ContentBrowser.ContentBrowserFavoriteProjectSettings")))
		{
			const FArrayProperty* ItemsProperty = FindFProperty<FArrayProperty>(SettingsClass, TEXT("FavoriteItems"));
			const FStructProperty* ItemProperty = ItemsProperty ? CastField<FStructProperty>(ItemsProperty->Inner) : nullptr;
			const FStrProperty* PathProperty = ItemProperty ? FindFProperty<FStrProperty>(ItemProperty->Struct, TEXT("Path")) : nullptr;
			if (PathProperty)
			{
				FScriptArrayHelper_InContainer Array(ItemsProperty, SettingsClass->GetDefaultObject());
				for (int32 Index = 0; Index < Array.Num(); ++Index)
				{
					Folders.Add(PathProperty->GetPropertyValue_InContainer(Array.GetRawPtr(Index)));
				}
			}
		}

		// Older versions: the Content Browser writes them to its section of the per-project settings.
		if (Folders.Num() == 0)
		{
			FString Joined;
			if (GConfig->GetString(TEXT("ContentBrowser"), TEXT("FavoritePaths"), Joined, GEditorPerProjectIni))
			{
				Joined.ParseIntoArray(Folders, TEXT(","), true);
			}
		}

		for (FString& Folder : Folders)
		{
			Folder.RemoveFromStart(TEXT("/All")); // virtual path -> /Game/...
		}
		return Folders;
	}

	static void GatherFavorites(FJsonItems& Items)
	{
		for (const FSoftObjectPath& Asset : GetDefault<UInstantActionsSettings>()->FavoriteAssets)
		{
			if (Asset.IsValid())
			{
				AddItem(Items, AssetPrefix + Asset.GetLongPackageName(), Asset.GetAssetName());
			}
		}
		for (const FString& Folder : GetFavoriteFolders())
		{
			AddItem(Items, FolderPrefix + Folder, FPaths::GetCleanFilename(Folder));
		}
	}

	static bool OpenAsset(const FString& PackageName)
	{
		const TArray<FAssetData> Assets = FindAssets(PackageName);
		UObject* Asset = Assets.Num() > 0 ? Assets[0].GetAsset() : nullptr;
		if (!Asset)
		{
			return false;
		}
		if (Asset->IsA<UWorld>())
		{
			return FInstantActionsEditorState::OpenLevel(PackageName);
		}
		UAssetEditorSubsystem* AssetEditors = GEditor->GetEditorSubsystem<UAssetEditorSubsystem>();
		return AssetEditors && AssetEditors->OpenEditorForAsset(Asset);
	}

	static bool OpenFavorite(const FString& Id)
	{
		FString Path = Id;
		if (Path.RemoveFromStart(FolderPrefix))
		{
			FModuleManager::LoadModuleChecked<FContentBrowserModule>(TEXT("ContentBrowser")).Get().SyncBrowserToFolders(TArray<FString>{Path});
			return true;
		}
		return Path.RemoveFromStart(AssetPrefix) && OpenAsset(Path);
	}

	void ToggleSelectedFavorites()
	{
		TArray<FAssetData> Selected;
		FModuleManager::LoadModuleChecked<FContentBrowserModule>(TEXT("ContentBrowser")).Get().GetSelectedAssets(Selected);
		if (Selected.Num() == 0)
		{
			UE_LOG(LogInstantActions, Display, TEXT("Select assets in the Content Browser to add them to the favorites."));
			return;
		}

		TArray<FSoftObjectPath> Paths;
		for (const FAssetData& Asset : Selected)
		{
			Paths.Emplace(Asset.PackageName.ToString() + TEXT(".") + Asset.AssetName.ToString());
		}

		UInstantActionsSettings* Settings = GetMutableDefault<UInstantActionsSettings>();
		const bool bRemove = !Paths.ContainsByPredicate([Settings](const FSoftObjectPath& Path) { return !Settings->FavoriteAssets.Contains(Path); });
		for (const FSoftObjectPath& Path : Paths)
		{
			if (bRemove)
			{
				Settings->FavoriteAssets.Remove(Path);
			}
			else
			{
				Settings->FavoriteAssets.AddUnique(Path);
			}
		}
		Settings->SaveConfig();
	}

	// ------------------------------------------------------------------ window layouts

	/** Files offered by Window > Load Layout. Rescanned every few seconds at most. */
	static const TArray<FString>& GetLayoutFiles()
	{
		static TArray<FString> Files;
		static double LastScan = -1000.0;

		const double Now = FPlatformTime::Seconds();
		if (Now - LastScan > 5.0)
		{
			LastScan = Now;
			Files.Reset();
			for (const FString& Dir : {FPaths::EngineDefaultLayoutDir(), FPaths::EngineProjectLayoutDir(), FPaths::EngineUserLayoutDir()})
			{
				TArray<FString> Names;
				IFileManager::Get().FindFiles(Names, *FPaths::Combine(Dir, TEXT("*.ini")), true, false);
				Names.Sort();
				for (const FString& Name : Names)
				{
					Files.AddUnique(FPaths::ConvertRelativePathToFull(FPaths::Combine(Dir, Name)));
				}
			}
		}
		return Files;
	}

	static void GatherLayouts(FJsonItems& Items)
	{
		for (const FString& File : GetLayoutFiles())
		{
			AddItem(Items, File, FName::NameToDisplayString(FPaths::GetBaseFilename(File), false));
		}
	}

	/** The same steps as Window > Load Layout (FLayoutsMenuLoad, private to the MainFrame module). */
	static void ApplyLayout(const FString& File)
	{
		if (GEditor->PlayWorld || IFileManager::Get().Copy(*GEditorLayoutIni, *File, true, true, false) != COPY_OK)
		{
			UE_LOG(LogInstantActions, Warning, TEXT("Could not load the window layout %s"), *File);
			return;
		}
		GConfig->UnloadFile(GEditorLayoutIni); // read the new file, not the cached one

		UAssetEditorSubsystem* AssetEditors = GEditor->GetEditorSubsystem<UAssetEditorSubsystem>();
		const bool bRestoreAssetEditors = AssetEditors && AssetEditors->GetAllEditedAssets().Num() > 0;

#if ENGINE_MAJOR_VERSION >= 5
		TOptional<bool> PreviousOverride;
		if (bRestoreAssetEditors)
		{
			AssetEditors->SaveOpenAssetEditors(true);
			PreviousOverride = AssetEditors->GetAutoRestoreAndDisableSavingOverride();
			AssetEditors->SetAutoRestoreAndDisableSavingOverride(true);
		}
		FGlobalTabmanager::Get()->SetCanSavePersistentLayouts(false);
		EditorReinit();
		FGlobalTabmanager::Get()->SetCanSavePersistentLayouts(true);
		if (bRestoreAssetEditors)
		{
			AssetEditors->RestorePreviouslyOpenAssets();
			AssetEditors->SetAutoRestoreAndDisableSavingOverride(PreviousOverride);
		}
#else
		if (bRestoreAssetEditors)
		{
			AssetEditors->SaveOpenAssetEditors(/*bOnShutdown*/ true, /*bCancelIfDebugger*/ false);
			AssetEditors->SetAutoRestoreAndDisableSaving(true);
		}
		FUnrealEdMisc::Get().AllowSavingLayoutOnClose(false);
		EditorReinit();
		FUnrealEdMisc::Get().AllowSavingLayoutOnClose(true);
		if (bRestoreAssetEditors)
		{
			AssetEditors->RestorePreviouslyOpenAssets();
			AssetEditors->SetAutoRestoreAndDisableSaving(false);
		}
#endif

		FGlobalTabmanager::Get()->SaveAllVisualState();
		GConfig->Flush(true, GEditorLayoutIni);
	}

	static bool LoadLayout(const FString& File)
	{
		if (GEditor->PlayWorld || !GetLayoutFiles().Contains(File))
		{
			return false;
		}

		// Rebuilds every editor window, so it runs from the main loop, not from inside another task.
		const FTickerDelegate Apply = FTickerDelegate::CreateLambda([File](float)
		{
			ApplyLayout(File);
			return false;
		});
#if ENGINE_MAJOR_VERSION >= 5
		FTSTicker::GetCoreTicker().AddTicker(Apply);
#else
		FTicker::GetCoreTicker().AddTicker(Apply);
#endif
		return true;
	}

	// ------------------------------------------------------------------ camera bookmarks

	static TArray<int32> GetBookmarks(FLevelEditorViewportClient& Client)
	{
		TArray<int32> Result;
		const int32 Max = static_cast<int32>(IBookmarkTypeTools::Get().GetMaxNumberOfBookmarks(&Client));
		for (int32 Index = 0; Index < Max; ++Index)
		{
			if (IBookmarkTypeTools::Get().CheckBookmark(Index, &Client))
			{
				Result.Add(Index);
			}
		}
		return Result;
	}

	static int32 LastBookmark = INDEX_NONE;

	static void JumpToBookmark(FLevelEditorViewportClient& Client, int32 Index)
	{
		IBookmarkTypeTools::Get().JumpToBookmark(Index, TSharedPtr<FBookmarkBaseJumpToSettings>(), &Client);
		Client.Invalidate();
		LastBookmark = Index;
	}

	static void GatherBookmarks(FJsonItems& Items)
	{
		if (FLevelEditorViewportClient* Client = GetViewportClient())
		{
			for (const int32 Index : GetBookmarks(*Client))
			{
				AddItem(Items, FString::FromInt(Index), FString::FromInt(Index));
			}
		}
	}

	static bool RunBookmark(const FString& Id)
	{
		FLevelEditorViewportClient* Client = GetViewportClient();
		if (!Client)
		{
			return false;
		}

		const TArray<int32> Existing = GetBookmarks(*Client);
		if (Id == AddBookmarkId)
		{
			const int32 Max = static_cast<int32>(IBookmarkTypeTools::Get().GetMaxNumberOfBookmarks(Client));
			for (int32 Step = 1; Step <= Max; ++Step)
			{
				const int32 Index = Step % Max; // 1, 2, ... 9, 0 - the order of the number keys
				if (!Existing.Contains(Index))
				{
					IBookmarkTypeTools::Get().CreateOrSetBookmark(Index, Client);
					LastBookmark = Index;
					return true;
				}
			}
			return false; // all slots are taken
		}

		const int32 Index = Id.IsNumeric() ? FCString::Atoi(*Id) : INDEX_NONE;
		if (!Existing.Contains(Index))
		{
			return false;
		}
		JumpToBookmark(*Client, Index);
		return true;
	}

	// ------------------------------------------------------------------ public

	FString BuildJson()
	{
		TSharedRef<FJsonObject> Lists = MakeShared<FJsonObject>();
		const auto Add = [&Lists](const TCHAR* Name, void (*Gather)(FJsonItems&))
		{
			FJsonItems Items;
			Gather(Items);
			Lists->SetArrayField(Name, Items);
		};
		Add(TEXT("recent"), &GatherRecent);
		Add(TEXT("favorites"), &GatherFavorites);
		Add(TEXT("layouts"), &GatherLayouts);
		Add(TEXT("bookmarks"), &GatherBookmarks);

		FString Json;
		TSharedRef<TJsonWriter<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>> Writer = TJsonWriterFactory<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>::Create(&Json);
		FJsonSerializer::Serialize(Lists, Writer);
		return Json;
	}

	bool Run(const FString& List, const FString& Id)
	{
		if (!GEditor)
		{
			return false;
		}
		if (List == TEXT("recent"))
		{
			return OpenAsset(Id);
		}
		if (List == TEXT("favorites"))
		{
			return OpenFavorite(Id);
		}
		if (List == TEXT("layouts"))
		{
			return LoadLayout(Id);
		}
		return List == TEXT("bookmarks") && RunBookmark(Id);
	}

	bool TurnDial(const FString& Dial, int32 Delta)
	{
		FLevelEditorViewportClient* Client = GEditor ? GetViewportClient() : nullptr;
		if (!Client || Delta == 0)
		{
			return false;
		}

		if (Dial == TEXT("cameraSpeed"))
		{
#if INSTANTACTIONS_FLOAT_CAMERA_SPEED
			FEditorViewportCameraSpeedSettings Speed = Client->GetCameraSpeedSettings();
			Speed.SetCurrentSpeed(Speed.GetCurrentSpeed() * FMath::Pow(1.15f, static_cast<float>(Delta)));
			Client->SetCameraSpeedSettings(Speed);
#else
			Client->SetCameraSpeedSetting(FMath::Clamp(Client->GetCameraSpeedSetting() + Delta, 1, static_cast<int32>(FEditorViewportClient::MaxCameraSpeeds)));
#endif
			return true;
		}

		if (Dial == TEXT("bookmark"))
		{
			const TArray<int32> Existing = GetBookmarks(*Client);
			if (Existing.Num() == 0)
			{
				return false;
			}
			const int32 Current = Existing.Find(LastBookmark);
			const int32 Next = Current == INDEX_NONE ? (Delta > 0 ? 0 : Existing.Num() - 1) : Current + (Delta > 0 ? 1 : -1);
			JumpToBookmark(*Client, Existing[(Next + Existing.Num()) % Existing.Num()]);
			return true;
		}

		return false;
	}

	TSharedRef<FJsonObject> BuildDialValues()
	{
		TSharedRef<FJsonObject> Values = MakeShared<FJsonObject>();
		Values->SetStringField(TEXT("grid"), FString::SanitizeFloat(GEditor->GetGridSize(), 0));
		Values->SetStringField(TEXT("rotationGrid"), FString::SanitizeFloat(GEditor->GetRotGridSize().Yaw, 0));
		if (FLevelEditorViewportClient* Client = GetViewportClient())
		{
#if INSTANTACTIONS_FLOAT_CAMERA_SPEED
			const float Speed = Client->GetCameraSpeedSettings().GetCurrentSpeed();
			Values->SetStringField(TEXT("cameraSpeed"), FString::SanitizeFloat(FMath::RoundToFloat(Speed * 100.0f) / 100.0f, 0));
#else
			Values->SetStringField(TEXT("cameraSpeed"), FString::FromInt(Client->GetCameraSpeedSetting()));
#endif
		}
		if (LastBookmark != INDEX_NONE)
		{
			Values->SetStringField(TEXT("bookmark"), FString::FromInt(LastBookmark));
		}
		return Values;
	}
}
