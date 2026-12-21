namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;

    // Plugin-level logic: owns the bridge to the running Unreal Editor instances.
    public class InstantActionsUnrealPlugin : Plugin
    {
        // Talks to Unreal through its own localhost bridge, never by sending keystrokes.
        public override Boolean UsesApplicationApiOnly => true;

        // Application plugin: linked to Unreal Editor (see UnrealEditorApplication / applicationPatterns).
        public override Boolean HasNoApplication => false;

        private readonly Object _bridgeLock = new Object();
        private UnrealBridge _bridge;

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

        public InstantActionsUnrealPlugin()
        {
            PluginLog.Init(this.Log);
        }

        public override void Load()
        {
            this.Bridge.Start();
        }

        public override void Unload()
        {
            lock (this._bridgeLock)
            {
                this._bridge?.Dispose();
                this._bridge = null;
            }
        }
    }
}
