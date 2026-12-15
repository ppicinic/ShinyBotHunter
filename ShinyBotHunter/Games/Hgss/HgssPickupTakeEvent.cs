using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;

namespace ShinyBotHunter.Games.Hgss
{
    // Every press is confirmed by the next snapshot on app.state, partyMonIndex or the printer; nothing is retried.
    public class HgssPickupTakeEvent : AbstractBotEvent<bool>
    {
        private static readonly TimeSpan StartMenuStale = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan PartyMenuStale = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan StepStale = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan FieldFreeStale = TimeSpan.FromSeconds(10);

        private readonly IBot bot;
        private readonly PokemonStateReader reader;
        private readonly PickupConfig config;
        private readonly PickupTally tally;
        private readonly ILogger<HgssPickupTakeEvent> logger;

        public HgssPickupTakeEvent(IBot bot, PokemonStateReader reader, PickupConfig config, PickupTally tally, ILogger<HgssPickupTakeEvent> logger)
        {
            this.bot = bot;
            this.reader = reader;
            this.config = config;
            this.tally = tally;
            this.logger = logger;
        }

        public override async Task<bool> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            Func<string, Task> run = async macro =>
            {
                bot.RunMacroString(macro);
                await bot.WaitForMacroAsync(cancellationToken);
            };
            string? park = await TakeAsync(state, bot.State, (HgssPointerService)bot.Addresses, config, StepStale, FieldFreeStale, run, bot.ClearMacro,
                () => reader.GetPartyState(bot), bot.Profile.IsPickupMember!, tally, bot.GameFileName, logger, cancellationToken);
            return park is null;
        }

        // Null when every Pickup member is empty-handed afterwards, otherwise the reason the event parked in Waiting.
        internal static async Task<string?> TakeAsync(
            GameState state, IGameStateReader game, HgssPointerService addresses, PickupConfig config, TimeSpan stepStale, TimeSpan fieldFreeStale, Func<string, Task> run, Action clear, Func<Task<PokemonState>> readParty,
            Func<PokemonData, bool> isPickupMember, PickupTally tally, string gameFileName, ILogger logger, CancellationToken ct)
        {
            Stopwatch trip = Stopwatch.StartNew();
            try
            {
                // BattleComplete can come on a field task, where the X would be confirmed by the task already running.
                await GameStateWait.UntilAsync(game, "the field free before the Pickup trip", s => s.Screen == GameScreen.FieldFree,
                    fieldFreeStale, logger, ct);

                await run("T.X");
                await GameStateWait.UntilAsync(game, "the start menu after X", s => s.Screen == GameScreen.FieldTask,
                    StartMenuStale, logger, ct);

                await run(Touch(config.PokemonTouch));
                await GameStateWait.UntilAsync(game, "the party menu after POKéMON",
                    s => s.Screen == GameScreen.OtherApp && s.AppState == addresses.PartyMenuList, PartyMenuStale, logger, ct);

                // The list is on screen, with an item icon on each holder's card: the party is read here, not before.
                PokemonState party = await readParty();
                List<int> slots = [];
                int members = 0;
                for (int i = 0; i < party.PartySize; i++)
                {
                    PokemonData member = party.PartyPokemon[i]!;
                    if (!isPickupMember(member))
                    {
                        continue;
                    }
                    members++;
                    if (member.HeldItem != 0)
                    {
                        slots.Add(i);
                    }
                }
                logger.LogInformation("[Pickup] held {Held} of {Members} pickup members; {Action}", slots.Count, members, slots.Count > 0 ? "take" : "nothing to take");

                foreach (int i in slots)
                {
                    PokemonData member = party.PartyPokemon[i]!;
                    // Mail shows Mail where Item is; left held, it is the still-holds stop below.
                    if (ItemIdIsMail(member.HeldItem))
                    {
                        logger.LogInformation("[Pickup] slot {Slot} ({Name}) holds mail, item {Item}; not visited", i + 1, member.Name, member.HeldItem);
                        continue;
                    }

                    await run(Touch(config.SlotTouches[i]));
                    await GameStateWait.UntilAsync(game, $"slot {i + 1}'s context menu",
                        s => s.AppState == addresses.PartyMenuContextMenu && s.PartyMonIndex == i, stepStale, logger, ct);

                    await run(Touch(config.ItemTouch));
                    await GameStateWait.UntilAsync(game, $"slot {i + 1}'s Item menu", s => s.AppState == addresses.PartyMenuItemMenu, stepStale, logger, ct);

                    await run(Touch(config.TakeTouch));
                    await GameStateWait.UntilAsync(game, $"slot {i + 1}'s take message at the arrow",
                        s => s.AppState == addresses.PartyMenuTakeMessage && s.TextPrinter is 2 or 3, stepStale, logger, ct);

                    await run("T.A");
                    await GameStateWait.UntilAsync(game, $"the party list after slot {i + 1}'s take", s => s.AppState == addresses.PartyMenuList, stepStale, logger, ct);
                    logger.LogInformation("[Pickup] took item {Item} from slot {Slot} ({Name})", member.HeldItem, i + 1, member.Name);
                    await tally.RecordAsync(gameFileName, state.Milestone, member.HeldItem);
                }

                await run(Touch(config.CancelTouch));
                await GameStateWait.UntilAsync(game, "the field free after CANCEL", s => s.Screen == GameScreen.FieldFree,
                    fieldFreeStale, logger, ct);
            }
            catch (GameStateTimeoutException ex)
            {
                return Park(state, clear, $"Pickup: {ex.Message}", logger);
            }
            logger.LogInformation("[Pickup] trip took {TripMs} ms", trip.ElapsedMilliseconds);

            PokemonState after = await readParty();
            for (int i = 0; i < after.PartySize; i++)
            {
                PokemonData member = after.PartyPokemon[i]!;
                if (isPickupMember(member) && member.HeldItem != 0)
                {
                    return Park(state, clear, $"Pickup: {member.Name} still holds item {member.HeldItem} after the take; check the Pokémon menu.", logger);
                }
            }
            return null;
        }

        // ItemIdIsMail, pokeheartgold src/item.c: ITEM_GRASS_MAIL (137) to ITEM_BRICK_MAIL (148).
        private static bool ItemIdIsMail(ushort item) => item is >= 137 and <= 148;

        private static string Touch(int[] xy) => $"{GameStateWait.MenuWait}S.{xy[0]}.{xy[1]}.3";

        private static string Park(GameState state, Action clear, string reason, ILogger logger)
        {
            clear();
            logger.LogWarning("[Pickup] {Reason}", reason);
            state.SwapState(EventState.Waiting);
            return reason;
        }
    }
}
