namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Sockets;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    // Finds running Unreal Editors (discovery files written by the InstantActions UE plugin),
    // keeps the merged action list up to date and forwards "run" requests.
    //
    // Cost when idle:
    //   * no Unreal running  -> one directory listing every PollInterval, no sockets;
    //   * Unreal running     -> one tiny "ping" per editor per PollInterval; the full list is only
    //                           downloaded when the editor reports a new revision.
    internal sealed partial class UnrealBridge : IDisposable
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
        private const Int32 ConnectTimeoutMs = 300;
        private const Int32 IoTimeoutMs = 1500;

        private readonly String _instancesDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InstantActionsUnreal", "instances");

        private readonly String _cacheFile;
        private readonly Object _lock = new Object();
        private readonly Dictionary<Int32, EditorInstance> _instances = new Dictionary<Int32, EditorInstance>();

        // Last known action list per project (persisted), so assigned actions survive while Unreal is closed.
        private Dictionary<String, List<UnrealAction>> _projects = new Dictionary<String, List<UnrealAction>>(StringComparer.OrdinalIgnoreCase);
        private List<UnrealAction> _merged = new List<UnrealAction>();

        private Timer _timer;
        private Int32 _polling;
        private Int32 _lastForegroundEditorPid;
        private Int32 _lastFileCount = -1;

        public event Action ActionsChanged;

        public UnrealBridge(String pluginDataDirectory)
        {
            Directory.CreateDirectory(pluginDataDirectory);
            this._cacheFile = Path.Combine(pluginDataDirectory, "actions-cache.json");
            this.LoadCache();
            this._merged = this.BuildMergedList();
        }

        public void Start()
        {
            PluginLog.Info($"Watching for Unreal Editors in {this._instancesDir}");
            this._timer = new Timer(_ => this.Poll(), null, TimeSpan.Zero, PollInterval);
            this.StartStatusLoop();
        }

        public void Dispose()
        {
            this._timer?.Dispose();
            this._timer = null;
            this.StopStatusLoop();
        }

        public IReadOnlyList<UnrealAction> GetActions()
        {
            lock (this._lock)
            {
                return this._merged.ToList();
            }
        }

        public Boolean TryGetAction(String id, out UnrealAction action)
        {
            lock (this._lock)
            {
                action = this._merged.FirstOrDefault(a => a.Id == id);
                return action != null;
            }
        }

        public void Run(String actionId)
        {
            if (String.IsNullOrEmpty(actionId))
            {
                return;
            }

            Task.Run(() =>
            {
                var target = this.PickTarget(actionId);
                if (target == null)
                {
                    // An editor may have just started: refresh once before giving up.
                    this.Poll();
                    target = this.PickTarget(actionId);
                }

                if (target == null)
                {
                    PluginLog.Warning($"Cannot run '{actionId}': no Unreal Editor with the InstantActions plugin is running.");
                    return;
                }

                var response = Request(target, new Dictionary<String, Object> { ["cmd"] = "run", ["id"] = actionId });
                if (response == null || !IsOk(response.Value))
                {
                    PluginLog.Warning($"Unreal Editor (pid {target.Pid}) did not accept '{actionId}'.");
                }
            });
        }

        // ------------------------------------------------------------------ polling

        private void Poll()
        {
            if (Interlocked.Exchange(ref this._polling, 1) == 1)
            {
                return;
            }

            try
            {
                var files = Directory.Exists(this._instancesDir)
                    ? Directory.GetFiles(this._instancesDir, "*.json")
                    : Array.Empty<String>();

                Boolean knownInstances;
                lock (this._lock)
                {
                    knownInstances = this._instances.Count > 0;
                }

                if (files.Length != this._lastFileCount)
                {
                    this._lastFileCount = files.Length;
                    PluginLog.Info($"Discovery files: {files.Length}");
                }

                if (files.Length == 0 && !knownInstances)
                {
                    return; // Unreal is not running: nothing else to do.
                }

                var alive = new HashSet<Int32>();
                var changed = false;

                foreach (var file in files)
                {
                    if (!Int32.TryParse(Path.GetFileNameWithoutExtension(file), out var pid))
                    {
                        continue;
                    }

                    if (!IsEditorProcessAlive(pid))
                    {
                        TryDelete(file); // stale file from a crashed editor
                        continue;
                    }

                    var instance = this.GetOrReadInstance(pid, file);
                    if (instance == null)
                    {
                        continue;
                    }

                    alive.Add(pid);
                    changed |= this.RefreshInstance(instance);
                }

                lock (this._lock)
                {
                    foreach (var pid in this._instances.Keys.Where(p => !alive.Contains(p)).ToList())
                    {
                        this._instances.Remove(pid);
                    }
                }

                var foreground = GetForegroundProcessId();
                if (alive.Contains(foreground))
                {
                    this._lastForegroundEditorPid = foreground;
                }

                if (changed)
                {
                    this.PublishMergedList();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Polling Unreal Editor instances failed");
            }
            finally
            {
                Interlocked.Exchange(ref this._polling, 0);
            }
        }

        private EditorInstance GetOrReadInstance(Int32 pid, String file)
        {
            var writeTime = File.GetLastWriteTimeUtc(file);

            lock (this._lock)
            {
                if (this._instances.TryGetValue(pid, out var known) && known.FileTime == writeTime)
                {
                    return known;
                }
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var instance = new EditorInstance
                {
                    Pid = pid,
                    Port = root.GetProperty("port").GetInt32(),
                    Token = root.GetProperty("token").GetString(),
                    Project = root.TryGetProperty("project", out var p) ? p.GetString() : pid.ToString(),
                    FileTime = writeTime,
                    Engine = root.TryGetProperty("engine", out var e) ? EngineVersion.Parse(e.GetString()) : null,
                };

                lock (this._lock)
                {
                    this._instances[pid] = instance;
                }

                PluginLog.Info($"Found Unreal Editor '{instance.Project}' (pid {pid}, port {instance.Port})");
                return instance;
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Cannot read discovery file {file}");
                return null;
            }
        }

        // Returns true when this editor's action list changed.
        private Boolean RefreshInstance(EditorInstance instance)
        {
            var pong = Request(instance, new Dictionary<String, Object> { ["cmd"] = "ping" });
            if (pong == null || !IsOk(pong.Value))
            {
                return false;
            }

            var revision = pong.Value.TryGetProperty("revision", out var r) ? r.GetInt32() : -1;
            if (revision == instance.Revision)
            {
                return false; // nothing changed since the last list
            }

            var list = Request(instance, new Dictionary<String, Object> { ["cmd"] = "list" });
            if (list == null || !IsOk(list.Value))
            {
                return false;
            }

            var actions = list.Value.GetProperty("actions").Deserialize<List<UnrealAction>>() ?? new List<UnrealAction>();
            instance.Revision = list.Value.TryGetProperty("revision", out var lr) ? lr.GetInt32() : revision;

            lock (this._lock)
            {
                this._projects[instance.Project ?? instance.Pid.ToString()] = actions;
            }

            return true;
        }

        private void PublishMergedList()
        {
            var merged = this.BuildMergedList();
            Boolean differs;

            lock (this._lock)
            {
                differs = merged.Count != this._merged.Count || merged.Where((a, i) => !a.SameAs(this._merged[i])).Any();
                if (differs)
                {
                    this._merged = merged;
                }
            }

            if (differs)
            {
                this.SaveCache();
                PluginLog.Info($"Unreal action list updated: {merged.Count} actions");
                this.ActionsChanged?.Invoke();
            }
        }

        private List<UnrealAction> BuildMergedList()
        {
            lock (this._lock)
            {
                var result = new List<UnrealAction>();
                var seen = new HashSet<String>();

                foreach (var action in this._projects.OrderBy(p => p.Key).SelectMany(p => p.Value))
                {
                    if (!String.IsNullOrEmpty(action?.Id) && seen.Add(action.Id))
                    {
                        result.Add(action);
                    }
                }

                return result.OrderBy(a => a.Group, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
            }
        }

        private EditorInstance PickTarget(String actionId)
        {
            var foreground = GetForegroundProcessId();

            lock (this._lock)
            {
                if (this._instances.TryGetValue(foreground, out var fg))
                {
                    this._lastForegroundEditorPid = foreground;
                    return fg;
                }

                if (this._instances.TryGetValue(this._lastForegroundEditorPid, out var last))
                {
                    return last;
                }

                // Any editor whose project defines the action; built-ins exist everywhere.
                return this._instances.Values.FirstOrDefault(i =>
                           this._projects.TryGetValue(i.Project ?? "", out var list) && list.Any(a => a.Id == actionId))
                       ?? this._instances.Values.FirstOrDefault();
            }
        }

        // ------------------------------------------------------------------ transport

        private static JsonElement? Request(EditorInstance instance, Dictionary<String, Object> payload)
        {
            try
            {
                payload["token"] = instance.Token;

                using var client = new TcpClient();
                if (!client.ConnectAsync(IPAddress.Loopback, instance.Port).Wait(ConnectTimeoutMs))
                {
                    return null;
                }

                client.SendTimeout = IoTimeoutMs;
                client.ReceiveTimeout = IoTimeoutMs;
                client.NoDelay = true;

                using var stream = client.GetStream();
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload) + "\n");
                stream.Write(bytes, 0, bytes.Length);

                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                var line = reader.ReadLine();
                if (String.IsNullOrEmpty(line))
                {
                    return null;
                }

                using var doc = JsonDocument.Parse(line);
                return doc.RootElement.Clone();
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException || ex is AggregateException || ex is JsonException)
            {
                return null;
            }
        }

        private static Boolean IsOk(JsonElement response) =>
            response.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;

        // ------------------------------------------------------------------ cache

        private void LoadCache()
        {
            try
            {
                if (File.Exists(this._cacheFile))
                {
                    var data = JsonSerializer.Deserialize<Dictionary<String, List<UnrealAction>>>(File.ReadAllText(this._cacheFile));
                    if (data != null)
                    {
                        this._projects = new Dictionary<String, List<UnrealAction>>(data, StringComparer.OrdinalIgnoreCase);
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Cannot read the action cache; starting with built-in actions only");
            }
        }

        private void SaveCache()
        {
            try
            {
                String json;
                lock (this._lock)
                {
                    json = JsonSerializer.Serialize(this._projects, new JsonSerializerOptions { WriteIndented = true });
                }
                File.WriteAllText(this._cacheFile, json);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Cannot write the action cache");
            }
        }

        // ------------------------------------------------------------------ helpers

        private static Boolean IsEditorProcessAlive(Int32 pid)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                // Guard against PID reuse by an unrelated process.
                return !process.HasExited && process.ProcessName.Contains("Editor", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static void TryDelete(String file)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        private static Int32 GetForegroundProcessId()
        {
            if (!OperatingSystem.IsWindows())
            {
                return 0;
            }

            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                return 0;
            }

            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            return (Int32)pid;
        }

        private sealed class EditorInstance
        {
            public Int32 Pid;
            public Int32 Port;
            public String Token;
            public String Project;
            public DateTime FileTime;
            public Int32 Revision = -1;
            public EngineVersion? Engine;
            public Int64 LastEventSeq = -1; // -1: not synced yet (old events are skipped, not replayed)
            public Int32 LevelsRevision = -1;
        }

        private static class NativeMethods
        {
            [DllImport("user32.dll")]
            public static extern IntPtr GetForegroundWindow();

            [DllImport("user32.dll")]
            public static extern UInt32 GetWindowThreadProcessId(IntPtr hWnd, out UInt32 processId);
        }
    }
}
