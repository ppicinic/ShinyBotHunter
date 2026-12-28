using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Tests
{
    // The tree and the tiles are Route 35's in docs/research/phone-stones.md, "The Cut tree, read from memory".
    public class HgssFieldMoveTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly (int X, int Y) Tree = (380, 265);

        private const uint FieldSystem = 0x02300000;
        private const uint SaveData = 0x02310000;
        private const uint ObjectManager = 0x02320000;
        private const uint ObjectArray = 0x02330000;
        private const int ObjectCapacity = 64;

        private static FakeMemoryClient MapMemory()
        {
            FakeMemoryClient memory = new();
            memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
            memory.Place((uint)(FieldSystem + Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
            memory.Place((uint)(FieldSystem + Table.MapObjectManagerOffset), BitConverter.GetBytes(ObjectManager));
            memory.Place((uint)(ObjectManager + Table.MapObjectCapacityOffset), BitConverter.GetBytes(ObjectCapacity));
            memory.Place((uint)(ObjectManager + Table.MapObjectArrayOffset), BitConverter.GetBytes(ObjectArray));
            return memory;
        }

        private static void PlaceObject(FakeMemoryClient memory, int entry, bool active, int script, int x, int y)
        {
            uint at = (uint)(ObjectArray + entry * Table.MapObjectSize);
            memory.Place((uint)(at + Table.MapObjectFlagsOffset), BitConverter.GetBytes(active ? 1u : 0u));
            memory.Place((uint)(at + Table.MapObjectScriptOffset), BitConverter.GetBytes(script));
            memory.Place((uint)(at + Table.MapObjectXOffset), BitConverter.GetBytes(x));
            memory.Place((uint)(at + Table.MapObjectYOffset), BitConverter.GetBytes(y));
        }

        private static HgssSession SessionOver(FakeMemoryClient memory)
            => new(new FakeBot(Task.CompletedTask) { ChainBlocks = blocks => memory.ReadChainBlocksAsync(blocks).Result });

        [Theory]
        [InlineData(3, true, 10000, 380, 265, true)]
        [InlineData(63, true, 10000, 380, 265, true)]
        [InlineData(3, false, 10000, 380, 265, false)]
        [InlineData(3, true, 1, 380, 265, false)]
        [InlineData(3, true, 10000, 380, 264, false)]
        [InlineData(3, true, 10000, 381, 265, false)]
        public async Task CutTreeStands_OnlyForAnActiveObjectWithTheCutScriptOnTheTile(int entry, bool active, int script, int x, int y, bool stands)
        {
            FakeMemoryClient memory = MapMemory();
            PlaceObject(memory, entry, active, script, x, y);

            Assert.Equal(stands, await SessionOver(memory).CutTreeStandsAsync(Tree.X, Tree.Y, CancellationToken.None));
        }

        [Fact]
        public async Task CutTreeStands_RequestStaysInsideApiHawksLimits()
        {
            FakeMemoryClient memory = MapMemory();

            await SessionOver(memory).CutTreeStandsAsync(Tree.X, Tree.Y, CancellationToken.None);

            Assert.All(memory.ChainReads, r => Assert.InRange(r.Blocks.Count, 1, 16));
            Assert.All(memory.ChainReads.SelectMany(r => r.Blocks), b => Assert.InRange(b.Length, 1, 0x1000));
            Assert.Equal(ObjectCapacity * Table.MapObjectSize, memory.ChainReads[^1].Blocks.Sum(b => b.Length));
        }

        [Theory]
        [InlineData(0x02, true)]
        [InlineData(0x0F, true)]
        [InlineData(0x00, false)]
        [InlineData(0x0D, false)]
        public async Task HasHiveBadge_ReadsBitOne(byte badges, bool has)
        {
            FakeMemoryClient memory = MapMemory();
            memory.Place((uint)(SaveData + Table.JohtoBadgesOffset), [badges]);

            Assert.Equal(has, await SessionOver(memory).HasHiveBadgeAsync(CancellationToken.None));
        }

        [Fact]
        public async Task UnreadableChain_ThrowsNamingTheStatus()
        {
            HgssSession session = SessionOver(new FakeMemoryClient());

            var badge = await Assert.ThrowsAsync<InvalidOperationException>(() => session.HasHiveBadgeAsync(CancellationToken.None));
            var tree = await Assert.ThrowsAsync<InvalidOperationException>(() => session.CutTreeStandsAsync(Tree.X, Tree.Y, CancellationToken.None));

            Assert.Equal("The Johto badges did not read: NullPointer at hop 0.", badge.Message);
            Assert.Equal("The map objects' capacity did not read: NullPointer at hop 0.", tree.Message);
        }

        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(50);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        private const string Down = "H.Down.4";
        private const string HeldA = "H.A.4";
        private const string Yes = "W.5;T.A;W.20";
        private const string A = "T.A;W.20";
        private const string B = "T.B;W.20";

        private sealed record Frame(GameSnapshot Snapshot)
        {
            public Direction Facing { get; init; } = Direction.Down;
            public bool TreeStands { get; init; } = true;
        }

        private static GameSnapshot Script(uint? native, int? printer = null, uint? cursor = null, int id = 10000)
            => new(GameScreen.FieldTask, null, id, null, Table.RunScriptsTask, native, TextPrinter: printer, TextCursor: cursor);

        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot Drawing = Script(Table.PrintingNative, 0);
        private static readonly GameSnapshot AtTheArrow = Script(Table.PrintingNative, 2, 0x02350000);

        // The cut as read on Route 32 (docs/research/pathfinder-maps-flags-hms.md), a stage for each press.
        private static readonly Frame[] Field = [new(Free)];
        private static readonly Frame[] FacingUp = [new(Free) { Facing = Direction.Up }];
        private static readonly Frame[] AfterA = [new(Drawing), new(Script(Table.MenuChoiceNative))];
        private static readonly Frame[] AfterYes = [new(Drawing), new(AtTheArrow)];
        private static readonly Frame[] AfterB =
            [new(Script(0x0204378D)), new(Script(0x020408D9)) { TreeStands = false }, new(Free) { TreeStands = false }];

        private sealed class Game : IGameStateReader
        {
            private readonly FakeMemoryClient memory = MapMemory();
            private readonly FakeBot bot;
            private readonly Frame[][] stages;
            private int stage;
            private Queue<Frame> queue;

            public Game(params Frame[][] stages)
            {
                this.stages = stages;
                queue = new(stages[0]);
                bot = new FakeBot(Task.CompletedTask)
                {
                    State = this,
                    Overworld = new HgssOverworldReader(memory, Table),
                    Pressed = Press,
                    ChainBlocks = blocks => memory.ReadChainBlocksAsync(blocks).Result,
                };
                Apply(queue.Peek());
            }

            public (int X, int Y) Player { get; init; } = (380, 264);
            public List<string> Macros { get; } = new();

            public Task<(bool Gone, string? Stop)> CutAsync(TimeSpan confirm, TimeSpan stale)
            {
                memory.Place(Table.TrainerX, BitConverter.GetBytes((uint)Player.X << 16));
                memory.Place(Table.TrainerY, BitConverter.GetBytes((uint)Player.Y << 16));
                return HgssFieldMove.CutAsync(bot, new HgssSession(bot), Tree, Direction.Down, confirm, stale, NullLogger.Instance, CancellationToken.None);
            }

            public Task<GameSnapshot> ReadAsync(CancellationToken ct)
            {
                Frame frame = queue.Count > 1 ? queue.Dequeue() : queue.Peek();
                Apply(frame);
                return Task.FromResult(frame.Snapshot);
            }

            private void Press(string macro)
            {
                Macros.Add(macro);
                if (stage < stages.Length - 1)
                {
                    queue = new(stages[++stage]);
                    Apply(queue.Peek());
                }
            }

            private void Apply(Frame frame)
            {
                memory.Place((uint)(FieldSystem + Table.FacingOffset), [(byte)frame.Facing]);
                PlaceObject(memory, 3, frame.TreeStands, 10000, Tree.X, Tree.Y);
            }
        }

        [Fact]
        public async Task Cut_FacingTheTree_AYesB_ThenTheTreeIsGone()
        {
            Game game = new(Field, AfterA, AfterYes, AfterB);

            Assert.Equal((true, null), await game.CutAsync(Long, Long));
            Assert.Equal([HeldA, Yes, B], game.Macros);
        }

        [Fact]
        public async Task Cut_FacingAway_TurnsBeforeTheA()
        {
            Game game = new(FacingUp, Field, AfterA, AfterYes, AfterB);

            Assert.Equal((true, null), await game.CutAsync(Long, Long));
            Assert.Equal([Down, HeldA, Yes, B], game.Macros);
        }

        [Fact]
        public async Task Cut_NoObjectOnTheTile_PressesNothing()
        {
            Frame[] noTree = [new(Free) { Facing = Direction.Up, TreeStands = false }];
            Game game = new(noTree);

            Assert.Equal((true, null), await game.CutAsync(Long, Long));
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task Cut_NotBesideTheTree_StopsNamingBothTiles()
        {
            Game game = new(FacingUp) { Player = (380, 263) };

            Assert.Equal((false, "Cut: the tree at (380, 265) is not one step down of the player at (380, 263)."), await game.CutAsync(Long, Long));
            Assert.Empty(game.Macros);
        }

        [Fact]
        public async Task Cut_DroppedTurn_SentAgainWhileTheOldFacingStays()
        {
            Game game = new(FacingUp, FacingUp, Field, AfterA, AfterYes, AfterB);

            Assert.Equal((true, null), await game.CutAsync(Short, Long));
            Assert.Equal([Down, Down, HeldA, Yes, B], game.Macros);
        }

        [Fact]
        public async Task Cut_ThreeDroppedTurns_StopNamesTheFacingAndNoA()
        {
            Game game = new(FacingUp);

            Assert.Equal((false, "Cut: the turn to face down at the tree at (380, 265) was not taken after 3 press(es); facing up."), await game.CutAsync(Short, Long));
            Assert.Equal([Down, Down, Down], game.Macros);
        }

        [Fact]
        public async Task Cut_DroppedFirstA_SentAgainWhileTheFieldIsFree()
        {
            Game game = new(Field, Field, AfterA, AfterYes, AfterB);

            Assert.Equal((true, null), await game.CutAsync(Short, Long));
            Assert.Equal([HeldA, HeldA, Yes, B], game.Macros);
        }

        [Fact]
        public async Task Cut_FirstANotProvenDropped_IsNotSentAgain()
        {
            GameSnapshot transitioning = new(GameScreen.Transitioning, null, null, null, null);
            Game game = new(Field, [new(transitioning)]);

            Assert.Equal((false, null), await game.CutAsync(Short, Long));
            Assert.Equal([HeldA], game.Macros);
        }

        [Fact]
        public async Task Cut_EncounterOnTheTurn_IsNoStopAfterOneA()
        {
            GameSnapshot encounter = new(GameScreen.FieldTask, null, null, null, 0x020551B9);
            Game game = new(FacingUp, Field, [new(encounter)]);

            Assert.Equal((false, null), await game.CutAsync(Long, Long));
            Assert.Equal([Down, HeldA], game.Macros);
        }

        [Fact]
        public async Task Cut_ThreeDroppedAs_StopNamesWhatWasRead()
        {
            Game game = new(Field);

            Assert.Equal((false, $"Waited for the Cut script to start; the game state stayed {Free}"), await game.CutAsync(Short, Long));
            Assert.Equal([HeldA, HeldA, HeldA], game.Macros);
        }

        [Fact]
        public async Task Cut_AnotherScript_StopsWithItsIdAfterOneA()
        {
            Game game = new(Field, [new(Script(Table.PrintingNative, 2, 0x02350000, id: 1))]);

            Assert.Equal((false, "Cut: the A at the tree at (380, 265) started script 1, not 10000."), await game.CutAsync(Long, Long));
            Assert.Equal([HeldA], game.Macros);
        }

        [Fact]
        public async Task Cut_TreeStillStandsAfterTheScript_StopsAsRefused()
        {
            Game game = new(Field, [new(Drawing), new(Script(Table.WaitButtonNative))], Field);

            Assert.Equal((false, "Cut was refused: its script ended and the tree at (380, 265) still stands."), await game.CutAsync(Long, Long));
            Assert.Equal([HeldA, A], game.Macros);
        }

        [Fact]
        public async Task Cut_ScriptStuck_StaleStopNamesTheSnapshot()
        {
            Game game = new(Field, [new(Drawing)]);

            Assert.Equal((false, $"Waited for the Cut script; the game state stayed {Drawing}"), await game.CutAsync(Long, Short));
            Assert.Equal([HeldA], game.Macros);
        }
    }
}
