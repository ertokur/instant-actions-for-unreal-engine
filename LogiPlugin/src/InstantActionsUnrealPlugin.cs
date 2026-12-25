namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;

    // Plugin-level logic: owns the bridge to the running Unreal Editor instances and the haptic events.
    public class InstantActionsUnrealPlugin : Plugin
    {
        // Hybrid: editor actions fall back to keyboard shortcuts when the editor plugin is not installed.
        public override Boolean UsesApplicationApiOnly => false;

        // Application plugin: linked to Unreal Editor (see UnrealEditorApplication / applicationPatterns).
        public override Boolean HasNoApplication => false;

        // Haptic events for MX Master 4 (waveforms: package/events/extra/eventMapping.yaml, changeable in Options+).
        private static readonly (String Name, String DisplayName, String Description)[] HapticEvents =
        {
            ("pieStarted", "Play started", "A Play In Editor / Simulate session started"),
            ("pieStopped", "Play stopped", "The Play In Editor / Simulate session ended"),
            ("compileSucceeded", "Live Coding succeeded", "Live Coding compiled and patched the editor"),
            ("compileFailed", "Live Coding failed", "Live Coding reported compile errors"),
            ("logError", "New error in the log", "An error was written to the Output Log"),
        };

        private readonly Object _bridgeLock = new Object();
        private UnrealBridge _bridge;
        private ActionRunner _runner;

        // Created lazily: commands may be loaded before or after Plugin.Load().
        internal UnrealBridge Bridge
        {
            get
            {
                lock (this._bridgeLock)
                {
                    return this._bridge ??= new UnrealBridge(this.GetPluginDataDirectory());
                }
            }
        }

        internal ActionRunner Runner
        {
            get
            {
                lock (this._bridgeLock)
                {
                    return this._runner ??= new ActionRunner(this);
                }
            }
        }

        public InstantActionsUnrealPlugin()
        {
            PluginLog.Init(this.Log);
        }

        public override void Load()
        {
            foreach (var (name, displayName, description) in HapticEvents)
            {
                this.PluginEvents.AddEvent(name, this.Localize(displayName), this.Localize(description));
            }

            this.Bridge.EditorEvent += this.OnEditorEvent;
            this.Bridge.Start();
        }

        public override void Unload()
        {
            lock (this._bridgeLock)
            {
                if (this._bridge != null)
                {
                    this._bridge.EditorEvent -= this.OnEditorEvent;
                    this._bridge.Dispose();
                    this._bridge = null;
                }
            }
        }

        private void OnEditorEvent(String name)
        {
            foreach (var (eventName, _, _) in HapticEvents)
            {
                if (eventName == name)
                {
                    this.PluginEvents.RaiseEvent(name);
                    return;
                }
            }
        }
    }
}
