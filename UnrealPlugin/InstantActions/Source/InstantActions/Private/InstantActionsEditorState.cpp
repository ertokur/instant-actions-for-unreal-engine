#include "InstantActionsEditorState.h"

#include "InstantActionsLists.h"
#include "InstantActionsLog.h"
#include "InstantActionsServer.h"
#include "InstantActionsSettings.h"

#if ENGINE_MAJOR_VERSION >= 5
#include "AssetRegistry/AssetData.h"
#include "AssetRegistry/AssetRegistryModule.h"
#else
#include "AssetData.h"
#include "AssetRegistryModule.h"
#endif
#include "Dom/JsonObject.h"
#include "Editor.h"
#include "Engine/Blueprint.h"
#include "Engine/World.h"
#include "FileHelpers.h"
#include "Framework/Commands/InputBindingManager.h"
#include "Framework/Commands/UICommandInfo.h"
#include "Framework/Commands/UICommandList.h"
#include "Framework/Docking/TabManager.h"
#include "Interfaces/IMainFrameModule.h"
#include "Kismet2/DebuggerCommands.h"
#include "LevelEditor.h"
#include "Misc/OutputDevice.h"
#include "Misc/OutputDeviceRedirector.h"
#include "Misc/PackageName.h"
#include "Modules/ModuleManager.h"
#include "Policies/CondensedJsonPrintPolicy.h"
#include "SEditorViewport.h"
#include "SLevelViewport.h"
#include "Serialization/JsonSerializer.h"
#include "Serialization/JsonWriter.h"

#if PLATFORM_WINDOWS
#include "ILiveCodingModule.h"
#endif

#include <atomic>

/** Counts errors written to the log (any thread) and notices Live Coding failures. */
class FInstantActionsLogCapture : public FOutputDevice
{
public:
	std::atomic<int32> ErrorCount{0};
	std::atomic<bool> bLiveCodingFailed{false};

	virtual void Serialize(const TCHAR* V, ELogVerbosity::Type Verbosity, const FName& Category) override
	{
		const ELogVerbosity::Type Level = static_cast<ELogVerbosity::Type>(Verbosity & ELogVerbosity::VerbosityMask);
		if (Level != ELogVerbosity::Error && Level != ELogVerbosity::Fatal)
		{
			return;
		}

		static const FName LiveCodingCategory(TEXT("LogLiveCoding"));
		if (Category == LiveCodingCategory)
		{
			bLiveCodingFailed = true;
		}
		++ErrorCount;
	}

	virtual bool CanBeUsedOnAnyThread() const override { return true; }
};

namespace InstantActionsEditorStatePrivate
{
	static const FName LiveCodingModuleName(TEXT("LiveCoding"));
	static TWeakPtr<FInstantActionsLogCapture> ActiveLogCapture;

	FString ToJson(const TSharedRef<FJsonObject>& Object)
	{
		FString Out;
		TSharedRef<TJsonWriter<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>> Writer = TJsonWriterFactory<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>::Create(&Out);
		FJsonSerializer::Serialize(Object, Writer);
		return Out;
	}

	/** Every command list that can run level editor commands, most specific first. */
	void GatherCommandLists(TArray<TSharedPtr<FUICommandList>>& OutLists)
	{
		if (FPlayWorldCommands::GlobalPlayWorldActions.IsValid())
		{
			OutLists.Add(FPlayWorldCommands::GlobalPlayWorldActions);
		}

		if (FModuleManager::Get().IsModuleLoaded(TEXT("LevelEditor")))
		{
			FLevelEditorModule& LevelEditor = FModuleManager::GetModuleChecked<FLevelEditorModule>(TEXT("LevelEditor"));
			TSharedPtr<SLevelViewport> Viewport = LevelEditor.GetFirstActiveLevelViewport();
			if (Viewport.IsValid())
			{
				// SLevelViewport and its SEditorViewport base each keep a command list.
				OutLists.Add(Viewport->GetCommandList());
				OutLists.Add(Viewport->SEditorViewport::GetCommandList());
			}
			OutLists.Add(LevelEditor.GetGlobalLevelEditorActions());
		}

		if (FModuleManager::Get().IsModuleLoaded(TEXT("MainFrame")))
		{
			OutLists.Add(IMainFrameModule::Get().GetMainFrameCommandBindings());
		}
	}

	TSharedPtr<FUICommandInfo> FindCommand(const FString& QualifiedName)
	{
		FString Context, Name;
		if (!QualifiedName.Split(TEXT("."), &Context, &Name))
		{
			return nullptr;
		}
		return FInputBindingManager::Get().FindCommandInContext(FName(*Context), FName(*Name));
	}

	FString CurrentPieState()
	{
		if (!GEditor || !GEditor->PlayWorld)
		{
			return TEXT("none");
		}
		return GEditor->bIsSimulatingInEditor ? TEXT("simulate") : TEXT("play");
	}

	bool IsLiveCodingCompiling()
	{
#if PLATFORM_WINDOWS
		if (ILiveCodingModule* LiveCoding = FModuleManager::GetModulePtr<ILiveCodingModule>(LiveCodingModuleName))
		{
			return LiveCoding->IsCompiling();
		}
#endif
		return false;
	}
}

FInstantActionsEditorState::FInstantActionsEditorState(TFunction<TSharedPtr<FInstantActionsServer>()> InGetServer)
	: GetServer(MoveTemp(InGetServer))
{
	using namespace InstantActionsEditorStatePrivate;

	LogCapture = MakeShared<FInstantActionsLogCapture>();
	ActiveLogCapture = LogCapture;
	GLog->AddOutputDevice(LogCapture.Get());

	FAssetRegistryModule& AssetRegistryModule = FModuleManager::LoadModuleChecked<FAssetRegistryModule>(TEXT("AssetRegistry"));
	IAssetRegistry& AssetRegistry = AssetRegistryModule.Get();
	AssetAddedHandle = AssetRegistry.OnAssetAdded().AddLambda([this](const FAssetData&) { bLevelsDirty = true; });
	AssetRemovedHandle = AssetRegistry.OnAssetRemoved().AddLambda([this](const FAssetData&) { bLevelsDirty = true; });
	AssetRenamedHandle = AssetRegistry.OnAssetRenamed().AddLambda([this](const FAssetData&, const FString&) { bLevelsDirty = true; });
	FilesLoadedHandle = AssetRegistry.OnFilesLoaded().AddLambda([this]() { bLevelsDirty = true; });

#if PLATFORM_WINDOWS
	if (ILiveCodingModule* LiveCoding = FModuleManager::GetModulePtr<ILiveCodingModule>(LiveCodingModuleName))
	{
		PatchCompleteHandle = LiveCoding->GetOnPatchCompleteDelegate().AddRaw(this, &FInstantActionsEditorState::OnPatchComplete);
	}
#endif

	if (GEditor)
	{
		BlueprintPreCompileHandle = GEditor->OnBlueprintPreCompile().AddRaw(this, &FInstantActionsEditorState::OnBlueprintPreCompile);
	}

	LastErrorCount = LogCapture->ErrorCount;

#if ENGINE_MAJOR_VERSION >= 5
	TickerHandle = FTSTicker::GetCoreTicker().AddTicker(FTickerDelegate::CreateRaw(this, &FInstantActionsEditorState::Tick), 0.2f);
#else
	TickerHandle = FTicker::GetCoreTicker().AddTicker(FTickerDelegate::CreateRaw(this, &FInstantActionsEditorState::Tick), 0.2f);
#endif
}

FInstantActionsEditorState::~FInstantActionsEditorState()
{
	using namespace InstantActionsEditorStatePrivate;

#if ENGINE_MAJOR_VERSION >= 5
	FTSTicker::GetCoreTicker().RemoveTicker(TickerHandle);
#else
	FTicker::GetCoreTicker().RemoveTicker(TickerHandle);
#endif

#if PLATFORM_WINDOWS
	if (ILiveCodingModule* LiveCoding = FModuleManager::GetModulePtr<ILiveCodingModule>(LiveCodingModuleName))
	{
		LiveCoding->GetOnPatchCompleteDelegate().Remove(PatchCompleteHandle);
	}
#endif

	if (GEditor)
	{
		GEditor->OnBlueprintPreCompile().Remove(BlueprintPreCompileHandle);
	}

	if (FModuleManager::Get().IsModuleLoaded(TEXT("AssetRegistry")))
	{
		IAssetRegistry& AssetRegistry = FModuleManager::GetModuleChecked<FAssetRegistryModule>(TEXT("AssetRegistry")).Get();
		AssetRegistry.OnAssetAdded().Remove(AssetAddedHandle);
		AssetRegistry.OnAssetRemoved().Remove(AssetRemovedHandle);
		AssetRegistry.OnAssetRenamed().Remove(AssetRenamedHandle);
		AssetRegistry.OnFilesLoaded().Remove(FilesLoadedHandle);
	}

	if (GLog && LogCapture.IsValid())
	{
		GLog->RemoveOutputDevice(LogCapture.Get());
	}
}

bool FInstantActionsEditorState::Tick(float /*DeltaTime*/)
{
	using namespace InstantActionsEditorStatePrivate;

	TSharedPtr<FInstantActionsServer> Server = GetServer();
	if (!Server.IsValid() || !GEditor)
	{
		return true;
	}

	const FString PieState = CurrentPieState();
	const bool bCompiling = IsLiveCodingCompiling();

	UpdateEvents(*Server, PieState, bCompiling);
	UpdateCompiledBlueprints();

	const double Now = FPlatformTime::Seconds();
	TArray<FString> Commands;
	if (Server->GetWatchedCommands(Commands))
	{
		UpdateStatus(*Server, Commands, PieState, bCompiling);
		if (Now - LastListsUpdate > 1.0)
		{
			Server->SetLists(InstantActionsLists::BuildJson());
			LastListsUpdate = Now;
		}
	}

	const TArray<FString> NewPinnedLevels = GetPinnedLevels();
	if (NewPinnedLevels != PinnedLevels)
	{
		PinnedLevels = NewPinnedLevels;
		bLevelsDirty = true;
	}
	if (bLevelsDirty && Now - LastLevelsUpdate > 2.0)
	{
		UpdateLevels(*Server);
		LastLevelsUpdate = Now;
	}

	return true;
}

void FInstantActionsEditorState::UpdateEvents(FInstantActionsServer& Server, const FString& PieState, bool bCompiling)
{
	if (PieState != LastPieState)
	{
		if (LastPieState == TEXT("none"))
		{
			Server.PushEvent(TEXT("pieStarted"));
		}
		else if (PieState == TEXT("none"))
		{
			Server.PushEvent(TEXT("pieStopped"));
		}
		LastPieState = PieState;
	}

	if (bCompiling && !bWasCompiling)
	{
		bPatchedDuringCompile = false;
		LogCapture->bLiveCodingFailed = false;
	}
	else if (!bCompiling && bWasCompiling)
	{
		if (LogCapture->bLiveCodingFailed)
		{
			LastCompile = TEXT("failed");
			Server.PushEvent(TEXT("compileFailed"));
		}
		else if (bPatchedDuringCompile)
		{
			LastCompile = TEXT("succeeded");
			Server.PushEvent(TEXT("compileSucceeded"));
		}
		LastErrorCount = LogCapture->ErrorCount; // compile errors already reported above
	}
	bWasCompiling = bCompiling;

	const int32 Errors = LogCapture->ErrorCount;
	LastErrorCount = FMath::Min(LastErrorCount, Errors); // the counter was reset
	if (Errors > LastErrorCount)
	{
		const double Now = FPlatformTime::Seconds();
		if (!bCompiling && Now - LastErrorEventTime > 3.0)
		{
			Server.PushEvent(TEXT("logError"));
			LastErrorEventTime = Now;
		}
		LastErrorCount = Errors;
	}
}

void FInstantActionsEditorState::OnBlueprintPreCompile(UBlueprint* Blueprint)
{
	CompiledBlueprints.AddUnique(Blueprint);
}

void FInstantActionsEditorState::UpdateCompiledBlueprints()
{
	if (CompiledBlueprints.Num() == 0)
	{
		return;
	}

	// The result is in the Blueprint's status by the tick after the compilation.
	bool bFailed = false;
	for (const TWeakObjectPtr<UBlueprint>& Blueprint : CompiledBlueprints)
	{
		bFailed |= Blueprint.IsValid() && Blueprint->Status == BS_Error;
	}
	CompiledBlueprints.Reset();
	LastCompile = bFailed ? TEXT("failed") : TEXT("succeeded");
}

void FInstantActionsEditorState::ShowErrors()
{
	FGlobalTabmanager::Get()->TryInvokeTab(FTabId(FName(TEXT("OutputLog"))));
	if (TSharedPtr<FInstantActionsLogCapture> Capture = InstantActionsEditorStatePrivate::ActiveLogCapture.Pin())
	{
		Capture->ErrorCount = 0;
	}
}

void FInstantActionsEditorState::UpdateStatus(FInstantActionsServer& Server, const TArray<FString>& Commands, const FString& PieState, bool bCompiling)
{
	using namespace InstantActionsEditorStatePrivate;

	TSharedRef<FJsonObject> Status = MakeShared<FJsonObject>();
	Status->SetStringField(TEXT("pie"), PieState);
	Status->SetBoolField(TEXT("paused"), GEditor->PlayWorld && GEditor->PlayWorld->bDebugPauseExecution);
	Status->SetBoolField(TEXT("compiling"), bCompiling);
	Status->SetStringField(TEXT("compile"), LastCompile);
	Status->SetNumberField(TEXT("errors"), LogCapture->ErrorCount);
	Status->SetObjectField(TEXT("values"), InstantActionsLists::BuildDialValues());

	UWorld* EditorWorld = GEditor->GetEditorWorldContext().World();
	Status->SetStringField(TEXT("level"), EditorWorld ? EditorWorld->GetOutermost()->GetName() : FString());

	TArray<TSharedPtr<FUICommandList>> Lists;
	GatherCommandLists(Lists);

	// "Context.Name": [enabled, checked]; alternatives "A|B" report the first mapped one.
	TSharedRef<FJsonObject> States = MakeShared<FJsonObject>();
	for (const FString& Qualified : Commands)
	{
		TArray<FString> Alternatives;
		Qualified.ParseIntoArray(Alternatives, TEXT("|"));
		bool bFound = false;
		for (const FString& Alternative : Alternatives)
		{
			TSharedPtr<FUICommandInfo> Command = FindCommand(Alternative);
			if (!Command.IsValid())
			{
				continue;
			}
			for (const TSharedPtr<FUICommandList>& List : Lists)
			{
				if (List.IsValid() && List->IsActionMapped(Command))
				{
					const TSharedRef<const FUICommandInfo> Ref = Command.ToSharedRef();
					TArray<TSharedPtr<FJsonValue>> Pair;
					Pair.Add(MakeShared<FJsonValueBoolean>(List->CanExecuteAction(Ref)));
					Pair.Add(MakeShared<FJsonValueBoolean>(List->GetCheckState(Ref) == ECheckBoxState::Checked));
					States->SetArrayField(Qualified, Pair);
					bFound = true;
					break;
				}
			}
			if (bFound)
			{
				break;
			}
		}
	}
	Status->SetObjectField(TEXT("commands"), States);

	Server.SetStatus(ToJson(Status));
}

TArray<FString> FInstantActionsEditorState::GetPinnedLevels()
{
	TArray<FString> Result;
	for (const TSoftObjectPtr<UWorld>& Level : GetDefault<UInstantActionsSettings>()->PinnedLevels)
	{
		if (!Level.IsNull())
		{
			Result.AddUnique(Level.ToSoftObjectPath().GetLongPackageName());
		}
	}
	return Result;
}

void FInstantActionsEditorState::UpdateLevels(FInstantActionsServer& Server)
{
	IAssetRegistry& AssetRegistry = FModuleManager::GetModuleChecked<FAssetRegistryModule>(TEXT("AssetRegistry")).Get();
	if (AssetRegistry.IsLoadingAssets())
	{
		return; // try again on a later tick
	}
	bLevelsDirty = false;

	TArray<FAssetData> Assets;
#if ENGINE_MAJOR_VERSION >= 5
	AssetRegistry.GetAssetsByClass(UWorld::StaticClass()->GetClassPathName(), Assets, false);
#else
	AssetRegistry.GetAssetsByClass(UWorld::StaticClass()->GetFName(), Assets, false);
#endif

	// Pinned levels first, in the order of the settings; they may also come from a plugin.
	const auto PinIndex = [this](const FAssetData& Asset) { return PinnedLevels.IndexOfByKey(Asset.PackageName.ToString()); };
	Assets.RemoveAll([&PinIndex](const FAssetData& Asset)
	{
		return !Asset.PackageName.ToString().StartsWith(TEXT("/Game/")) && PinIndex(Asset) == INDEX_NONE;
	});
	Assets.Sort([&PinIndex](const FAssetData& A, const FAssetData& B)
	{
		const int32 PinA = PinIndex(A);
		const int32 PinB = PinIndex(B);
		if (PinA != PinB)
		{
			return PinB == INDEX_NONE || (PinA != INDEX_NONE && PinA < PinB);
		}
		return A.PackageName.LexicalLess(B.PackageName);
	});

	TArray<TSharedPtr<FJsonValue>> Items;
	for (const FAssetData& Asset : Assets)
	{
		TSharedRef<FJsonObject> Item = MakeShared<FJsonObject>();
		Item->SetStringField(TEXT("path"), Asset.PackageName.ToString());
		// The file name is what people see in the Content Browser (the asset inside may be named differently).
		Item->SetStringField(TEXT("name"), FPackageName::GetShortName(Asset.PackageName));
		if (PinIndex(Asset) != INDEX_NONE)
		{
			Item->SetBoolField(TEXT("pinned"), true);
		}
		Items.Add(MakeShared<FJsonValueObject>(Item));
	}

	FString Json;
	TSharedRef<TJsonWriter<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>> Writer = TJsonWriterFactory<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>::Create(&Json);
	FJsonSerializer::Serialize(Items, Writer);
	Server.SetLevels(Json);
}

bool FInstantActionsEditorState::ExecuteUICommand(const FString& QualifiedCommandNames)
{
	using namespace InstantActionsEditorStatePrivate;

	TArray<TSharedPtr<FUICommandList>> Lists;
	GatherCommandLists(Lists);

	TArray<FString> Alternatives;
	QualifiedCommandNames.ParseIntoArray(Alternatives, TEXT("|"));
	for (const FString& Alternative : Alternatives)
	{
		TSharedPtr<FUICommandInfo> Command = FindCommand(Alternative.TrimStartAndEnd());
		if (!Command.IsValid())
		{
			continue;
		}
		for (const TSharedPtr<FUICommandList>& List : Lists)
		{
			if (List.IsValid() && List->TryExecuteAction(Command.ToSharedRef()))
			{
				UE_LOG(LogInstantActions, Log, TEXT("Executed editor command %s"), *Alternative);
				return true;
			}
		}
	}

	UE_LOG(LogInstantActions, Log, TEXT("Editor command %s is not available right now"), *QualifiedCommandNames);
	return false;
}

bool FInstantActionsEditorState::OpenLevel(const FString& PackageName)
{
	if (!GEditor || GEditor->PlayWorld)
	{
		return false;
	}

	FString Filename;
	if (!FPackageName::TryConvertLongPackageNameToFilename(PackageName, Filename, FPackageName::GetMapPackageExtension()))
	{
		return false;
	}

	// Lets the user save or cancel, like File > Open Level.
	if (!FEditorFileUtils::SaveDirtyPackages(/*bPromptUserToSave*/ true, /*bSaveMapPackages*/ true, /*bSaveContentPackages*/ true))
	{
		return false;
	}

	return FEditorFileUtils::LoadMap(Filename, /*LoadAsTemplate*/ false, /*bShowProgress*/ true);
}
