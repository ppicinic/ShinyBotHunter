using ShinyBotHunter.Bot;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pokemon;
using System.Collections.Concurrent;

namespace ShinyBotHunter.Service
{
    public class EmulatorSlotRegistry(int maxEmulators)
    {
        // Writers (anything changing Entries or an entry's fields) hold the gate across check-then-act. Readers never
        // take it: ResumeAsync awaits a running hunt under it, and that hunt's reads would deadlock. Not re-entrant.
        public SemaphoreSlim Gate { get; } = new(1, 1);

        // Written only under Gate; concurrent so the lock-free readers can enumerate it.
        public ConcurrentDictionary<int, BotAndOrEvent> Entries { get; } = new();

        // The caller holds Gate.
        public (List<int> Occupied, int Next) AllocatePosition()
        {
            var positions = Entries.Keys.Concat(Entries.Values.SelectMany(e => e.GetBotPositions())).Distinct().Order().ToList();
            if (positions.Count() >= maxEmulators)
            {
                throw new Exception("No open space to start any new emulators");
            }
            int newPos = positions.Count() == 0 ? 0 : -1;
            for (int i = 0; i < positions.Count() && newPos == -1; i++)
            {
                if (positions[i] != i)
                {
                    newPos = i;
                }
            }
            if(newPos == -1)
            {
                newPos = positions.Count();
            }
            return (positions, newPos);
        }
    }

    public class BotAndOrEvent
    {
        public BotAndOrEvent() { }
        public BotAndOrEvent(IBot bot) 
        {
            Bot = bot;
        }
        public int? BotPosition { get; set; }
        public IBot? Bot { get; set; }

        public GameContext? Context { get; set; }
        public IBotEvent? Event { get; set; }
        public Task? EventTask { get; set; }
        public GameState? GameState { get; set; }
        public CancellationTokenSource? CancellationTokenSource { get; set; }
        public string? EventName { get; set; }

        // Written only under the gate, read lock-free once into a local. Null: not read since the bot became idle; a
        // null result: the read failed or the party was empty, and the task is dropped once awaited, so it is retried.
        public Task<PokemonState?>? PartyRead { get; set; }
        public string GetName(int pos)
        {
            return EventName is not null ? EventName : $"Bot {pos}";
        }

        public int[] GetBotPositions()
        {
            if (Event is not null)
            {
                if(Event.BotPositions is not null && Event.BotPositions.Length > 0)
                {
                    return Event.BotPositions;
                }
            }
            if(BotPosition is not null)
            {
                return [BotPosition.Value];
            }
            return [];
        }
    }
}
