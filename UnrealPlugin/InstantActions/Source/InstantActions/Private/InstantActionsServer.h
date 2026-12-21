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

	FCriticalSection ActionsLock;
	FString ActionsJson = TEXT("[]");
	int32 Revision = 0;
};
