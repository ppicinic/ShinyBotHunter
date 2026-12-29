using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Dppt
{
    public class DpptBattleEvent : AbstractBotEvent<GameState>
    {
        // The opening is one unchanged snapshot from state 9 to the menu: 12.9 s, and 1.9 s more for a shiny.
        private static readonly TimeSpan Stale = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan ChecksumWindow = TimeSpan.FromSeconds(2);

        private readonly PokemonPersistenceService persistence;
        private readonly ShinyAlertService alerts;
        private readonly DpptPointerService addresses;
        private readonly ILogger<DpptBattleEvent> logger;

        public DpptBattleEvent(PokemonPersistenceService persistence, ShinyAlertService alerts, DpptPointerService addresses,
            ILogger<DpptBattleEvent> logger)
        {
            this.persistence = persistence;
            this.alerts = alerts;
            this.addresses = addresses;
            this.logger = logger;
        }

        public override async Task<GameState> ExecuteWithResultAsync(GameState state, CancellationToken cancellationToken)
        {
            await RunAsync(state, addresses, persistence.AddEncounterAsync, p => alerts.NotifyTargetFoundAsync(p),
                s => alerts.NotifyStopAsync(s), Stale, ChecksumWindow, logger, cancellationToken);
            return state;
        }

        internal static async Task<string?> RunAsync(GameState state, DpptPointerService addresses,
            Func<PersistPokemonData, Task> addEncounter, Func<PersistPokemonData, Task> notifyTargetFound, Func<string, Task> notifyStop,
            TimeSpan stale, TimeSpan checksumWindow, ILogger logger, CancellationToken ct)
        {
            IBot bot = state.Bot;
            try
            {
                await GameStateWait.UntilAsync(bot.State, "the battle menu", s => s.Screen == GameScreen.BattleMenu, stale, logger, ct);

                ChainBlockRequest[] setup =
                [
                    new(addresses.FieldSystem, addresses.BattleSetupFlagsHops, 4),
                    new(addresses.FieldSystem, addresses.WildPartyHops, 4 + addresses.PartyPokemonSize),
                ];
                PokemonData Wild(ChainBlockResult[] blocks) => bot.Profile.Parser.Parse(blocks[1].Bytes[4..])!;
                (bool read, ChainBlockResult[] battle) = await GameStateWait.TryUntilAsync(() => bot.ReadChainBlocksAsync(setup, ct: ct),
                    b => b.All(Ok) && (!IsOneWild(b) || !Wild(b).IsCorrupt), null, null, ct, deadline: checksumWindow);
                if (!read)
                {
                    string cause = !Ok(battle[0]) ? $"the setup flags did not read ({Failure(battle[0])})"
                        : !Ok(battle[1]) ? $"the wild party did not read ({Failure(battle[1])})"
                        : "its record failed its checksum";
                    return await StopAsync(state, $"the wild Pokémon could not be read in {checksumWindow.TotalSeconds:0} s: {cause}. "
                        + "It was not logged, and it may be shiny. Resume will neither record nor save a catch: "
                        + "if you catch it, save by hand before you press Resume.", notifyStop, logger);
                }
                if (!IsOneWild(battle))
                {
                    return await StopAsync(state, $"this is not a battle with one wild Pokémon: the setup flags read 0x{SetupFlags(battle):X} "
                        + $"and the wild party count reads {WildCount(battle)}.", notifyStop, logger);
                }

                PokemonData wild = Wild(battle);
                logger.LogInformation("[DpptBattle] {Name} Lv {Level} PID {Pid:X8} shiny {IsShiny}", wild.Name, wild.Level, wild.PID, wild.IsShiny);
                if (await OrchestratorEvent.LogEncounterAndAskTargetAsync(state, wild, addEncounter, notifyTargetFound, logger))
                {
                    logger.LogInformation("[DpptBattle] a target: waiting at the battle menu, nothing pressed");
                }
                return null;
            }
            catch (GameStateTimeoutException ex)
            {
                return await StopAsync(state, $"{ex.Message}.", notifyStop, logger);
            }
        }

        private static bool Ok(ChainBlockResult block) => block.Status == ChainBlockStatus.Ok;

        private static string Failure(ChainBlockResult block) => $"{block.Status} at hop {block.Hop}";

        private static uint SetupFlags(ChainBlockResult[] battle) => BitConverter.ToUInt32(battle[0].Bytes, 0);

        private static int WildCount(ChainBlockResult[] battle) => BitConverter.ToInt32(battle[1].Bytes, 0);

        private static bool IsOneWild(ChainBlockResult[] battle) => SetupFlags(battle) == 0 && WildCount(battle) == 1;

        private static async Task<string> StopAsync(GameState state, string reason, Func<string, Task> notifyStop, ILogger logger)
        {
            string sentence = $"{state.Bot.GameFileName}: {reason} The hunt is waiting: finish the battle by hand, then press Resume.";
            logger.LogWarning("[DpptBattle] stopped: {Sentence}", sentence);
            state.SwapState(EventState.Waiting);
            state.StoppedForTrainer = true;
            await OrchestratorEvent.TellAsync(notifyStop, sentence, logger);
            return sentence;
        }
    }
}
