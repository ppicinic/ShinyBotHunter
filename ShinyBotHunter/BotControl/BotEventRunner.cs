using ShinyBotHunter.Games;
using System.Threading.Channels;

namespace ShinyBotHunter.BotControl
{
    public class BotEventRunner(EmulatorSlotRegistry slots, Func<Task> refreshDashboard, Func<string, Task> notifyStop, ILogger<BotEventRunner> logger)
    {
        // A running event is signalled under the gate and awaited outside it, because its teardown in RunEventAsync
        // takes the gate; this returns once that teardown and its dashboard refresh have run.
        public async Task CancelAsync(int pos)
        {
            Task? running = null;
            await slots.Gate.WaitAsync();
            try
            {
                if (!slots.Entries.TryGetValue(pos, out var entry))
                {
                    throw new ArgumentException($"Nothing is running at position {pos}.");
                }
                if (entry.EventTask is not null)
                {
                    entry.CancellationTokenSource!.Cancel();
                    running = entry.EventTask;
                }
                else if (entry.Event is not null)
                {
                    entry.Event = null;
                    entry.GameState = null;
                }
                else
                {
                    // Dispose never calls back into BotService, so awaiting it under the gate is safe.
                    await entry.Bot!.DisposeAsync();
                    slots.Entries.TryRemove(pos, out _);
                }
            }
            finally
            {
                slots.Gate.Release();
            }
            if (running is not null)
            {
                await running;
            }
        }

        // Only called under the gate, so RunEventAsync always reaches its gate wait asynchronously and cannot clear
        // EventTask before this assigns it.
        public void StartEvent(int key, BotAndOrEvent entry, IBotEvent ev, GameState state, string name, string? emulator, bool removeWhenDone)
        {
            var cts = new CancellationTokenSource();
            entry.Event = ev;
            entry.EventName = name;
            entry.CancellationTokenSource = cts;
            entry.PartyRead = null;
            using (logger.BeginScope("{event} on {emulator} ({flavor})", name, emulator, state.Profile.Flavor))
            {
                entry.EventTask = RunEventAsync(key, entry, ev.ExecuteAsync(state, cts.Token), cts, state, name, removeWhenDone);
            }
        }

        // Owns the whole teardown, cancelled or finished, so the order is decided in one place. Never faults: a crash
        // is logged here, and the refresh is caught because nothing is sure to await a natural finish.
        private async Task RunEventAsync(int key, BotAndOrEvent entry, Task eventTask, CancellationTokenSource cts, GameState state, string name, bool removeWhenDone)
        {
            bool faulted = false;
            try
            {
                await eventTask;
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                faulted = true;
                logger.LogError(ex, "[BotService] Event '{Name}' crashed. State: {State}", name, state.State.TryPeek(out var crashedAt) ? crashedAt : EventState.None);
            }

            bool cancelled = cts.IsCancellationRequested;
            if (!cancelled)
            {
                await cts.CancelAsync();
            }

            string? notice = null;
            await slots.Gate.WaitAsync();
            try
            {
                bool pending = (cancelled || faulted) && !removeWhenDone && state.TargetPokemon is not null;
                if (pending)
                {
                    if (state.State.Count == 0)
                    {
                        state.State.Push(EventState.Waiting);
                    }
                    else
                    {
                        state.SwapState(EventState.Waiting);
                    }
                    notice = $"{state.TargetPokemon!.GameFileName}: event '{name}' stopped with {state.TargetPokemon.PokemonData.Name} in the game and not recorded. Press Resume once the game stands in the field to record it.";
                    logger.LogWarning("[BotService] {Sentence}", notice);
                }
                bool parked = state.State.TryPeek(out var top) && top == EventState.Waiting;
                // A crash leaves the stack at the state it died in, which the dashboard would keep showing as busy.
                if (!pending && (cancelled || (faulted && !parked)))
                {
                    entry.Event = null;
                    entry.GameState = null;
                }
                else if (!parked)
                {
                    entry.Event = null;
                }
                entry.EventTask = null;
                entry.CancellationTokenSource = null;
                entry.PartyRead = null;
                if (removeWhenDone)
                {
                    // The key captured at start, not a position read back from the event.
                    slots.Entries.TryRemove(key, out _);
                }
            }
            finally
            {
                slots.Gate.Release();
            }

            if (notice is not null)
            {
                try
                {
                    await notifyStop(notice);
                }
                catch (ChannelClosedException ex)
                {
                    logger.LogWarning(ex, "[BotService] The stop notice was not sent: {Sentence}", notice);
                }
            }

            try
            {
                await refreshDashboard();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "[BotService] Dashboard refresh after event '{Name}' failed: ", name);
            }
        }
    }
}
