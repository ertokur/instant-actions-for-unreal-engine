#include "InstantActionsServer.h"

#include "InstantActionsLists.h"
#include "InstantActionsLog.h"
#include "InstantActionsSubsystem.h"

#include "Async/Async.h"
#include "Containers/Ticker.h"
#include "Runtime/Launch/Resources/Version.h"
#include "Async/Future.h"
#include "Common/TcpSocketBuilder.h"
#include "Dom/JsonObject.h"
#include "Editor.h"
#include "HAL/FileManager.h"
#include "HAL/PlatformProcess.h"
#include "HAL/RunnableThread.h"
#include "Interfaces/IPv4/IPv4Address.h"
#include "Interfaces/IPv4/IPv4Endpoint.h"
#include "Misc/App.h"
#include "Misc/DateTime.h"
#include "Misc/EngineVersion.h"
#include "Misc/FileHelper.h"
#include "Misc/Guid.h"
#include "Misc/Paths.h"
#include "Policies/CondensedJsonPrintPolicy.h"
#include "Serialization/JsonReader.h"
#include "Serialization/JsonSerializer.h"
#include "Serialization/JsonWriter.h"
#include "Sockets.h"
#include "SocketSubsystem.h"

namespace InstantActionsServerPrivate
{
	// Game thread tasks can run in the middle of a world tick, while the engine waits for a tick group. Opening a level
	// there destroys the world that is being ticked and crashes the editor. The core ticker runs outside of world ticks.
	static void RunBetweenFrames(TFunction<void()> Function)
	{
		AsyncTask(ENamedThreads::GameThread, [Function = MoveTemp(Function)]()
		{
			const FTickerDelegate Delegate = FTickerDelegate::CreateLambda([Function](float)
			{
				Function();
				return false;
			});
#if ENGINE_MAJOR_VERSION >= 5
			FTSTicker::GetCoreTicker().AddTicker(Delegate);
#else
			FTicker::GetCoreTicker().AddTicker(Delegate);
#endif
		});
	}

	constexpr int32 MaxRequestBytes = 64 * 1024;
	constexpr double RequestTimeoutSeconds = 2.0;

	// The accept loop wakes up only to check for shutdown; an incoming connection wakes it immediately,
	// so a long interval does not delay ring presses.
	constexpr int32 AcceptPollMilliseconds = 1000;

	FString ToJson(const TSharedRef<FJsonObject>& Object)
	{
		FString Out;
		TSharedRef<TJsonWriter<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>> Writer = TJsonWriterFactory<TCHAR, TCondensedJsonPrintPolicy<TCHAR>>::Create(&Out);
		FJsonSerializer::Serialize(Object, Writer);
		return Out;
	}

	FString ErrorJson(const FString& Message)
	{
		TSharedRef<FJsonObject> Obj = MakeShared<FJsonObject>();
		Obj->SetBoolField(TEXT("ok"), false);
		Obj->SetStringField(TEXT("error"), Message);
		return ToJson(Obj);
	}
}

FInstantActionsServer::FInstantActionsServer()
{
	Token = FGuid::NewGuid().ToString(EGuidFormats::Digits);
}

FInstantActionsServer::~FInstantActionsServer()
{
	Shutdown();
}

bool FInstantActionsServer::Start()
{
	if (ListenSocket)
	{
		return true;
	}

	// Loopback only, port 0 = let the OS choose a free port (several editors can run side by side).
	const FIPv4Endpoint Endpoint(FIPv4Address(127, 0, 0, 1), 0);
	ListenSocket = FTcpSocketBuilder(TEXT("InstantActionsListener"))
		.BoundToEndpoint(Endpoint)
		.Listening(8)
		.Build();

	if (!ListenSocket)
	{
		UE_LOG(LogInstantActions, Error, TEXT("Could not open the Instant Actions bridge socket on 127.0.0.1."));
		return false;
	}

	Port = ListenSocket->GetPortNo();
	bStopping = false;
	Thread = FRunnableThread::Create(this, TEXT("InstantActionsServer"), 64 * 1024, TPri_BelowNormal);

	WriteDiscoveryFile();
	UE_LOG(LogInstantActions, Log, TEXT("Instant Actions bridge listening on 127.0.0.1:%d"), Port);
	return true;
}

void FInstantActionsServer::Shutdown()
{
	bStopping = true;

	if (Thread)
	{
		Thread->WaitForCompletion();
		delete Thread;
		Thread = nullptr;
	}

	if (ListenSocket)
	{
		ListenSocket->Close();
		ISocketSubsystem::Get(PLATFORM_SOCKETSUBSYSTEM)->DestroySocket(ListenSocket);
		ListenSocket = nullptr;
	}

	DeleteDiscoveryFile();
	Port = 0;
}

void FInstantActionsServer::SetActions(const FString& ActionsJsonArray)
{
	FScopeLock Lock(&ActionsLock);
	if (ActionsJson != ActionsJsonArray)
	{
		ActionsJson = ActionsJsonArray;
		++Revision;
	}
}

void FInstantActionsServer::SetStatus(const FString& StatusJsonObject)
{
	FScopeLock Lock(&ActionsLock);
	StatusJson = StatusJsonObject;
}

void FInstantActionsServer::SetLevels(const FString& LevelsJsonArray)
{
	FScopeLock Lock(&ActionsLock);
	if (LevelsJson != LevelsJsonArray)
	{
		LevelsJson = LevelsJsonArray;
		++LevelsRevision;
	}
}

void FInstantActionsServer::SetLists(const FString& ListsJsonObject)
{
	FScopeLock Lock(&ActionsLock);
	if (ListsJson != ListsJsonObject)
	{
		ListsJson = ListsJsonObject;
		++ListsRevision;
	}
}

void FInstantActionsServer::PushEvent(const FString& Name)
{
	FScopeLock Lock(&ActionsLock);
	Events.Emplace(++EventSeq, Name);
	while (Events.Num() > 32)
	{
		Events.RemoveAt(0);
	}
}

bool FInstantActionsServer::GetWatchedCommands(TArray<FString>& OutCommands) const
{
	FScopeLock Lock(&ActionsLock);
	OutCommands = WatchedCommands.Array();
	// Status is only computed while a client asked for it recently.
	return FPlatformTime::Seconds() - LastStatusRequestTime < 5.0;
}

uint32 FInstantActionsServer::Run()
{
	ISocketSubsystem* SocketSubsystem = ISocketSubsystem::Get(PLATFORM_SOCKETSUBSYSTEM);
	TSharedRef<FInternetAddr> RemoteAddress = SocketSubsystem->CreateInternetAddr();

	while (!bStopping)
	{
		bool bPending = false;
		if (!ListenSocket->WaitForPendingConnection(bPending, FTimespan::FromMilliseconds(InstantActionsServerPrivate::AcceptPollMilliseconds)) || !bPending)
		{
			continue;
		}

		FSocket* Client = ListenSocket->Accept(*RemoteAddress, TEXT("InstantActionsClient"));
		if (!Client)
		{
			continue;
		}

		HandleClient(Client);

		Client->Close();
		SocketSubsystem->DestroySocket(Client);
	}

	return 0;
}

void FInstantActionsServer::HandleClient(FSocket* Client)
{
	using namespace InstantActionsServerPrivate;

	FString Line;
	if (!ReadLine(Client, Line))
	{
		return;
	}

	TSharedPtr<FJsonObject> Request;
	TSharedRef<TJsonReader<TCHAR>> Reader = TJsonReaderFactory<TCHAR>::Create(Line);
	if (!FJsonSerializer::Deserialize(Reader, Request) || !Request.IsValid())
	{
		SendLine(Client, ErrorJson(TEXT("bad json")));
		return;
	}

	FString RequestToken;
	if (!Request->TryGetStringField(TEXT("token"), RequestToken) || RequestToken != Token)
	{
		SendLine(Client, ErrorJson(TEXT("unauthorized")));
		return;
	}

	FString Cmd;
	Request->TryGetStringField(TEXT("cmd"), Cmd);

	if (Cmd == TEXT("ping"))
	{
		TSharedRef<FJsonObject> Obj = MakeShared<FJsonObject>();
		Obj->SetBoolField(TEXT("ok"), true);
		{
			FScopeLock Lock(&ActionsLock);
			Obj->SetNumberField(TEXT("revision"), Revision);
			Obj->SetNumberField(TEXT("levelsRevision"), LevelsRevision);
			Obj->SetNumberField(TEXT("eventSeq"), static_cast<double>(EventSeq));
		}
		Obj->SetNumberField(TEXT("pid"), FPlatformProcess::GetCurrentProcessId());
		Obj->SetStringField(TEXT("project"), FApp::GetProjectName());
		SendLine(Client, ToJson(Obj));
	}
	else if (Cmd == TEXT("status"))
	{
		// The client tells which editor commands it wants check states for; the game thread
		// computes them on its next status tick (only while someone is asking).
		const TArray<TSharedPtr<FJsonValue>>* Commands = nullptr;
		double Since = 0;
		Request->TryGetNumberField(TEXT("since"), Since);

		FString Response;
		{
			FScopeLock Lock(&ActionsLock);
			if (Request->TryGetArrayField(TEXT("commands"), Commands))
			{
				WatchedCommands.Reset();
				for (const TSharedPtr<FJsonValue>& Value : *Commands)
				{
					WatchedCommands.Add(Value->AsString());
				}
			}
			LastStatusRequestTime = FPlatformTime::Seconds();

			FString EventsJson;
			for (const TPair<int64, FString>& Event : Events)
			{
				if (Event.Key > static_cast<int64>(Since))
				{
					EventsJson += FString::Printf(TEXT("%s{\"seq\":%lld,\"name\":\"%s\"}"), EventsJson.IsEmpty() ? TEXT("") : TEXT(","), Event.Key, *Event.Value);
				}
			}

			Response = FString::Printf(TEXT("{\"ok\":true,\"eventSeq\":%lld,\"levelsRevision\":%d,\"listsRevision\":%d,\"status\":%s,\"events\":[%s]}"),
				EventSeq, LevelsRevision, ListsRevision, StatusJson.IsEmpty() ? TEXT("{}") : *StatusJson, *EventsJson);
		}
		SendLine(Client, Response);
	}
	else if (Cmd == TEXT("levels"))
	{
		FString Response;
		{
			FScopeLock Lock(&ActionsLock);
			Response = FString::Printf(TEXT("{\"ok\":true,\"revision\":%d,\"levels\":%s}"), LevelsRevision, LevelsJson.IsEmpty() ? TEXT("[]") : *LevelsJson);
		}
		SendLine(Client, Response);
	}
	else if (Cmd == TEXT("lists"))
	{
		FString Response;
		{
			FScopeLock Lock(&ActionsLock);
			Response = FString::Printf(TEXT("{\"ok\":true,\"revision\":%d,\"lists\":%s}"), ListsRevision, ListsJson.IsEmpty() ? TEXT("{}") : *ListsJson);
		}
		SendLine(Client, Response);
	}
	else if (Cmd == TEXT("run") && !Request->HasField(TEXT("id")))
	{
		// Synchronous: the client falls back to a keyboard shortcut when the editor cannot run the command.
		FString UiCommand, Level, List, Item, Dial;
		double Delta = 0;
		Request->TryGetStringField(TEXT("uiCommand"), UiCommand);
		Request->TryGetStringField(TEXT("level"), Level);
		Request->TryGetStringField(TEXT("list"), List);
		Request->TryGetStringField(TEXT("item"), Item);
		Request->TryGetStringField(TEXT("dial"), Dial);
		Request->TryGetNumberField(TEXT("delta"), Delta);
		if (UiCommand.IsEmpty() && Level.IsEmpty() && List.IsEmpty() && Dial.IsEmpty())
		{
			SendLine(Client, ErrorJson(TEXT("nothing to run")));
			return;
		}

		TSharedRef<TPromise<bool>, ESPMode::ThreadSafe> Promise = MakeShared<TPromise<bool>, ESPMode::ThreadSafe>();
		TFuture<bool> Future = Promise->GetFuture();
		RunBetweenFrames([UiCommand, Level, List, Item, Dial, Delta, Promise]()
		{
			bool bResult = false;
			if (GEditor)
			{
				if (UInstantActionsSubsystem* Subsystem = GEditor->GetEditorSubsystem<UInstantActionsSubsystem>())
				{
					bResult = !List.IsEmpty() ? InstantActionsLists::Run(List, Item)
						: !Dial.IsEmpty() ? InstantActionsLists::TurnDial(Dial, static_cast<int32>(Delta))
						: !Level.IsEmpty() ? Subsystem->OpenLevel(Level)
						: Subsystem->ExecuteUICommand(UiCommand);
				}
			}
			Promise->SetValue(bResult);
		});

		// A modal dialog can hold the game thread; report "pending" rather than letting the client double-fire a shortcut.
		if (Future.WaitFor(FTimespan::FromSeconds(1.5)))
		{
			SendLine(Client, Future.Get() ? TEXT("{\"ok\":true,\"executed\":true}") : TEXT("{\"ok\":true,\"executed\":false}"));
		}
		else
		{
			SendLine(Client, TEXT("{\"ok\":true,\"executed\":true,\"pending\":true}"));
		}
	}
	else if (Cmd == TEXT("list"))
	{
		FString Response;
		{
			FScopeLock Lock(&ActionsLock);
			Response = FString::Printf(TEXT("{\"ok\":true,\"revision\":%d,\"actions\":%s}"), Revision, *ActionsJson);
		}
		SendLine(Client, Response);
	}
	else if (Cmd == TEXT("run"))
	{
		FString Id;
		if (!Request->TryGetStringField(TEXT("id"), Id) || Id.IsEmpty())
		{
			SendLine(Client, ErrorJson(TEXT("missing id")));
			return;
		}

		RunBetweenFrames([Id]()
		{
			if (GEditor)
			{
				if (UInstantActionsSubsystem* Subsystem = GEditor->GetEditorSubsystem<UInstantActionsSubsystem>())
				{
					Subsystem->ExecuteAction(Id);
				}
			}
		});

		SendLine(Client, TEXT("{\"ok\":true}"));
	}
	else
	{
		SendLine(Client, ErrorJson(TEXT("unknown cmd")));
	}
}

bool FInstantActionsServer::ReadLine(FSocket* Client, FString& OutLine)
{
	using namespace InstantActionsServerPrivate;

	TArray<uint8> Buffer;
	uint8 Chunk[2048];
	const double Deadline = FPlatformTime::Seconds() + RequestTimeoutSeconds;

	while (!bStopping && FPlatformTime::Seconds() < Deadline && Buffer.Num() < MaxRequestBytes)
	{
		if (!Client->Wait(ESocketWaitConditions::WaitForRead, FTimespan::FromMilliseconds(100)))
		{
			continue;
		}

		int32 BytesRead = 0;
		if (!Client->Recv(Chunk, sizeof(Chunk), BytesRead) || BytesRead <= 0)
		{
			break; // closed
		}

		int32 NewLine = INDEX_NONE;
		for (int32 Index = 0; Index < BytesRead; ++Index)
		{
			if (Chunk[Index] == '\n')
			{
				NewLine = Index;
				break;
			}
		}

		Buffer.Append(Chunk, NewLine == INDEX_NONE ? BytesRead : NewLine);
		if (NewLine != INDEX_NONE)
		{
			break;
		}
	}

	if (Buffer.Num() == 0)
	{
		return false;
	}

	Buffer.Add(0);
	OutLine = UTF8_TO_TCHAR(reinterpret_cast<const ANSICHAR*>(Buffer.GetData()));
	OutLine.TrimStartAndEndInline();
	return !OutLine.IsEmpty();
}

void FInstantActionsServer::SendLine(FSocket* Client, const FString& Line)
{
	const FString WithNewLine = Line + TEXT("\n");
	FTCHARToUTF8 Utf8(*WithNewLine);
	const uint8* Data = reinterpret_cast<const uint8*>(Utf8.Get());
	int32 Remaining = Utf8.Length();

	while (Remaining > 0 && !bStopping)
	{
		int32 Sent = 0;
		if (!Client->Send(Data, Remaining, Sent) || Sent <= 0)
		{
			break;
		}
		Data += Sent;
		Remaining -= Sent;
	}
}

void FInstantActionsServer::WriteDiscoveryFile()
{
	using namespace InstantActionsServerPrivate;

	const FString Dir = FPaths::Combine(FPlatformProcess::UserSettingsDir(), TEXT("InstantActionsUnreal"), TEXT("instances"));
	IFileManager::Get().MakeDirectory(*Dir, true);
	DiscoveryFilePath = FPaths::Combine(Dir, FString::Printf(TEXT("%u.json"), FPlatformProcess::GetCurrentProcessId()));

	TSharedRef<FJsonObject> Obj = MakeShared<FJsonObject>();
	Obj->SetNumberField(TEXT("pid"), FPlatformProcess::GetCurrentProcessId());
	Obj->SetNumberField(TEXT("port"), Port);
	Obj->SetStringField(TEXT("token"), Token);
	Obj->SetStringField(TEXT("project"), FApp::GetProjectName());
	Obj->SetStringField(TEXT("projectFile"), FPaths::ConvertRelativePathToFull(FPaths::GetProjectFilePath()));
	Obj->SetStringField(TEXT("engine"), FEngineVersion::Current().ToString());
	Obj->SetStringField(TEXT("started"), FDateTime::UtcNow().ToIso8601());

	if (!FFileHelper::SaveStringToFile(ToJson(Obj), *DiscoveryFilePath, FFileHelper::EEncodingOptions::ForceUTF8WithoutBOM))
	{
		UE_LOG(LogInstantActions, Warning, TEXT("Could not write discovery file %s"), *DiscoveryFilePath);
	}
}

void FInstantActionsServer::DeleteDiscoveryFile()
{
	if (!DiscoveryFilePath.IsEmpty())
	{
		IFileManager::Get().Delete(*DiscoveryFilePath, false, true, true);
		DiscoveryFilePath.Reset();
	}
}
