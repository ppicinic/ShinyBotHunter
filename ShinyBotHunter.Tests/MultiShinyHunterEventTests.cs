using Microsoft.Extensions.Logging;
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

        private static Task<List<StarterPokemonData>> Run(int emulators, FakeStarterHunts fake, CancellationToken token) => Run(Hunter(emulators, fake), fake, token);

        private static MultiShinyHunterEvent Hunter(int emulators, FakeStarterHunts fake) =>
            new(emulators, TimeSpan.Zero, fake.Load, fake.Save, name => name, fake.CreateSave, fake.Hunt, fake.Alert, fake.NotifyStop, fake.Log);

        private static Task<List<StarterPokemonData>> Run(MultiShinyHunterEvent hunter, FakeStarterHunts fake, CancellationToken token) =>
            hunter.ExecuteWithResultAsync(fake.Shown, token);

        private static Task Resume(MultiShinyHunterEvent hunter)
        {
            GameState resume = new() { Profile = FakeBot.DefaultProfile() };
            resume.State.Push(EventState.Resume);
            return hunter.ExecuteWithResultAsync(resume, CancellationToken.None);
        }

        private static readonly PokemonData Cyndaquil = new() { Species = 155, Name = "Cyndaquil", PID = 0x1234ABCD };
        private static readonly PokemonData Totodile = new() { Species = 158, Name = "Totodile", PID = 0x5678EF01 };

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

        [Fact]
        public async Task StageTwo_PlacementFault_LoggedWithException_CopyRetired_NotRefilled()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false },
            });
            using CancellationTokenSource stop = new();
            HttpRequestException error = new("The emulator closed the connection.");

            var run = Run(2, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetException(error);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            Assert.False(fake.For(SS, 2).SawCancel.Task.IsCompleted);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Log.Entries, e => e.Level == LogLevel.Error && e.Exception == error && e.Message.Contains(SS + "1"));
            Assert.Equal([(SS, 1, 0), (SS, 2, 1)], fake.Hunts.Order());
            Assert.Equal([(SS, 2, 1)], fake.Creates);
        }

        [Fact]
        public async Task StageTwo_EveryPlacementFaulted_StopsWithError()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
            });

            var run = Run(1, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetException(new IOException("The SaveRAM is in use."));
            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(HangGuard));

            Assert.StartsWith("Every SoulSilver emulator stopped with an error", thrown.Message);
            Assert.Equal([("create", SS, 1, 0), ("hunt", SS, 1, 0)], fake.Calls);
            Assert.True(fake.Saves[^1].GameIds[1]);
        }

        [Fact]
        public async Task StageOne_LoserFault_Logged_OthersKeepHunting()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            using CancellationTokenSource stop = new();
            IOException error = new("The SaveRAM is in use.");

            var run = Run(2, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetException(error);
            await Assert.ThrowsAsync<TimeoutException>(() => fake.For(HG, 2).SawCancel.Task.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(HG, 2).Result.SetResult(new PokemonData { Species = 155 });
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Log.Entries, e => e.Level == LogLevel.Error && e.Exception == error && e.Message.Contains(HG + "1"));
            Assert.Contains(fake.Saves, s => s.State == ShinyStarterStates.HuntRestOfShinies && s.Found.SequenceEqual([(HG, "2", 155)]));
        }

        [Fact]
        public async Task StageOne_LoserFaultAfterFind_LoggedNotFatal()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            fake.For(HG, 1).OnCancel = OnCancel.Hold;
            using CancellationTokenSource stop = new();
            HttpRequestException error = new("The emulator closed the connection.");

            var run = Run(2, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 2).Result.SetResult(new PokemonData { Species = 155 });
            await fake.For(HG, 1).SawCancel.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetException(error);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Log.Entries, e => e.Level == LogLevel.Error && e.Exception == error && e.Message.Contains(HG + "1"));
            Assert.Contains(fake.Saves, s => s.State == ShinyStarterStates.HuntRestOfShinies && s.Found.SequenceEqual([(HG, "2", 155)]));
        }

        [Fact]
        public async Task StageOne_LeftOpen_OthersAwaited_ThenStopsWithIt()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            fake.For(HG, 2).OnCancel = OnCancel.Hold;
            StarterLeftOpenException error = new("Pokemon HeartGold1: SelectStarterFull did not end on the starter screen.", null);

            var run = Run(2, fake, CancellationToken.None);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetException(error);
            await fake.For(HG, 2).SawCancel.Task.WaitAsync(HangGuard);

            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(HG, 2).Result.SetResult(null);
            var thrown = await Assert.ThrowsAsync<StarterLeftOpenException>(() => run.WaitAsync(HangGuard));
            Assert.Same(error, thrown);
            Assert.DoesNotContain(fake.Calls, c => c.Handle == SS);
        }

        [Fact]
        public async Task StageOne_EveryPlacementFaulted_StopsWithError()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });

            var run = Run(2, fake, CancellationToken.None);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetException(new IOException("The SaveRAM is in use."));
            fake.For(HG, 2).Result.SetException(new InvalidOperationException("Pokemon HeartGold2: the intro did not take keys."));
            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(HangGuard));

            Assert.StartsWith("Every HeartGold emulator stopped with an error", thrown.Message);
            Assert.DoesNotContain(fake.Calls, c => c.Handle == SS);
            Assert.Empty(fake.Saves);
        }

        [Fact]
        public async Task StageOne_SecondFindAtOnce_BothRecorded()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            fake.For(HG, 1).OnCancel = OnCancel.Hold;
            using CancellationTokenSource stop = new();

            var run = Run(2, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 2).Result.SetResult(new PokemonData { Species = 155 });
            await fake.For(HG, 1).SawCancel.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetResult(new PokemonData { Species = 152 });
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Saves, s => s.State == ShinyStarterStates.HuntRestOfShinies && s.Found.SequenceEqual([(HG, "2", 155), (HG, "1", 152)]));
        }

        [Fact]
        public async Task StageTwo_FindAfterCancel_RecordedNoNewPlacement()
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
            await fake.For(SS, 2).SawCancel.Task.WaitAsync(HangGuard);
            fake.For(SS, 2).Result.SetResult(new PokemonData { Species = 158 });
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Saves, s => s.GameIds[2] && s.Found.SequenceEqual([(SS, "2", 158)]));
            Assert.Equal([(SS, 1, 0), (SS, 2, 1)], fake.Hunts.Order());
            Assert.Empty(fake.Creates);
        }

        [Fact]
        public async Task StageTwo_SaveThrows_WaitsForEveryPlacementThenThrows()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false },
            });
            fake.For(SS, 2).OnCancel = OnCancel.Hold;
            IOException fails = new("The database did not answer.");
            fake.SaveFails = fails;

            var run = Run(2, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(new PokemonData { Species = 152 });
            await fake.For(SS, 2).SawCancel.Task.WaitAsync(HangGuard);

            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(SS, 2).Result.SetResult(null);
            var thrown = await Assert.ThrowsAsync<IOException>(() => run.WaitAsync(HangGuard));
            Assert.Same(fails, thrown);
        }

        [Fact]
        public async Task StageOne_SavedFind_RecordedThenAlerted()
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
            PokemonData saved = new() { Species = 155 };
            fake.For(HG, 2).Result.SetResult(saved);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            var alert = Assert.Single(fake.Alerts);
            Assert.Same(saved, alert.Pokemon);
            Assert.Equal("found and saved on " + HG + "2", alert.Verb);
            Assert.Equal(0, alert.SavesBefore);
            Assert.Equal(ShinyStarterStates.HuntRestOfShinies, fake.Saves[0].State);
            Assert.Equal([(HG, "2", 155)], fake.Saves[0].Found);
        }

        [Fact]
        public async Task StageTwo_SavedFind_RecordedThenAlerted()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false },
            });
            using CancellationTokenSource stop = new();

            var run = Run(1, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            PokemonData saved = new() { Species = 158 };
            fake.For(SS, 1).Result.SetResult(saved);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            var alert = Assert.Single(fake.Alerts);
            Assert.Same(saved, alert.Pokemon);
            Assert.Equal("found and saved on " + SS + "1", alert.Verb);
            Assert.Equal(0, alert.SavesBefore);
            Assert.True(fake.Saves[0].GameIds[1]);
            Assert.Equal([(SS, "1", 158)], fake.Saves[0].Found);
        }

        [Fact]
        public async Task SavedFind_ProgressSaveThrows_AlertStillSent()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false },
            });
            IOException fails = new("The database did not answer.");
            fake.SaveFails = fails;

            var run = Run(1, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(new PokemonData { Species = 158 });
            var thrown = await Assert.ThrowsAsync<IOException>(() => run.WaitAsync(HangGuard));

            Assert.Same(fails, thrown);
            Assert.Equal(["found and saved on " + SS + "1"], fake.Alerts.Select(a => a.Verb));
            Assert.Empty(fake.Saves);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task StageTwo_FaultAfterCancel_RetiresOnlyALeftOpenCopy(bool leftOpen)
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false },
            });
            fake.For(SS, 1).OnCancel = OnCancel.Hold;
            using CancellationTokenSource stop = new();
            Exception error = leftOpen ? new StarterLeftOpenException("Pokemon SoulSilver1: TakeStarter did not end with Totodile taken.", null)
                : new HttpRequestException("The emulator closed the connection.");

            var run = Run(2, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await fake.For(SS, 1).SawCancel.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetException(error);
            await run.WaitAsync(HangGuard);

            Assert.Equal(leftOpen, fake.Saves.Any(s => s.GameIds[1]));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task LeftOpen_StopSentenceNamesAnyShiny_AlertOnlyForAShiny(bool shiny)
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false, [3] = false },
            });
            using CancellationTokenSource stop = new();
            PokemonData? totodile = shiny ? new PokemonData { Species = 158, Name = "Totodile", PID = 0x1234ABCD } : null;
            StarterLeftOpenException error = new("Pokemon SoulSilver1: SelectStarterFull did not end on the starter screen.", totodile);

            var run = Run(2, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetException(error);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            string sentence = Assert.Single(fake.Stops);
            Assert.Contains(error.Message, sentence);
            Assert.Equal(shiny, sentence.Contains("Totodile (PID 1234ABCD)"));
            Assert.Equal(shiny ? [(158, "found on " + SS + "1, not saved: its window is left open")] : [], fake.Alerts.Select(a => (a.Species, a.Verb)));
            Assert.All(fake.Saves, s => Assert.Empty(s.Found));
            Assert.Equal([(SS, 1, 0), (SS, 2, 1)], fake.Hunts.Order());
        }

        [Fact]
        public async Task StageOne_ParkedFind_StopsOthers_AlertsAndWaits_NothingRecorded()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            fake.For(HG, 1).Stop = "The save did not complete.";
            using CancellationTokenSource stop = new();

            var run = Run(2, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetResult(Cyndaquil);
            await fake.For(HG, 2).SawCancel.Task.WaitAsync(HangGuard);

            Assert.Equal([(155, "found on " + HG + "1, not saved: waiting for Resume")], fake.Alerts.Select(a => (a.Species, a.Verb)));
            string sentence = Assert.Single(fake.Stops);
            Assert.Contains("The save did not complete.", sentence);
            Assert.Contains("press Resume", sentence);
            Assert.All(fake.Saves, s => Assert.Empty(s.Found));
            Assert.Equal(EventState.Waiting, fake.Shown.State.Peek());
            Assert.Equal(1, fake.Refreshes);
            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            Assert.DoesNotContain(fake.Calls, c => c.Handle == SS);
            stop.Cancel();
            await run.WaitAsync(HangGuard);
        }

        [Fact]
        public async Task StageOne_ResumeSaves_RecordsAndMovesToStageTwo()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            fake.For(HG, 1).Stop = "The save did not complete.";
            using CancellationTokenSource stop = new();
            MultiShinyHunterEvent hunter = Hunter(2, fake);

            var run = Run(hunter, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetResult(Cyndaquil);
            await fake.For(HG, 2).SawCancel.Task.WaitAsync(HangGuard);
            await Resume(hunter).WaitAsync(HangGuard);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);

            Assert.Contains(fake.Saves, s => s.State == ShinyStarterStates.HuntRestOfShinies && s.Found.SequenceEqual([(HG, "1", 155)]));
            Assert.Empty(fake.Shown.State);
            Assert.Single(fake.Alerts);
            stop.Cancel();
            await run.WaitAsync(HangGuard);
        }

        [Fact]
        public async Task ResumeStopsAgain_StaysParked_NextResumeSaves()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntFirstShiny,
                PokemonData = [],
            });
            int saveAgainCalls = 0;
            fake.For(HG, 1).Stop = "The save did not complete.";
            fake.For(HG, 1).SaveAgain = () => Task.FromResult<string?>(++saveAgainCalls == 1 ? "Cyndaquil is not in the party." : null);
            using CancellationTokenSource stop = new();
            MultiShinyHunterEvent hunter = Hunter(2, fake);

            var run = Run(hunter, fake, stop.Token);
            await fake.For(HG, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(HG, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(HG, 1).Result.SetResult(Cyndaquil);
            await fake.For(HG, 2).SawCancel.Task.WaitAsync(HangGuard);
            await Resume(hunter).WaitAsync(HangGuard);

            Assert.Equal(2, fake.Stops.Count);
            Assert.Contains("Cyndaquil is not in the party.", fake.Stops[1]);
            Assert.Equal(EventState.Waiting, fake.Shown.State.Peek());
            Assert.All(fake.Saves, s => Assert.Empty(s.Found));

            await Resume(hunter).WaitAsync(HangGuard);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            Assert.Contains(fake.Saves, s => s.Found.SequenceEqual([(HG, "1", 155)]));
            Assert.Equal(2, saveAgainCalls);
        }

        [Fact]
        public async Task StageTwo_Park_OthersKeepHunting_CopyRetired_PositionHeld()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false, [3] = false },
            });
            fake.For(SS, 1).Stop = "The save did not complete.";
            using CancellationTokenSource stop = new();

            var run = Run(2, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);

            Assert.False(fake.For(SS, 2).SawCancel.Task.IsCompleted);
            Assert.All(fake.Saves, s => Assert.Empty(s.Found));
            Assert.Equal([(SS, 1, 0), (SS, 2, 1)], fake.Hunts.Order());
            Assert.Equal(EventState.Waiting, fake.Shown.State.Peek());
            stop.Cancel();
            await run.WaitAsync(HangGuard);
        }

        [Fact]
        public async Task StageTwo_ResumeSaves_RecordsAndRefillsItsPosition()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false, [3] = false },
            });
            fake.For(SS, 1).Stop = "The save did not complete.";
            using CancellationTokenSource stop = new();
            MultiShinyHunterEvent hunter = Hunter(2, fake);

            var run = Run(hunter, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            await Resume(hunter).WaitAsync(HangGuard);
            await fake.For(SS, 3).Started.Task.WaitAsync(HangGuard);

            Assert.Contains(fake.Saves, s => s.Found.SequenceEqual([(SS, "1", 158)]));
            Assert.Equal([(SS, 1, 0), (SS, 2, 1), (SS, 3, 0)], fake.Hunts.Order());
            Assert.Empty(fake.Shown.State);
            stop.Cancel();
            await run.WaitAsync(HangGuard);
        }

        [Fact]
        public async Task StageTwo_FinishedWhileParked_WaitsForResume_ThenEnds()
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
            fake.For(SS, 1).Stop = "The save did not complete.";
            MultiShinyHunterEvent hunter = Hunter(2, fake);

            var run = Run(hunter, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Cyndaquil);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            fake.For(SS, 2).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.State == ShinyStarterStates.Finished).WaitAsync(HangGuard);

            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            await Resume(hunter).WaitAsync(HangGuard);
            var found = await run.WaitAsync(HangGuard);

            Assert.Equal([(SS, "2", 158), (SS, "1", 155)], found.Skip(2).Select(f => (f.Game, f.GameId, (int)f.PokemonData.Species)));
        }

        [Fact]
        public async Task CancelWhileParked_StopSentenceNamesOpenWindow_NotRecorded_Returns()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false },
            });
            int saveAgainCalls = 0;
            fake.For(SS, 1).Stop = "The save did not complete.";
            fake.For(SS, 1).SaveAgain = () =>
            {
                saveAgainCalls++;
                return Task.FromResult<string?>(null);
            };
            using CancellationTokenSource stop = new();

            var run = Run(1, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            string sentence = fake.Stops[^1];
            Assert.StartsWith(SS + "1: the hunt was cancelled", sentence);
            Assert.Contains("left open", sentence);
            Assert.Contains(fake.Log.Entries, e => e.Level == LogLevel.Error && e.Message.Contains(SS + "1"));
            Assert.Equal(0, saveAgainCalls);
            Assert.All(fake.Saves, s => Assert.Empty(s.Found));
        }

        [Fact]
        public async Task ResumeAfterHuntEnded_FailsAtOnce()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false },
            });
            using CancellationTokenSource stop = new();
            MultiShinyHunterEvent hunter = Hunter(1, fake);

            var run = Run(hunter, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            stop.Cancel();
            await run.WaitAsync(HangGuard);

            await Assert.ThrowsAsync<InvalidOperationException>(() => Resume(hunter).WaitAsync(HangGuard));
        }

        [Fact]
        public async Task ResumeUnreadWhenHuntEnds_Fails()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false },
            });
            int saveAgainCalls = 0;
            fake.For(SS, 1).Stop = "The save did not complete.";
            fake.For(SS, 1).SaveAgain = () =>
            {
                saveAgainCalls++;
                return Task.FromResult<string?>(null);
            };
            fake.For(SS, 2).OnCancel = OnCancel.Hold;
            using CancellationTokenSource stop = new();
            MultiShinyHunterEvent hunter = Hunter(2, fake);

            var run = Run(hunter, fake, stop.Token);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            stop.Cancel();
            await fake.For(SS, 2).SawCancel.Task.WaitAsync(HangGuard);
            var resume = Resume(hunter);

            await Assert.ThrowsAsync<TimeoutException>(() => resume.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(SS, 2).Result.SetResult(null);
            await run.WaitAsync(HangGuard);
            await Assert.ThrowsAsync<InvalidOperationException>(() => resume.WaitAsync(HangGuard));
            Assert.Equal(0, saveAgainCalls);
        }

        [Fact]
        public async Task ResumeRecordSaveThrows_ResumeFails_HuntStopsAfterOthersClose()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false },
            });
            fake.For(SS, 1).Stop = "The save did not complete.";
            fake.For(SS, 2).OnCancel = OnCancel.Hold;
            IOException fails = new("The database did not answer.");
            MultiShinyHunterEvent hunter = Hunter(2, fake);

            var run = Run(hunter, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            fake.SaveFails = fails;

            await Assert.ThrowsAsync<InvalidOperationException>(() => Resume(hunter).WaitAsync(HangGuard));
            await fake.For(SS, 2).SawCancel.Task.WaitAsync(HangGuard);
            await Assert.ThrowsAsync<TimeoutException>(() => run.WaitAsync(TimeSpan.FromMilliseconds(250)));
            fake.For(SS, 2).Result.SetResult(null);
            var thrown = await Assert.ThrowsAsync<IOException>(() => run.WaitAsync(HangGuard));
            Assert.Same(fails, thrown);
        }

        [Fact]
        public async Task RetireSaveThrowsWhileParked_EachParkedFindGetsTheLeftOpenSentence()
        {
            FakeStarterHunts fake = new(new ShinyStarterGameState
            {
                Name = "1-1 Starters",
                State = ShinyStarterStates.HuntRestOfShinies,
                PokemonData = [],
                GameIds = new() { [1] = false, [2] = false, [3] = false },
            });
            fake.For(SS, 1).Stop = "The save did not complete.";
            fake.For(SS, 2).Stop = "The save did not complete.";
            IOException fails = new("The database did not answer.");

            var run = Run(3, fake, CancellationToken.None);
            await fake.For(SS, 1).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 2).Started.Task.WaitAsync(HangGuard);
            await fake.For(SS, 3).Started.Task.WaitAsync(HangGuard);
            fake.For(SS, 1).Result.SetResult(Totodile);
            await fake.SaveWhere(s => s.GameIds[1]).WaitAsync(HangGuard);
            fake.SaveFails = fails;
            fake.For(SS, 2).Result.SetResult(Cyndaquil);
            var thrown = await Assert.ThrowsAsync<IOException>(() => run.WaitAsync(HangGuard));

            Assert.Same(fails, thrown);
            Assert.Contains(fake.Stops, s => s.StartsWith(SS + "1: the hunt stopped with the shiny Totodile") && s.Contains("left open"));
            Assert.Contains(fake.Stops, s => s.StartsWith(SS + "2: the hunt stopped with the shiny Cyndaquil") && s.Contains("left open"));
            Assert.True(fake.For(SS, 3).Result.Task.IsCanceled);
        }

        private enum OnCancel { Throw, ReturnNull, Hold }

        private sealed class Placement
        {
            public OnCancel OnCancel { get; set; } = OnCancel.Throw;
            public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource SawCancel { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public TaskCompletionSource<PokemonData?> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
            public string? Stop { get; set; }
            public Func<Task<string?>> SaveAgain { get; set; } = () => Task.FromResult<string?>(null);
        }

        private sealed record Saved(ShinyStarterStates State, List<(string Game, string GameId, int Species)> Found, Dictionary<int, bool> GameIds);

        private sealed class FakeStarterHunts
        {
            private readonly ShinyStarterGameState state;
            // Guarded by sync: stage-two placements call in from pool threads; the properties hand out copies.
            private readonly Lock sync = new();
            private readonly Dictionary<(string Handle, int GameId), Placement> placements = [];
            private readonly List<(string Kind, string Handle, int GameId, int Position)> calls = [];
            private readonly List<Saved> saves = [];
            private readonly List<(Func<Saved, bool> Match, TaskCompletionSource Seen)> saveWaits = [];
            private readonly List<(int Species, PokemonData Pokemon, string Verb, int SavesBefore)> alerts = [];
            private readonly List<string> stops = [];
            private int refreshes;

            public RecordingLogger<MultiShinyHunterEvent> Log { get; } = new();

            public Exception? SaveFails { get; set; }

            public FakeStarterHunts(ShinyStarterGameState state)
            {
                this.state = state;
                Shown = new() { Profile = FakeBot.DefaultProfile(), RefreshDashboard = Refresh };
            }

            public GameState Shown { get; }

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

            public List<(int Species, PokemonData Pokemon, string Verb, int SavesBefore)> Alerts
            {
                get { lock (sync) { return [.. alerts]; } }
            }

            public List<string> Stops
            {
                get { lock (sync) { return [.. stops]; } }
            }

            public Task Alert(PersistPokemonData found, string verb)
            {
                lock (sync)
                {
                    alerts.Add((found.PokemonData.Species, found.PokemonData, verb, saves.Count));
                }
                return Task.CompletedTask;
            }

            public Task NotifyStop(string sentence)
            {
                lock (sync)
                {
                    stops.Add(sentence);
                }
                return Task.CompletedTask;
            }

            public int Refreshes => Volatile.Read(ref refreshes);

            public Task Refresh()
            {
                Interlocked.Increment(ref refreshes);
                return Task.CompletedTask;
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

            public Task SaveWhere(Func<Saved, bool> match)
            {
                lock (sync)
                {
                    if (saves.Any(match))
                    {
                        return Task.CompletedTask;
                    }
                    TaskCompletionSource seen = new(TaskCreationOptions.RunContinuationsAsynchronously);
                    saveWaits.Add((match, seen));
                    return seen.Task;
                }
            }

            public Task Save(ShinyStarterGameState saved)
            {
                lock (sync)
                {
                    if (SaveFails is { } fails)
                    {
                        SaveFails = null;
                        return Task.FromException(fails);
                    }
                    Saved copy = new(saved.State, [.. saved.PokemonData.Select(p => (p.Game, p.GameId, (int)p.PokemonData.Species))], new Dictionary<int, bool>(saved.GameIds));
                    saves.Add(copy);
                    foreach (var wait in saveWaits.Where(w => w.Match(copy)))
                    {
                        wait.Seen.TrySetResult();
                    }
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

            public async Task<StarterFind?> Hunt(string handle, int gameId, int position, CancellationToken token)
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
                PokemonData? shiny = await placement.Result.Task;
                return shiny is null ? null : new StarterFind(new PersistPokemonData { PokemonData = shiny, Phase = state.Name, GameFileName = handle + gameId }, placement.Stop, placement.SaveAgain);
            }
        }
    }
}
