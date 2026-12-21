using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    [Collection("macro-registry")]
    public class HgssTogepiEggEventTests
    {
        private static readonly HgssPointerService Table = new();
        private const uint FieldSystem = 0x02300000;

        private static readonly StaticLocation Start = new("Togepi egg", "", StaticKind.Egg, 175, new Anchor(157, 6, 9, 0, 0), Direction.Up, true);
        private static readonly GameSnapshot FieldFree = new(GameScreen.FieldFree, null, null, null, null);

        private const string SaveTouch = "S.125.75.3";
        private const string SaveA = "W.5;H.A.6";
        private const string SaveB = "W.5;H.B.6";

        public HgssTogepiEggEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private static void Stand(FakeMemoryClient memory, int map, int x, int y, Direction facing)
        {
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.MapIdOffset), BitConverter.GetBytes((ushort)map));
            memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)facing]);
            memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)x << 16));
            memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)y << 16));
        }

        private sealed class FreeField(Action read) : IGameStateReader
        {
            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                read();
                return Task.FromResult(FieldFree);
            }
        }

        // Turns on H.Up.3, then follows the save's presses as HgssPrimoEggEventTests.SavingGame does (reading 3).
        private sealed class TurningAndSavingGame(FakeMemoryClient memory) : IGameStateReader
        {
            private GameSnapshot snapshot = FieldFree;
            private uint counter = 22;
            private ushort sector = 1;
            private uint? app;

            public List<string> Presses { get; } = [];
            public int Flushes { get; private set; }

            public FakeBot Bot => new(Task.CompletedTask)
            {
                State = this,
                Overworld = new HgssOverworldReader(memory, Table),
                Pressed = Press,
                ChainBlocks = _ => Read(),
                Flushed = () => { Flushes++; return Task.CompletedTask; },
            };

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(snapshot);

            private void Press(string macro)
            {
                Presses.Add(macro);
                if (macro == "H.Up.3") memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)Direction.Up]);
                else if (macro == SaveTouch)
                {
                    snapshot = new GameSnapshot(GameScreen.FieldTask, null, null, null, Table.StartMenuTask, StartMenuState: 7);
                    app = 4;
                }
                else if (macro == SaveA && app == 4) app = 7;
                else if (macro == SaveA && app == 7)
                {
                    counter++;
                    sector = 0;
                    app = null;
                    snapshot = new GameSnapshot(GameScreen.FieldTask, null, null, null, Table.StartMenuTask, StartMenuState: 3);
                }
                else if (macro == SaveB) snapshot = FieldFree;
            }

            private ChainBlockResult[] Read() =>
            [
                new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(counter)),
                new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(sector)),
                app is null ? new(ChainBlockStatus.NullPointer, 1, []) : new(ChainBlockStatus.Ok, 2, BitConverter.GetBytes(Table.SaveAppTaskFunction)),
                app is null ? new(ChainBlockStatus.NullPointer, 1, []) : new(ChainBlockStatus.Ok, 3, BitConverter.GetBytes(app.Value)),
            ];
        }

        private static Task<string> NoWalk() => throw new InvalidOperationException("walked");

        [Fact]
        public async Task Start_OnTheTileFacingTheStart_PressesNothingAndDoesNotSave()
        {
            FakeMemoryClient memory = new();
            Stand(memory, 157, 6, 9, Direction.Up);
            TurningAndSavingGame game = new(memory);
            FakeBot bot = game.Bot;

            await HgssTogepiEggEvent.EnsureStartPositionAsync(bot, Table, Start, NoWalk, NullLogger.Instance, CancellationToken.None);

            Assert.Empty(game.Presses);
            Assert.Empty(bot.Macros);
            Assert.Equal(0, game.Flushes);
        }

        [Fact]
        public async Task Start_OnAnotherMap_RefusesAndPressesNothing()
        {
            FakeMemoryClient memory = new();
            Stand(memory, 73, 469, 258, Direction.Down);
            TurningAndSavingGame game = new(memory);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                HgssTogepiEggEvent.EnsureStartPositionAsync(game.Bot, Table, Start, NoWalk, NullLogger.Instance, CancellationToken.None));

            Assert.Equal("Bot is on map 73 but the hunt starts on map 157. Load a save in the right area before starting this hunt.", ex.Message);
            Assert.Empty(game.Presses);
            Assert.Equal(0, game.Flushes);
        }

        [Fact]
        public async Task Start_OnTheTileFacingLeft_TurnsThenSavesOnce()
        {
            FakeMemoryClient memory = new();
            Stand(memory, 157, 6, 9, Direction.Left);
            TurningAndSavingGame game = new(memory);
            FakeBot bot = game.Bot;
            HgssNavigatorEvent navigator = new(new PokemonStateReader(), _ => Task.CompletedTask, NullLogger<HgssNavigatorEvent>.Instance);

            await HgssTogepiEggEvent.EnsureStartPositionAsync(bot, Table, Start,
                async () => $"the navigator in {await HgssPrimoEggEvent.NavigateAsync(bot, navigator, 157, 6, 9, CancellationToken.None)}",
                NullLogger.Instance, CancellationToken.None);

            Assert.Equal(["H.Up.3", SaveTouch, SaveA, SaveA, SaveB], game.Presses);
            Assert.Empty(bot.Macros);
            Assert.Equal(1, game.Flushes);
        }

        // Species from the first two bytes, the IV word (bit 30 the egg flag) from the next four, the PID from the four after.
        private sealed class EggParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new() { Species = BitConverter.ToUInt16(raw, 0), IVs = BitConverter.ToUInt32(raw, 2), PID = BitConverter.ToUInt32(raw, 6) };
        }

        private static byte[] Member(ushort species, bool egg = false, uint pid = 0)
            => [.. BitConverter.GetBytes(species), .. BitConverter.GetBytes(egg ? 1u << 30 : 0u), .. BitConverter.GetBytes(pid)];

        private static readonly byte[][] FiveWithoutAnEgg = [Member(25), Member(152), Member(155), Member(158), Member(161)];

        private static readonly byte[][] FiveAndTheEgg = [.. FiveWithoutAnEgg, Member(175, egg: true, pid: 0xCAFE0175)];

        private static GameProfile EggProfile() => new(GameFlavor.HGSS, new GameCapabilities(false, false, false, false, true, false, false, false), [0], (_, _) => Table,
            new EggParser(), battleParser: null);

        private static string ReceiveMacro => MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, "ReceiveTogepiEgg");

        private static EggHuntConfig Config(int eggWaitTimeoutMs = 60000)
        {
            EggHuntConfig config = EggHuntConfig.Load(EggHuntConfig.DefaultPath);
            config.EggWaitTimeoutMs = eggWaitTimeoutMs;
            return config;
        }

        [Fact]
        public async Task Receive_EggAndFreeField_SendsTheMacroOnceAndReturnsTheEggPid()
        {
            List<string> presses = [];
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask, EggProfile())
            {
                State = new FreeField(() => { }),
                PartyBlocks = FiveWithoutAnEgg,
                Pressed = m => { presses.Add(m); bot.PartyBlocks = FiveAndTheEgg; },
            };

            uint pid = await HgssTogepiEggEvent.ReceiveEggAsync(bot, new PokemonStateReader(), Config(), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(0xCAFE0175u, pid);
            Assert.Equal([ReceiveMacro], presses);
            Assert.Empty(bot.Macros);
        }

        [Fact]
        public async Task Receive_PartyUnreadableThenEgg_WaitsForTheEgg()
        {
            List<string> presses = [];
            int readsAfterTheMacro = 0;
            FakeBot bot = null!;
            bot = new FakeBot(Task.CompletedTask, EggProfile())
            {
                State = new FreeField(() =>
                {
                    if (presses.Count == 1 && ++readsAfterTheMacro == 3)
                    {
                        bot.PartyReadError = null;
                        bot.PartyBlocks = FiveAndTheEgg;
                    }
                }),
                PartyBlocks = FiveWithoutAnEgg,
                Pressed = m => { presses.Add(m); bot.PartyReadError = new PartyReadUnavailableException("No party passed validation."); },
            };

            uint pid = await HgssTogepiEggEvent.ReceiveEggAsync(bot, new PokemonStateReader(), Config(), NullLogger.Instance, CancellationToken.None);

            Assert.Equal(0xCAFE0175u, pid);
            Assert.Equal([ReceiveMacro], presses);
            Assert.Equal(4, bot.PartyReads);
        }

        [Fact]
        public async Task Receive_NoEggByTheDeadline_StopsNamingWhatItSaw()
        {
            List<string> presses = [];
            FakeBot bot = new(Task.CompletedTask, EggProfile())
            {
                State = new FreeField(() => { }),
                PartyBlocks = [Member(25), Member(175, egg: true, pid: 0x0BAD0175)],
                Pressed = presses.Add,
            };

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                HgssTogepiEggEvent.ReceiveEggAsync(bot, new PokemonStateReader(), Config(eggWaitTimeoutMs: 200), NullLogger.Instance, CancellationToken.None));

            Assert.StartsWith($"No new species 175 egg with a free field 200ms after the 'ReceiveTogepiEgg' macro ended: the screen stayed {FieldFree}, " +
                "and the party held 2 before the macro and holds species 25, 175 after it.", ex.Message);
            Assert.Equal([ReceiveMacro], presses);
            Assert.DoesNotContain(MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, "SoftReset"), presses);
        }
    }
}
