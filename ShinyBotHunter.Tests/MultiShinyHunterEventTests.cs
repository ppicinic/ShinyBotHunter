using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class MultiShinyHunterEventTests
    {
        private const string HG = "Pokemon HeartGold";
        private const string SS = "Pokemon SoulSilver";
        private static readonly TimeSpan HangGuard = TimeSpan.FromSeconds(5);

        private static Task<List<StarterPokemonData>> Run(int emulators, FakeStarterHunts fake, CancellationToken token)
        {
            MultiShinyHunterEvent hunter = new(emulators, TimeSpan.Zero, fake.Load, fake.Save, name => name, fake.CreateSave, fake.Hunt, new RecordingLogger<MultiShinyHunterEvent>());
            return hunter.ExecuteWithResultAsync(new GameState { Profile = FakeBot.DefaultProfile() }, token);
        }

        [Fact]
        public async Task StageTwo_StartsReadyIdsAtFirstPositions_ThenNewIds()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = true, [2] = false, [3] = false },
            });
            using CancellationTokenSource stop = new();

            var run = Run(3, fake, stop.Token);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 3).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 4).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Equal([(SS, 2, 0), (SS, 3, 1), (SS, 4, 2)], fake.Hunts.Order());
            Assert.Equal([(SS, 4, 2)], fake.Creates);
            Assert.Contains(fake.Saves, s => s.GameIds.TryGetValue(4, out bool found) && !found);
        }

        [Fact]
        public async Task StageTwo_FindFreesItsPositionForTheNextReadyId()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [new() { PokemonData = new() { Species = 152 }, Game = SS, GameId = "0" }],
                GameIds = new() { [1] = false, [2] = false },
            });
            using CancellationTokenSource stop = new();

            var run = Run(1, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(new PokemonData { Species = 158 });
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Equal([(SS, 1, 0), (SS, 2, 0)], fake.Hunts);
            Assert.Empty(fake.Creates);
            Assert.Contains(fake.Saves, s => s.GameIds[1] && s.Found.Select(f => f.Species).SequenceEqual([152, 158]));
        }

        [Fact]
        public async Task StageTwo_FindWithNoReadyId_CreatesANewIdAtItsPosition()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [new() { PokemonData = new() { Species = 152 }, Game = SS, GameId = "0" }],
                GameIds = new() { [1] = false },
            });
            using CancellationTokenSource stop = new();

            var run = Run(1, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(new PokemonData { Species = 158 });
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Equal([("hunt", SS, 1, 0), ("create", SS, 2, 0), ("hunt", SS, 2, 0)], fake.Calls);
            Assert.Contains(fake.Saves, s => s.GameIds.Count == 2 && s.GameIds[1] && !s.GameIds[2]);
        }

        [Fact]
        public async Task StageTwo_ThirdSpecies_FinishesAndStopsTheOthers()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData =
                [
                    new() { PokemonData = new() { Species = 152 }, Game = SS, GameId = "0" },
                    new() { PokemonData = new() { Species = 155 }, Game = SS, GameId = "0" },
                ],
                GameIds = new() { [1] = false, [2] = false },
            });

            var run = Run(2, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(new PokemonData { Species = 158 });
            var found = await run.WaitAsync(HangGuard);

            Assert.Equal([152, 155, 158], found.Select(f => (int)f.PokemonData.Species));
            Assert.Equal(ShinyStarterStates.Finished, fake.Saves[^1].State);
            Assert.True(fake.For(SS, 2).Result.Task.IsCanceled);
            Assert.Equal([(SS, 1, 0), (SS, 2, 1)], fake.Hunts.Order());
        }

        [Fact]
        public async Task StageOne_Find_RecordsItAndMovesToHuntRestOfShinies()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            using CancellationTokenSource stop = new();

            var run = Run(2, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 2).Result.SetResult(new PokemonData { Species = 155 });
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Saves, s => s.State == ShinyStarterStates.HuntRestOfShinies && s.Found.SequenceEqual([(HG, "2", 155)]));
            Assert.True(fake.For(HG, 1).Result.Task.IsCanceled);
            Assert.Contains((SS, 1, 0), fake.Creates);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task CancelInStageOne_ReturnsOnlyAfterEveryPlacementEnded(bool firstReturnsNull)
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            fake.For(HG, 1).OnCancel = firstReturnsNull ? OnCancel.ReturnNull : OnCancel.Throw;
            fake.For(HG, 2).OnCancel = OnCancel.Hold;
            using CancellationTokenSource stop = new();

            var run = Run(2, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await fake.For(HG, 1).SawCancel.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).SawCancel.Task.WaitAsync(HangGuard);

            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(HG, 2).Result.SetResult(null);
            Assert.Empty(await run.WaitAsync(HangGuard));
        }

        [Fact]
        public async Task CancelInStageTwo_ReturnsOnlyAfterEveryPlacementEnded()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false },
            });
            fake.For(SS, 2).OnCancel = OnCancel.Hold;
            using CancellationTokenSource stop = new();

            var run = Run(2, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await fake.For(SS, 1).SawCancel.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).SawCancel.Task.WaitAsync(HangGuard);

            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(SS, 2).Result.SetResult(null);
            await run.WaitAsync(HangGuard);
        }

        private enum OnCancel { Throw, ReturnNull, Hold }

        private sealed class Placement
        {
            public OnCancel OnCancel { get; set; } = OnCancel.Throw;
            public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource SawCancel { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<PokemonData?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        private sealed record Saved(ShinyStarterStates State, List<(string Game, string GameId, int Species)> Found, Dictionary<int, bool> GameIds);

        private sealed class FakeStarterHunts(ShinyStarterGameState state)
        {
            // Guarded by sync: stage-two placements call in from pool threads; the properties hand out copies.
            private readonly Lock sync = new();
            private readonly Dictionary<(string Handle, int GameId), Placement> placements = [];
            private readonly List<(string Kind, string Handle, int GameId, int Position)> calls = [];
            private readonly List<Saved> saves = [];

            public List<(string Kind, string Handle, int GameId, int Position)> Calls
            {
                get { lock (sync) { return [.. calls]; } }
            }

            public List<(string Handle, int GameId, int Position)> Hunts => [.. Calls.Where(c => c.Kind == "hunt").Select(c => (c.Handle, c.GameId, c.Position))];

            public List<(string Handle, int GameId, int Position)> Creates => [.. Calls.Where(c => c.Kind == "create").Select(c => (c.Handle, c.GameId, c.Position))];

            public List<Saved> Saves
            {
                get { lock (sync) { return [.. saves]; } }
            }

            public Placement For(string handle, int gameId)
            {
                lock (sync)
                {
                    if (!placements.TryGetValue((handle, gameId), out Placement? placement))
                    {
                        placement = new Placement();
                        placements[(handle, gameId)] = placement;
                    }
                    return placement;
                }
            }

            public Task<ShinyStarterGameState> Load() => Task.FromResult(state);

            public Task Save(ShinyStarterGameState saved)
            {
                lock (sync)
                {
                    saves.Add(new Saved(saved.State, [.. saved.PokemonData.Select(p => (p.Game, p.GameId, (int)p.PokemonData.Species))], new Dictionary<int, bool>(saved.GameIds)));
                }
                return Task.CompletedTask;
            }

            public Task CreateSave(string handle, int gameId, int position)
            {
                lock (sync)
                {
                    calls.Add(("create", handle, gameId, position));
                }
                return Task.CompletedTask;
            }

            public Task<PokemonData?> Hunt(string handle, int gameId, int position, CancellationToken token)
            {
                lock (sync)
                {
                    calls.Add(("hunt", handle, gameId, position));
                }
                Placement placement = For(handle, gameId);
                token.Register(() =>
                {
                    if (placement.OnCancel == OnCancel.Throw)
                    {
                        placement.Result.TrySetCanceled(token);
                    }
                    else if (placement.OnCancel == OnCancel.ReturnNull)
                    {
                        placement.Result.TrySetResult(null);
                    }
                    placement.SawCancel.TrySetResult();
                });
                placement.Started.TrySetResult();
                return placement.Result.Task;
            }
        }
    }
}
