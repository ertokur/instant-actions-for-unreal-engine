#pragma once

#include "CoreMinimal.h"
#include "HAL/Runnable.h"
#include "HAL/ThreadSafeBool.h"

class FSocket;
class FRunnableThread;

/**
 * Tiny line-based JSON server on 127.0.0.1 (OS-assigned port).
 *
 * Discovery: writes %LOCALAPPDATA%/InstantActionsUnreal/instances/<pid>.json with {pid, port, token, ...}.
 * Protocol (one request per connection, UTF-8, '\n' terminated):
 *   -> {"token":"...","cmd":"ping"}            <- {"ok":true,"revision":N,...}
 *   -> {"token":"...","cmd":"list"}            <- {"ok":true,"revision":N,"actions":[{id,name,group,description,icon}]}
 *   -> {"token":"...","cmd":"run","id":"..."}  <- {"ok":true}
 *   -> {"token":"...","cmd":"run","uiCommand":"Context.Name|Context.Other"}  <- {"ok":true,"executed":bool}
 *   -> {"token":"...","cmd":"run","level":"/Game/Maps/Foo"}                 <- {"ok":true,"executed":bool}
 *   -> {"token":"...","cmd":"status","commands":[...],"since":N}            <- {"ok":true,"status":{...},"events":[...]}
 *   -> {"token":"...","cmd":"run","list":"recent|favorites|layouts|bookmarks","item":"..."}  <- {"ok":true,"executed":bool}
 *   -> {"token":"...","cmd":"run","dial":"cameraSpeed|bookmark","delta":N}  <- {"ok":true,"executed":bool}
 *   -> {"token":"...","cmd":"lists"}                                        <- {"ok":true,"revision":N,"lists":{name:[{id,name}]}}
 *   -> {"token":"...","cmd":"levels"}                                       <- {"ok":true,"revision":N,"levels":[{path,name}]}
 * Requests are handled on the server thread; "run" is forwarded to the game thread.
 */
class FInstantActionsServer : public FRunnable
{
public:
	FInstantActionsServer();
	virtual ~FInstantActionsServer();

	bool Start();
	void Shutdown();

	int32 GetPort() const { return Port; }

	/** Thread-safe. ActionsJsonArray must be a serialized JSON array. */
	void SetActions(const FString& ActionsJsonArray);

	/** Thread-safe. Editor status (PIE, compile, error count, command check states) as a JSON object. */
	void SetStatus(const FString& StatusJsonObject);

	/** Thread-safe. Project levels as a JSON array of {path, name}. */
	void SetLevels(const FString& LevelsJsonArray);

	/** Thread-safe. Folder lists (see InstantActionsLists::BuildJson). */
	void SetLists(const FString& ListsJsonObject);

	/** Thread-safe. Queues an editor event (used for MX Master 4 haptics on the Logi side). */
	void PushEvent(const FString& Name);

	/** Thread-safe. Commands a client asked check states for; returns false when nobody asked recently. */
	bool GetWatchedCommands(TArray<FString>& OutCommands) const;

	// FRunnable
	virtual uint32 Run() override;
	virtual void Stop() override { bStopping = true; }

private:
	void HandleClient(FSocket* Client);
	bool ReadLine(FSocket* Client, FString& OutLine);
	void SendLine(FSocket* Client, const FString& Line);
	void WriteDiscoveryFile();
	void DeleteDiscoveryFile();

	FSocket* ListenSocket = nullptr;
	FRunnableThread* Thread = nullptr;
	FThreadSafeBool bStopping;
	int32 Port = 0;
	FString Token;
	FString DiscoveryFilePath;

	mutable FCriticalSection ActionsLock;
	FString ActionsJson = TEXT("[]");
	int32 Revision = 0;

	FString StatusJson;
	TSet<FString> WatchedCommands;
	double LastStatusRequestTime = -1000.0;

	FString LevelsJson;
	int32 LevelsRevision = 0;

	FString ListsJson;
	int32 ListsRevision = 0;

	TArray<TPair<int64, FString>> Events;
	int64 EventSeq = 0;
};
