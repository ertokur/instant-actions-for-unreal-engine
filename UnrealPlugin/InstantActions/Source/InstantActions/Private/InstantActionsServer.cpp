#include "InstantActionsServer.h"

#include "InstantActionsLog.h"
#include "InstantActionsSubsystem.h"

#include "Async/Async.h"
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
		}
		Obj->SetNumberField(TEXT("pid"), FPlatformProcess::GetCurrentProcessId());
		Obj->SetStringField(TEXT("project"), FApp::GetProjectName());
		SendLine(Client, ToJson(Obj));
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

		AsyncTask(ENamedThreads::GameThread, [Id]()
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
