namespace Loupedeck.InstantActionsUnrealPlugin
{
    using System;
    using System.Collections.Concurrent;
    using System.Collections.Generic;
    using System.Linq;
    using System.Threading.Tasks;

    // Dial and roller actions (MX Creative Dialpad and other devices with dials), one parameter per dial.
    public class EditorDialAdjustment : PluginDynamicAdjustment
    {
        // A fast spin reports many ticks at once; more than this per event only makes the editor lag behind.
        private const Int32 MaxTicksPerEvent = 8;
        private static readonly TimeSpan PositionLifetime = TimeSpan.FromSeconds(2);

        private readonly ConcurrentDictionary<String, DialState> _states = new ConcurrentDictionary<String, DialState>();

        public EditorDialAdjustment()
            : base(hasReset: false)
        {
            this.DisplayName = "Unreal Editor Dial";
            this.GroupName = "Dials";

            foreach (var dial in DialCatalog.All)
            {
                var parameter = this.AddParameter(dial.Id, dial.Name, "Dials");
                parameter.Description = dial.Description;
            }
        }

        private InstantActionsUnrealPlugin Owner => this.Plugin as InstantActionsUnrealPlugin;

        protected override Boolean OnLoad()
        {
            if (this.Owner != null)
            {
                this.Owner.Bridge.StatusChanged += this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged += this.OnLanguageChanged;
            return true;
        }

        protected override Boolean OnUnload()
        {
            if (this.Owner != null)
            {
                this.Owner.Bridge.StatusChanged -= this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void ApplyAdjustment(String actionParameter, Int32 diff)
        {
            if (diff == 0 || !DialCatalog.TryGet(actionParameter, out var dial))
            {
                return;
            }

            var state = this._states.GetOrAdd(dial.Id, _ => new DialState());
            lock (state)
            {
                // Ticks of the opposite direction cancel the ones that were not sent yet.
                state.Pending = Math.Clamp(state.Pending + diff, -MaxTicksPerEvent, MaxTicksPerEvent);
                if (state.Running)
                {
                    return;
                }

                state.Running = true;
            }

            _ = Task.Run(() => this.DrainAsync(dial, state));
        }

        protected override String GetAdjustmentDisplayName(String actionParameter, PluginImageSize imageSize) =>
            DialCatalog.TryGet(actionParameter, out var dial) ? this.Plugin.Localize(dial.Name) : actionParameter;

        protected override String GetAdjustmentValue(String actionParameter)
        {
            var status = this.Owner?.Bridge.Status;
            if (status == null || !DialCatalog.TryGet(actionParameter, out var dial))
            {
                return null;
            }

            if (dial.ValueKey != null)
            {
                return status.Values.TryGetValue(dial.ValueKey, out var value) ? value : null;
            }

            var current = this.CurrentIndex(dial, status);
            return current >= 0 && EditorCatalog.TryGet(dial.Cycle[current], out var action) ? this.Plugin.Localize(action.Name) : null;
        }

        private async Task DrainAsync(Dial dial, DialState state)
        {
            while (true)
            {
                Int32 ticks;
                lock (state)
                {
                    ticks = state.Pending;
                    state.Pending = 0;
                    if (ticks == 0)
                    {
                        state.Running = false;
                        return;
                    }
                }

                try
                {
                    await this.TurnAsync(dial, state, ticks);
                }
                catch (Exception ex)
                {
                    PluginLog.Warning(ex, $"Dial '{dial.Id}' failed");
                }

                this.AdjustmentValueChanged(dial.Id);
            }
        }

        private async Task TurnAsync(Dial dial, DialState state, Int32 ticks)
        {
            if (dial.ApiDial != null)
            {
                if (await this.Owner.Bridge.TryTurnDialAsync(dial.ApiDial, ticks) == null)
                {
                    this.Owner.Runner.ShowHint(dial.Name);
                }

                return;
            }

            if (dial.Cycle != null)
            {
                var current = this.CurrentIndex(dial, this.Owner.Bridge.Status);
                var next = current < 0 ? 0 : Math.Clamp(current + ticks, 0, dial.Cycle.Count - 1);
                if (next != current && EditorCatalog.TryGet(dial.Cycle[next], out var target))
                {
                    state.Index = next;
                    state.Turned = DateTime.UtcNow;
                    await this.Owner.Runner.RunAsync(target);
                }

                return;
            }

            if (EditorCatalog.TryGet(ticks > 0 ? dial.Increase : dial.Decrease, out var step))
            {
                for (var i = 0; i < Math.Abs(ticks); i++)
                {
                    if (!await this.Owner.Runner.RunAsync(step))
                    {
                        return;
                    }
                }
            }
        }

        // The position just set by the dial wins over the editor state, which arrives a moment later.
        // Without the editor plugin the last position is all there is.
        private Int32 CurrentIndex(Dial dial, EditorStatus status)
        {
            this._states.TryGetValue(dial.Id, out var state);
            if (state != null && state.Index >= 0 && (!status.Connected || DateTime.UtcNow - state.Turned < PositionLifetime))
            {
                return state.Index;
            }

            for (var i = 0; i < dial.Cycle.Count; i++)
            {
                if (EditorCatalog.TryGet(dial.Cycle[i], out var action) && status.IsChecked(action.UiCommand))
                {
                    return i;
                }
            }

            return -1;
        }

        private void OnStatusChanged()
        {
            foreach (var dial in DialCatalog.All.Where(d => d.ValueKey != null || d.Cycle != null))
            {
                this.AdjustmentValueChanged(dial.Id);
            }
        }

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        private sealed class DialState
        {
            public Int32 Pending;
            public Boolean Running;
            public Int32 Index = -1;
            public DateTime Turned;
        }
    }
}
