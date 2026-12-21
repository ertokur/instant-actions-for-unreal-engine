#include "InstantActionsSubsystem.h"

#include "InstantActionsBuiltIns.h"
#include "InstantActionsEditorState.h"
#include "InstantActionsLog.h"
#include "InstantActionsServer.h"
#include "InstantActionsSettings.h"

#include "Dom/JsonObject.h"
#include "Editor.h"
#include "EditorUtilitySubsystem.h"
#include "EditorUtilityWidgetBlueprint.h"
#include "Framework/Notifications/NotificationManager.h"
#include "HAL/FileManager.h"
#include "HAL/IConsoleManager.h"
#include "ISettingsModule.h"
#include "Misc/FileHelper.h"
#include "Misc/Paths.h"
#include "Modules/ModuleManager.h"
#include "Policies/CondensedJsonPrintPolicy.h"
#include "Serialization/JsonSerializer.h"
#include "Serialization/JsonWriter.h"
#include "Widgets/Notifications/SNotificationList.h"

namespace InstantActionsPrivate
{
	/** Turns "My Action!" into "my_action". */
	FString MakeIdFromName(const FString& Name)
	{
		FString Id;
		for (TCHAR Ch : Name.ToLower())
		{
			if (FChar::IsAlnum(Ch))
			{
				Id.AppendChar(Ch);
			}
			else if (Id.Len() > 0 && Id[Id.Len() - 1] != TEXT('_'))
			{
				Id.AppendChar(TEXT('_'));
			}
		}
		while (Id.EndsWith(TEXT("_")))
		{
			Id.LeftChopInline(1);
		}
		return Id;
	}

	FString ResolveProjectPath(const FString& Path)
	{
		if (Path.IsEmpty())
		{
			return Path;
		}
		FString Full = FPaths::IsRelative(Path) ? FPaths::Combine(FPaths::ProjectDir(), Path) : Path;
		return FPaths::ConvertRelativePathToFull(Full);
	}

	/** Settings actions get a "user." prefix so they never collide with built-ins or registered actions. */
	FString GetSettingsActionId(const FInstantActionDefinition& Def)
	{
		const FString Base = Def.Id.TrimStartAndEnd().IsEmpty() ? MakeIdFromName(Def.DisplayName) : Def.Id.TrimStartAndEnd();
		return Base.IsEmpty() ? FString() : TEXT("user.") + Base;
	}

	void RunPython(const FInstantActionDefinition& Def, const FString& ActionId)
	{
		FString Command;
		if (Def.Type == EInstantActionType::PythonFile)
		{
			const FString File = ResolveProjectPath(Def.ScriptFile.FilePath);
			Command = FString::Printf(TEXT("py \"%s\" %s"), *File, *Def.Command.TrimStartAndEnd());
		}
		else
		{
			const FString Code = Def.Command.TrimStartAndEnd();
			if (Code.Contains(TEXT("\n")))
			{
				// The "py" console command takes a single line; multi-line code goes through a temp file.
				const FString File = FPaths::ConvertRelativePathToFull(FPaths::Combine(FPaths::ProjectSavedDir(), TEXT("InstantActions"), ActionId + TEXT(".py")));
				FFileHelper::SaveStringToFile(Code, *File, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM);
				Command = FString::Printf(TEXT("py \"%s\""), *File);
			}
			else
			{
				Command = TEXT("py ") + Code;
			}
		}
		InstantActionsBuiltIns::ExecConsoleCommand(Command);
	}

	void RunEditorUtility(const FInstantActionDefinition& Def)
	{
		UObject* Asset = Def.EditorUtilityAsset.TryLoad();
		UEditorUtilitySubsystem* EditorUtility = GEditor ? GEditor->GetEditorSubsystem<UEditorUtilitySubsystem>() : nullptr;
		if (!Asset || !EditorUtility)
		{
			UE_LOG(LogInstantActions, Warning, TEXT("Editor Utility asset '%s' could not be loaded."), *Def.EditorUtilityAsset.ToString());
			return;
		}

		if (UEditorUtilityWidgetBlueprint* Widget = Cast<UEditorUtilityWidgetBlueprint>(Asset))
		{
			EditorUtility->SpawnAndRegisterTab(Widget);
		}
		else
		{
			EditorUtility->TryRun(Asset);
		}
	}

	void RunDefinition(const FInstantActionDefinition& Def, const FString& ActionId)
	{
		switch (Def.Type)
		{
		case EInstantActionType::ConsoleCommand:
		{
			TArray<FString> Lines;
			Def.Command.ParseIntoArrayLines(Lines, /*bCullEmpty*/ true);
			for (const FString& Line : Lines)
			{
				InstantActionsBuiltIns::ExecConsoleCommand(Line.TrimStartAndEnd());
			}
			break;
		}
		case EInstantActionType::PythonCode:
		case EInstantActionType::PythonFile:
			RunPython(Def, ActionId);
			break;
		case EInstantActionType::EditorUtility:
			RunEditorUtility(Def);
			break;
		}
	}

	FAutoConsoleCommand OpenSettingsCommand(
		TEXT("InstantActions.Settings"),
		TEXT("Opens Project Settings > Plugins > Instant Actions."),
		FConsoleCommandDelegate::CreateLambda([]()
		{
			if (ISettingsModule* Settings = FModuleManager::GetModulePtr<ISettingsModule>(TEXT("Settings")))
			{
				Settings->ShowViewer(TEXT("Project"), TEXT("Plugins"), TEXT("InstantActions"));
			}
		}));

	FAutoConsoleCommand ListCommand(
		TEXT("InstantActions.List"),
		TEXT("Prints every action exposed to the Logi Actions Ring."),
		FConsoleCommandDelegate::CreateLambda([]()
		{
			if (UInstantActionsSubsystem* Subsystem = GEditor ? GEditor->GetEditorSubsystem<UInstantActionsSubsystem>() : nullptr)
			{
				UE_LOG(LogInstantActions, Display, TEXT("Bridge port: %d"), Subsystem->GetBridgePort());
				for (const FInstantActionInfo& Info : Subsystem->GetAllActions())
				{
					UE_LOG(LogInstantActions, Display, TEXT("  %-32s %-28s [%s]"), *Info.Id, *Info.DisplayName, *Info.Group);
				}
			}
		}));

	FAutoConsoleCommand RunCommand(
		TEXT("InstantActions.Run"),
		TEXT("InstantActions.Run <ActionId> - runs an action exactly as the Actions Ring would."),
		FConsoleCommandWithArgsDelegate::CreateLambda([](const TArray<FString>& Args)
		{
			UInstantActionsSubsystem* Subsystem = GEditor ? GEditor->GetEditorSubsystem<UInstantActionsSubsystem>() : nullptr;
			if (Subsystem && Args.Num() > 0)
			{
				Subsystem->ExecuteAction(Args[0]);
			}
		}));
}

void UInstantActionsSubsystem::Initialize(FSubsystemCollectionBase& Collection)
{
	Super::Initialize(Collection);

	UInstantActionsSettings* Settings = GetMutableDefault<UInstantActionsSettings>();
	SettingsChangedHandle = Settings->OnSettingChanged().AddUObject(this, &UInstantActionsSubsystem::HandleSettingsChanged);

	UpdateBridgeState();

	TWeakObjectPtr<UInstantActionsSubsystem> WeakThis(this);
	EditorState = MakeShared<FInstantActionsEditorState>([WeakThis]() -> TSharedPtr<FInstantActionsServer>
	{
		return WeakThis.IsValid() ? WeakThis->Server : nullptr;
	});
}

void UInstantActionsSubsystem::Deinitialize()
{
	if (UInstantActionsSettings* Settings = GetMutableDefault<UInstantActionsSettings>())
	{
		Settings->OnSettingChanged().Remove(SettingsChangedHandle);
	}

	EditorState.Reset();

	if (Server.IsValid())
	{
		Server->Shutdown();
		Server.Reset();
	}

	RegisteredActions.Empty();
	Super::Deinitialize();
}

bool UInstantActionsSubsystem::ExecuteUICommand(const FString& QualifiedCommandNames)
{
	const bool bExecuted = FInstantActionsEditorState::ExecuteUICommand(QualifiedCommandNames);
	if (bExecuted)
	{
		OnActionExecuted.Broadcast(QualifiedCommandNames);
	}
	return bExecuted;
}

bool UInstantActionsSubsystem::OpenLevel(const FString& PackageName)
{
	return FInstantActionsEditorState::OpenLevel(PackageName);
}

void UInstantActionsSubsystem::RegisterAction(const FInstantActionInfo& Info, TFunction<void()> Callback)
{
	if (Info.Id.IsEmpty())
	{
		UE_LOG(LogInstantActions, Warning, TEXT("RegisterAction: Id must not be empty."));
		return;
	}

	FRegisteredAction& Action = RegisteredActions.FindOrAdd(Info.Id);
	Action.Info = Info;
	Action.Native = MoveTemp(Callback);
	Action.Dynamic.Unbind();
	RefreshActions();
}

void UInstantActionsSubsystem::RegisterBlueprintAction(const FInstantActionInfo& Info, FInstantActionDynamicDelegate Callback)
{
	if (Info.Id.IsEmpty())
	{
		UE_LOG(LogInstantActions, Warning, TEXT("RegisterBlueprintAction: Id must not be empty."));
		return;
	}

	FRegisteredAction& Action = RegisteredActions.FindOrAdd(Info.Id);
	Action.Info = Info;
	Action.Native = nullptr;
	Action.Dynamic = Callback;
	RefreshActions();
}

bool UInstantActionsSubsystem::UnregisterAction(const FString& Id)
{
	const bool bRemoved = RegisteredActions.Remove(Id) > 0;
	if (bRemoved)
	{
		RefreshActions();
	}
	return bRemoved;
}

bool UInstantActionsSubsystem::ExecuteAction(const FString& Id)
{
	using namespace InstantActionsPrivate;
	const UInstantActionsSettings* Settings = GetDefault<UInstantActionsSettings>();

	FString DisplayName;
	bool bFound = false;

	if (const FRegisteredAction* Registered = RegisteredActions.Find(Id))
	{
		DisplayName = Registered->Info.DisplayName;
		bFound = true;
		if (Registered->Native)
		{
			Registered->Native();
		}
		else
		{
			Registered->Dynamic.ExecuteIfBound();
		}
	}

	if (!bFound)
	{
		for (const FInstantActionDefinition& Def : Settings->Actions)
		{
			if (Def.bEnabled && GetSettingsActionId(Def) == Id)
			{
				DisplayName = Def.DisplayName;
				bFound = true;
				RunDefinition(Def, Id);
				break;
			}
		}
	}

	if (!bFound && Settings->bIncludeBuiltInActions)
	{
		for (const FInstantBuiltInAction& BuiltIn : InstantActionsBuiltIns::Get())
		{
			if (BuiltIn.Info.Id == Id)
			{
				DisplayName = BuiltIn.Info.DisplayName;
				bFound = true;
				BuiltIn.Execute();
				break;
			}
		}
	}

	if (!bFound)
	{
		UE_LOG(LogInstantActions, Warning, TEXT("Unknown Instant Actions action '%s'."), *Id);
		return false;
	}

	UE_LOG(LogInstantActions, Log, TEXT("Executed action '%s'."), *Id);
	Notify(DisplayName.IsEmpty() ? Id : DisplayName);
	OnActionExecuted.Broadcast(Id);
	return true;
}

TArray<FInstantActionInfo> UInstantActionsSubsystem::GetAllActions() const
{
	using namespace InstantActionsPrivate;
	const UInstantActionsSettings* Settings = GetDefault<UInstantActionsSettings>();

	TArray<FInstantActionInfo> Result;
	TSet<FString> SeenIds;

	auto AddUnique = [&Result, &SeenIds](const FInstantActionInfo& Info)
	{
		if (!Info.Id.IsEmpty() && !SeenIds.Contains(Info.Id))
		{
			SeenIds.Add(Info.Id);
			Result.Add(Info);
		}
	};

	for (const TPair<FString, FRegisteredAction>& Pair : RegisteredActions)
	{
		AddUnique(Pair.Value.Info);
	}

	for (const FInstantActionDefinition& Def : Settings->Actions)
	{
		if (!Def.bEnabled)
		{
			continue;
		}
		FInstantActionInfo Info;
		Info.Id = GetSettingsActionId(Def);
		Info.DisplayName = Def.DisplayName.IsEmpty() ? Info.Id : Def.DisplayName;
		Info.Group = Def.Group.IsEmpty() ? TEXT("Custom") : Def.Group;
		Info.Description = Def.Description;
		Info.IconPath = ResolveProjectPath(Def.IconFile.FilePath);
		AddUnique(Info);
	}

	if (Settings->bIncludeBuiltInActions)
	{
		for (const FInstantBuiltInAction& BuiltIn : InstantActionsBuiltIns::Get())
		{
			AddUnique(BuiltIn.Info);
		}
	}

	return Result;
}

int32 UInstantActionsSubsystem::GetBridgePort() const
{
	return Server.IsValid() ? Server->GetPort() : 0;
}

void UInstantActionsSubsystem::RefreshActions()
{
	if (!Server.IsValid())
	{
		return;
	}

	TArray<TSharedPtr<FJsonValue>> Items;
	for (const FInstantActionInfo& Info : GetAllActions())
	{
		TSharedRef<FJsonObject> Obj = MakeShared<FJsonObject>();
		Obj->SetStringField(TEXT("id"), Info.Id);
		Obj->SetStringField(TEXT("name"), Info.DisplayName);
		Obj->SetStringField(TEXT("group"), Info.Group);
		Obj->SetStringField(TEXT("description"), Info.Description);
		Obj->SetStringField(TEXT("icon"), Info.IconPath);
		Items.Add(MakeShared<FJsonValueObject>(Obj));
	}

	FString Json;
	TSharedRef<TJsonWriter<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>> Writer = TJsonWriterFactory<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>::Create(&Json);
	FJsonSerializer::Serialize(Items, Writer);
	Server->SetActions(Json);
}

void UInstantActionsSubsystem::HandleSettingsChanged(UObject* /*Settings*/, FPropertyChangedEvent& /*Event*/)
{
	UpdateBridgeState();
}

void UInstantActionsSubsystem::UpdateBridgeState()
{
	const bool bWantServer = GetDefault<UInstantActionsSettings>()->bEnableBridge;

	if (bWantServer && !Server.IsValid())
	{
		Server = MakeShared<FInstantActionsServer>();
		if (!Server->Start())
		{
			Server.Reset();
		}
	}
	else if (!bWantServer && Server.IsValid())
	{
		Server->Shutdown();
		Server.Reset();
	}

	RefreshActions();
}

void UInstantActionsSubsystem::Notify(const FString& Text) const
{
	if (!GetDefault<UInstantActionsSettings>()->bShowNotifications)
	{
		return;
	}

	FNotificationInfo Info(FText::FromString(FString::Printf(TEXT("Instant Actions: %s"), *Text)));
	Info.ExpireDuration = 1.5f;
	Info.FadeOutDuration = 0.3f;
	Info.bUseLargeFont = false;
	FSlateNotificationManager::Get().AddNotification(Info);
}
