namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    // Live editor state reported by the InstantActions editor plugin.
    internal sealed class EditorStatus
    {
        public static EditorStatus Disconnected { get; } = new EditorStatus();

        public Boolean Connected { get; init; }

        public String Pie { get; init; } = "none"; // none | play | simulate

        public Boolean Paused { get; init; }

        public Boolean Compiling { get; init; }

        public String Compile { get; init; } = "none"; // the last compilation: none | succeeded | failed

        public Int32 Errors { get; init; }

        public String Level { get; init; } = "";

        // Values shown next to the dials: grid, rotationGrid, cameraSpeed, bookmark.
        public IReadOnlyDictionary<String, String> Values { get; init; } = new Dictionary<String, String>();

        public IReadOnlyDictionary<String, (Boolean Enabled, Boolean Checked)> Commands { get; init; } =
            new Dictionary<String, (Boolean, Boolean)>();

        public Boolean IsPlaying => this.Pie != "none";

        public Boolean IsChecked(String command) => command != null && this.Commands.TryGetValue(command, out var state) && state.Checked;

        public Boolean SameAs(EditorStatus other) =>
            other != null && this.Connected == other.Connected && this.Pie == other.Pie && this.Paused == other.Paused
            && this.Compiling == other.Compiling && this.Level == other.Level
            && this.Compile == other.Compile && this.Errors == other.Errors
            && this.Values.Count == other.Values.Count
            && this.Values.All(kv => other.Values.TryGetValue(kv.Key, out var v) && v == kv.Value)
            && this.Commands.Count == other.Commands.Count
            && this.Commands.All(kv => other.Commands.TryGetValue(kv.Key, out var v) && v == kv.Value);
    }

    // An entry of a folder: level, asset, layout or bookmark.
    internal sealed record ListItem(String Id, String Name, Boolean Pinned = false);

    // Status polling, editor events (haptics), levels and synchronous editor commands.
    // Polls ~3x per second while the editor is in front and ~1x per second otherwise; nothing at all
    // while no editor with the InstantActions plugin is running.
    internal sealed partial class UnrealBridge
    {
        private Timer _statusTimer;
        private Int32 _statusBusy;
        private Int32 _statusTick;
        private EngineVersion? _lastUnrealVersion;

        public EditorStatus Status { get; private set; } = EditorStatus.Disconnected;

        private readonly System.Collections.Concurrent.ConcurrentDictionary<String, IReadOnlyList<ListItem>> _lists =
            new System.Collections.Concurrent.ConcurrentDictionary<String, IReadOnlyList<ListItem>>();

        // False until an editor plugin that reports folder lists was seen.
        public Boolean HasLists { get; private set; }

        public IReadOnlyList<ListItem> GetList(String name) => this._lists.TryGetValue(name, out var items) ? items : Array.Empty<ListItem>();

        public event Action StatusChanged;

        public event Action<String> EditorEvent;

        // The argument is the name of the list.
        public event Action<String> ListsChanged;

        public Boolean IsConnected => this.PickTarget(null) != null;

        // Runs an editor command through the editor plugin. True: executed; false: the editor could
        // not run it; null: no editor plugin reachable (the caller falls back to a shortcut).
        public Task<Boolean?> TryRunUiCommandAsync(String uiCommand) =>
            this.RunAndRefreshAsync(new Dictionary<String, Object> { ["cmd"] = "run", ["uiCommand"] = uiCommand });

        // Opens or applies an item of a folder list.
        public Task<Boolean?> TryRunListItemAsync(String list, String id) => this.RunAndRefreshAsync(list == "levels"
            ? new Dictionary<String, Object> { ["cmd"] = "run", ["level"] = id }
            : new Dictionary<String, Object> { ["cmd"] = "run", ["list"] = list, ["item"] = id });

        public Task<Boolean?> TryTurnDialAsync(String dial, Int32 delta) =>
            this.RunAndRefreshAsync(new Dictionary<String, Object> { ["cmd"] = "run", ["dial"] = dial, ["delta"] = delta });

        // Runs an editor plugin action id (custom actions, API-only built-ins). Null: not reachable.
        public Task<Boolean?> TryRunActionAsync(String actionId) => Task.Run<Boolean?>(() =>
        {
            var target = this.PickTarget(actionId);
            if (target == null)
            {
                return null;
            }

            var response = Request(target, new Dictionary<String, Object> { ["cmd"] = "run", ["id"] = actionId });
            this.KickStatus();
            return response != null && IsOk(response.Value);
        });

        // Engine version of the editor the keys go to: the connected editor, else the Unreal process in
        // front (or the last one seen), read from its Engine/Build/Build.version.
        public EngineVersion CurrentEngineVersion()
        {
            var target = this.PickTarget(null);
            if (target?.Engine is EngineVersion connected)
            {
                return connected;
            }

            var foreground = VersionOfUnrealProcess(GetForegroundProcessId());
            if (foreground != null)
            {
                this._lastUnrealVersion = foreground;
                return foreground.Value;
            }

            if (this._lastUnrealVersion == null)
            {
                foreach (var process in Process.GetProcesses())
                {
                    using (process)
                    {
                        var version = VersionOfUnrealProcess(process.Id);
                        if (version != null)
                        {
                            this._lastUnrealVersion = version;
                            break;
                        }
                    }
                }
            }

            return this._lastUnrealVersion ?? EngineVersion.Default;
        }

        private void StartStatusLoop()
        {
            this._statusTimer = new Timer(_ => this.StatusTick(force: false), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(300));
        }

        private void StopStatusLoop()
        {
            this._statusTimer?.Dispose();
            this._statusTimer = null;
        }

        private async Task<Boolean?> RunAndRefreshAsync(Dictionary<String, Object> payload)
        {
            var result = await Task.Run<Boolean?>(() =>
            {
                var target = this.PickTarget(null);
                if (target == null)
                {
                    return null;
                }

                var response = Request(target, payload);
                if (response == null || !IsOk(response.Value))
                {
                    return null;
                }

                return response.Value.TryGetProperty("executed", out var executed) && executed.ValueKind == JsonValueKind.True;
            });

            this.KickStatus();
            return result;
        }

        // Refresh the buttons right after a press instead of waiting for the next poll.
        private void KickStatus() => ThreadPool.QueueUserWorkItem(_ =>
        {
            Thread.Sleep(150);
            this.StatusTick(force: true);
        });

        private void StatusTick(Boolean force)
        {
            if (Interlocked.Exchange(ref this._statusBusy, 1) == 1)
            {
                return;
            }

            try
            {
                var target = this.PickTarget(null);
                if (target == null)
                {
                    this.Publish(EditorStatus.Disconnected);
                    return;
                }

                var inFront = GetForegroundProcessId() == target.Pid;
                if (!force && !inFront && ++this._statusTick % 3 != 0)
                {
                    return;
                }

                var response = Request(target, new Dictionary<String, Object>
                {
                    ["cmd"] = "status",
                    ["commands"] = EditorCatalog.WatchedCommands,
                    ["since"] = Math.Max(0, target.LastEventSeq),
                });

                if (response == null || !IsOk(response.Value))
                {
                    return;
                }

                var root = response.Value;
                this.HandleEvents(target, root);
                this.HandleLists(target, root);
                this.Publish(ParseStatus(root));
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Status poll failed");
            }
            finally
            {
                Interlocked.Exchange(ref this._statusBusy, 0);
            }
        }

        private void HandleEvents(EditorInstance target, JsonElement root)
        {
            var seq = root.TryGetProperty("eventSeq", out var s) ? s.GetInt64() : 0;
            if (target.LastEventSeq < 0)
            {
                target.LastEventSeq = seq; // first contact: do not replay old events
                return;
            }

            if (root.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in events.EnumerateArray())
                {
                    var eventSeq = e.GetProperty("seq").GetInt64();
                    if (eventSeq > target.LastEventSeq)
                    {
                        var name = e.GetProperty("name").GetString();
                        PluginLog.Info($"Editor event: {name}");
                        this.EditorEvent?.Invoke(name);
                    }
                }
            }

            target.LastEventSeq = Math.Max(target.LastEventSeq, seq);
        }

        // Folder lists are downloaded only when the editor reports a new revision of them.
        private void HandleLists(EditorInstance target, JsonElement root)
        {
            var levelsRevision = root.TryGetProperty("levelsRevision", out var lr) ? lr.GetInt32() : -1;
            if (levelsRevision != target.LevelsRevision
                && Request(target, new Dictionary<String, Object> { ["cmd"] = "levels" }) is JsonElement levels && IsOk(levels))
            {
                target.LevelsRevision = levels.TryGetProperty("revision", out var r) ? r.GetInt32() : levelsRevision;
                target.Lists["levels"] = ParseList(levels.GetProperty("levels"), "path");
            }

            var listsRevision = root.TryGetProperty("listsRevision", out var sr) ? sr.GetInt32() : -1;
            if (listsRevision != target.ListsRevision
                && Request(target, new Dictionary<String, Object> { ["cmd"] = "lists" }) is JsonElement lists && IsOk(lists))
            {
                target.ListsRevision = lists.TryGetProperty("revision", out var r) ? r.GetInt32() : listsRevision;
                foreach (var list in lists.GetProperty("lists").EnumerateObject())
                {
                    target.Lists[list.Name] = ParseList(list.Value, "id");
                }
            }

            // Another editor in front brings its own lists.
            this.HasLists = target.ListsRevision > 0;
            foreach (var (name, items) in target.Lists)
            {
                if (!this._lists.TryGetValue(name, out var known) || !known.SequenceEqual(items))
                {
                    this._lists[name] = items;
                    PluginLog.Info($"List '{name}' updated: {items.Count}");
                    this.ListsChanged?.Invoke(name);
                }
            }
        }

        private static IReadOnlyList<ListItem> ParseList(JsonElement items, String idProperty) =>
            items.EnumerateArray().Select(i => new ListItem(
                i.GetProperty(idProperty).GetString(),
                i.GetProperty("name").GetString(),
                i.TryGetProperty("pinned", out var pinned) && pinned.GetBoolean())).ToArray();

        private static EditorStatus ParseStatus(JsonElement root)
        {
            if (!root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Object)
            {
                return new EditorStatus { Connected = true };
            }

            var commands = new Dictionary<String, (Boolean, Boolean)>();
            if (status.TryGetProperty("commands", out var states) && states.ValueKind == JsonValueKind.Object)
            {
                foreach (var state in states.EnumerateObject())
                {
                    var pair = state.Value.EnumerateArray().Select(v => v.ValueKind == JsonValueKind.True).ToArray();
                    if (pair.Length == 2)
                    {
                        commands[state.Name] = (pair[0], pair[1]);
                    }
                }
            }

            return new EditorStatus
            {
                Connected = true,
                Pie = status.TryGetProperty("pie", out var pie) ? pie.GetString() : "none",
                Paused = status.TryGetProperty("paused", out var paused) && paused.ValueKind == JsonValueKind.True,
                Compiling = status.TryGetProperty("compiling", out var compiling) && compiling.ValueKind == JsonValueKind.True,
                Compile = status.TryGetProperty("compile", out var compile) ? compile.GetString() : "none",
                Errors = status.TryGetProperty("errors", out var errors) ? errors.GetInt32() : 0,
                Values = status.TryGetProperty("values", out var values) && values.ValueKind == JsonValueKind.Object
                    ? values.EnumerateObject().ToDictionary(v => v.Name, v => v.Value.GetString())
                    : new Dictionary<String, String>(),
                Level = status.TryGetProperty("level", out var level) ? level.GetString() : "",
                Commands = commands,
            };
        }

        private void Publish(EditorStatus status)
        {
            if (status.SameAs(this.Status))
            {
                return;
            }

            this.Status = status;
            this.StatusChanged?.Invoke();
        }

        private static EngineVersion? VersionOfUnrealProcess(Int32 pid)
        {
            if (pid <= 0)
            {
                return null;
            }

            try
            {
                using var process = Process.GetProcessById(pid);
                var name = process.ProcessName;
                if (!name.StartsWith("UnrealEditor", StringComparison.OrdinalIgnoreCase)
                    && !name.StartsWith("UE4Editor", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var path = process.MainModule?.FileName;
                return path == null ? null : EngineVersion.FromEditorExecutable(path) ?? (name.StartsWith("UE4", StringComparison.OrdinalIgnoreCase) ? new EngineVersion(4, 27) : null);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }
    }
}
