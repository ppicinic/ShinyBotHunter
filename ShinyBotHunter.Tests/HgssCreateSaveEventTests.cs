using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Macro;

namespace ShinyBotHunter.Tests
{
    // The new save over a scripted intro gate and save bytes; values from static-encounter-milestones.md reading 8
    // (the gate's skipAllowed 0 then 1; a saved new game is the free field, save counter 1, last good sector 1).
    public class HgssCreateSaveEventTests
    {
        private static readonly HgssPointerService Table = new();
        private static readonly TimeSpan Short = TimeSpan.FromMilliseconds(100);
        private static readonly TimeSpan Long = TimeSpan.FromSeconds(5);

        private const uint OverlayManager = 0x02300000;
        private const uint IntroData = 0x02310000;
        private const uint FieldSystem = 0x02320000;
        private const uint SaveData = 0x02330000;

        private static string CreateNewSave => MacroRegistry.Instance.GetMacro(GameFlavor.HGSS, "CreateNewSave");
        private static readonly GameSnapshot Free = new(GameScreen.FieldFree, null, null, null, null);
        private static readonly GameSnapshot StartMenuIdle = new(GameScreen.FieldTask, null, null, null, 0x0203BEF1, StartMenuState: 3);

        public HgssCreateSaveEventTests()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        private sealed class Game : IGameStateReader
        {
            private readonly Queue<byte> skipAllowed;
            private readonly Func<int, GameSnapshot> afterMacro;
            private readonly uint counter;
            private readonly ushort sector;
            private int gateTrueReads;
            private int stateReads;

            public Game(byte[] skipAllowed, Func<int, GameSnapshot> afterMacro, uint counter, ushort sector, Task? launch = null)
            {
                this.skipAllowed = new(skipAllowed);
                this.afterMacro = afterMacro;
                this.counter = counter;
                this.sector = sector;
                Memory.Place(Table.MainOverlayManager, BitConverter.GetBytes(OverlayManager));
                Memory.Place((uint)(OverlayManager + Table.OverlayExecOffset), BitConverter.GetBytes(Table.IntroMovieMain));
                Memory.Place((uint)(OverlayManager + Table.AppDataOffset), BitConverter.GetBytes(IntroData));
                Bot = new FakeBot(launch ?? Task.CompletedTask)
                {
                    State = this,
                    ChainBlocks = Read,
                    Pressed = Press,
                    Flushed = () =>
                    {
                        Events.Add(Bot!.Disposed ? "flush after dispose" : "flush");
                        return Task.CompletedTask;
                    },
                };
            }

            public FakeMemoryClient Memory { get; } = new();
            public FakeBot Bot { get; }
            public List<string> Events { get; } = new();
            public List<string> Presses { get; } = new();

            public Task<GameSnapshot> ReadAsync(CancellationToken ct) => Task.FromResult(afterMacro(stateReads++));

            private ChainBlockResult[] Read(IReadOnlyList<ChainBlockRequest> blocks)
            {
                if (blocks[0].Anchor == Table.MainOverlayManager)
                {
                    byte skip = skipAllowed.Count > 1 ? skipAllowed.Dequeue() : skipAllowed.Peek();
                    Memory.Place((uint)(IntroData + Table.IntroSkipAllowedOffset), [skip]);
                    gateTrueReads += skip;
                }
                return Memory.ReadChainBlocksAsync(blocks).Result;
            }

            private void Press(string macro)
            {
                Presses.Add(macro);
                Events.Add(gateTrueReads > 0 ? "press after the gate" : "press before the gate");
                Memory.Place(Table.Anchor, BitConverter.GetBytes(FieldSystem));
                Memory.Place((uint)(FieldSystem + Table.SaveDataOffset), BitConverter.GetBytes(SaveData));
                Memory.Place((uint)(SaveData + Table.SaveCounterOffset), BitConverter.GetBytes(counter));
                Memory.Place((uint)(SaveData + Table.LastGoodSectorOffset), BitConverter.GetBytes(sector));
            }
        }

        [Fact]
        public async Task Run_GateThenWholeMacroOnce_SavedFlushedThenDisposed()
        {
            Game game = new([0, 0, 1], _ => Free, counter: 1, sector: 1);

            await HgssCreateSaveEvent.RunAsync(game.Bot, Long, Long, Long, CancellationToken.None);

            Assert.Equal([CreateNewSave], game.Presses);
            Assert.Equal(["press after the gate", "flush"], game.Events);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task Run_IntroNeverTakesKeys_ThrowsNothingPressedNotFlushedDisposed()
        {
            Game game = new([0], _ => Free, counter: 1, sector: 1);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssCreateSaveEvent.RunAsync(game.Bot, Short, Long, Long, CancellationToken.None));

            Assert.Contains("the intro did not start taking keys within 0.1 s", ex.Message);
            Assert.Empty(game.Presses);
            Assert.Empty(game.Events);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task Run_FieldFreeButNoSave_ThrowsNamingCounterNotFlushedDisposed()
        {
            Game game = new([1], _ => Free, counter: 0, sector: 0);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssCreateSaveEvent.RunAsync(game.Bot, Long, Short, Long, CancellationToken.None));

            Assert.Contains("save counter 0", ex.Message);
            Assert.Contains("the reads stayed the same for 0.1 s", ex.Message);
            Assert.Contains("Not reported as saved; the SaveRAM written when the emulator closes is not a confirmed save.", ex.Message);
            Assert.Equal([CreateNewSave], game.Presses);
            Assert.Equal(["press after the gate"], game.Events);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task Run_WriteNotEnded_ThrowsNamingSectorNotFlushedDisposed()
        {
            Game game = new([1], _ => StartMenuIdle, counter: 1, sector: 0);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssCreateSaveEvent.RunAsync(game.Bot, Long, Short, Long, CancellationToken.None));

            Assert.Contains("save counter 1, last good sector 0", ex.Message);
            Assert.Contains("FieldTask", ex.Message);
            Assert.Equal(["press after the gate"], game.Events);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task Run_StateKeepsChanging_StopsAtTheDeadlineNotFlushedDisposed()
        {
            Game game = new([1], read => StartMenuIdle with { StartMenuState = read }, counter: 1, sector: 0);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssCreateSaveEvent.RunAsync(game.Bot, Long, Long, Short, CancellationToken.None));

            Assert.Contains("it did not hold within the 0.1 s deadline", ex.Message);
            Assert.Equal([CreateNewSave], game.Presses);
            Assert.Equal(["press after the gate"], game.Events);
            Assert.True(game.Bot.Disposed);
        }

        [Fact]
        public async Task Run_LaunchThrows_DisposedNotFlushed()
        {
            Game game = new([1], _ => Free, counter: 1, sector: 1, launch: Task.FromException(new InvalidOperationException("no window")));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => HgssCreateSaveEvent.RunAsync(game.Bot, Long, Long, Long, CancellationToken.None));

            Assert.Equal("no window", ex.Message);
            Assert.Empty(game.Presses);
            Assert.Empty(game.Events);
            Assert.True(game.Bot.Disposed);
        }
    }
}
