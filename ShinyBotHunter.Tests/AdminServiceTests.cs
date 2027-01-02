using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;

namespace ShinyBotHunter.Tests
{
    public class AdminServiceTests
    {
        [Fact]
        public void PushedConfigHasTheSpecJsonNames()
        {
            JsonSerializerOptions options = new JsonHubProtocolOptions().PayloadSerializerOptions;
            options.Converters.Add(new JsonStringEnumConverter());
            var config = new DashboardConfig([new GamePhase(GameFlavor.HGSS, "Johto Starters", "HeartGold")])
            {
                RecentEncounterCount = 10,
                RecentWindows = [new RecentWindow("HGSS stream", [GameFlavor.HGSS])],
                PickupGameFiles = ["HeartGold"],
                Appearance = new Appearance
                {
                    Default = new ThemeChoice { Theme = "hgss-drift", Night = "hgss-dusk" },
                    Windows = { ["phase:RS:Hoenn%20Starters:Ruby"] = new ThemeChoice { Theme = "ruby" } },
                },
            };

            JsonNode json = JsonNode.Parse(JsonSerializer.Serialize(config, options))!;

            Assert.Equal("HGSS", (string?)json["gamePhases"]![0]!["game"]);
            Assert.Equal("Johto Starters", (string?)json["gamePhases"]![0]!["phase"]);
            Assert.Equal("HeartGold", (string?)json["gamePhases"]![0]!["gameFileName"]);
            Assert.False((bool?)json["gamePhases"]![0]!["followsHunt"]);
            Assert.Equal(10, (int?)json["recentEncounterCount"]);
            Assert.Equal("HGSS stream", (string?)json["recentWindows"]![0]!["name"]);
            Assert.Equal("HGSS", (string?)json["recentWindows"]![0]!["games"]![0]);
            Assert.Equal("HeartGold", (string?)json["pickupGameFiles"]![0]);
            JsonNode appearance = json["appearance"]!;
            Assert.Equal("07:00", (string?)appearance["dayStart"]);
            Assert.Equal("19:00", (string?)appearance["nightStart"]);
            JsonObject animations = appearance["animations"]!.AsObject();
            Assert.Equal(["gradients", "snow", "stars"], animations.Select(member => member.Key));
            Assert.All(animations, member => Assert.Equal("high", (string?)member.Value));
            Assert.Equal("hgss-drift", (string?)appearance["default"]!["theme"]);
            Assert.Equal("hgss-dusk", (string?)appearance["default"]!["night"]);
            JsonObject window = appearance["windows"]!["phase:RS:Hoenn%20Starters:Ruby"]!.AsObject();
            Assert.Equal("ruby", (string?)window["theme"]);
            Assert.False(window.ContainsKey("night"));
        }

        [Fact]
        public void OldDocumentWithAppearanceStillLoads()
        {
            var config = new DashboardConfig([new GamePhase(GameFlavor.HGSS, "Johto Starters", "HeartGold")])
            {
                RecentEncounterCount = 25,
                Appearance = new Appearance
                {
                    DayStart = "06:30",
                    NightStart = "20:00",
                    Animations = new AnimationChoice { Gradients = AnimationLevel.off, Snow = AnimationLevel.low, Stars = AnimationLevel.medium },
                    Default = new ThemeChoice { Theme = "hgss-drift", Night = "hgss-dusk" },
                    Windows = { ["phase:RS:Hoenn%20Starters:Ruby.v1"] = new ThemeChoice { Theme = "ruby", Night = "sapphire" } },
                },
            };
            BsonDocument document = config.ToBsonDocument();
            document.InsertAt(0, new BsonElement("_id", "dashboard"));
            Assert.Equal("low", document["Appearance"]["Animations"]["Snow"].AsString);

            (DashboardConfig loaded, Appearance? appearance) = MongoDashboardConfigDao.FromDocument(document);

            Assert.Equal(config.GamePhases, loaded.GamePhases);
            Assert.Equal(25, loaded.RecentEncounterCount);
            AssertSameAppearance(config.Appearance, appearance!);
        }

        [Fact]
        public void StoredSubscriptionWithoutFollowsHuntIsAFixedCard()
        {
            BsonDocument stored = new()
            {
                { "_id", "dashboard" },
                { "GamePhases", new BsonArray
                    {
                        new BsonDocument { { "game", (int)GameFlavor.HGSS }, { "phase", "Route 32" }, { "gameFileName", "HG-TimeMove" } },
                        new BsonDocument { { "game", (int)GameFlavor.HGSS }, { "phase", "Johto Starters" }, { "gameFileName", BsonNull.Value } },
                        new BsonDocument { { "game", (int)GameFlavor.RS }, { "phase", "Hoenn Starters" }, { "gameFileName", "Ruby" } },
                    }
                },
                { "RecentEncounterCount", 10 },
            };

            (DashboardConfig loaded, _) = MongoDashboardConfigDao.FromDocument(stored);

            Assert.Equal(3, loaded.GamePhases.Length);
            Assert.All(loaded.GamePhases, gp => Assert.False(gp.followsHunt));
        }

        [Fact]
        public void OldDocumentWithoutRecentWindowsOrPickupGameFilesLoadsBothAsEmpty()
        {
            BsonDocument stored = new() { { "_id", "dashboard" }, { "GamePhases", new BsonArray() }, { "RecentEncounterCount", 10 } };

            (DashboardConfig loaded, _) = MongoDashboardConfigDao.FromDocument(stored);

            Assert.Empty(loaded.RecentWindows);
            Assert.Empty(loaded.PickupGameFiles);
        }

        [Fact]
        public async Task FollowHuntIsOnePush()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove");
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-Other", followsHunt: true);
            pushes.Clear();
            subscriptionSaves.Clear();

            await service.FollowHuntAsync(GameFlavor.HGSS, "HG-TimeMove", "Route 30 Night");

            GamePhase[] expected = [
                new(GameFlavor.HGSS, "Route 32", "HG-TimeMove"),
                new(GameFlavor.HGSS, "Route 30 Night", "HG-TimeMove") { followsHunt = true },
                new(GameFlavor.HGSS, "Route 32", "HG-Other") { followsHunt = true },
            ];
            Assert.Equal(expected.ToHashSet(), Assert.Single(pushes).GamePhases.ToHashSet());
            Assert.Equal(expected.ToHashSet(), Assert.Single(subscriptionSaves).GamePhases.ToHashSet());
        }

        [Fact]
        public async Task FollowHuntWithNoSuchCardOrTheSameMilestoneDoesNothing()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-Fixed");
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);
            pushes.Clear();
            subscriptionSaves.Clear();

            await service.FollowHuntAsync(GameFlavor.HGSS, "HG-Fixed", "Route 30 Night");
            await service.FollowHuntAsync(GameFlavor.HGSS, "HG-TimeMove", "Route 32");

            Assert.Empty(pushes);
            Assert.Empty(subscriptionSaves);
        }

        [Fact]
        public async Task ASecondFollowsHuntCardReplacesTheFirst()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove");
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);

            await service.SubscribeGamePhaseAsync("HGSS", "Route 30 Night", "HG-TimeMove", followsHunt: true);

            GamePhase[] expected = [
                new(GameFlavor.HGSS, "Route 32", "HG-TimeMove"),
                new(GameFlavor.HGSS, "Route 30 Night", "HG-TimeMove") { followsHunt = true },
            ];
            Assert.Equal(expected.ToHashSet(), subscriptionSaves[^1].GamePhases.ToHashSet());
        }

        [Fact]
        public async Task AFailedSaveDoesNotFailFollowHunt()
        {
            List<DashboardConfig> pushes = [];
            bool failing = false;
            RecordingLogger logger = new();
            AdminService service = new(
                config => { pushes.Add(config); return Task.CompletedTask; },
                () => Task.FromResult<(DashboardConfig Config, Appearance? Appearance)?>(null),
                () => Task.FromResult<DashboardConfig?>(null),
                _ => failing ? throw new IOException("save failed") : Task.CompletedTask,
                () => Task.FromResult<Appearance?>(null),
                _ => Task.CompletedTask,
                logger);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);
            failing = true;

            await service.FollowHuntAsync(GameFlavor.HGSS, "HG-TimeMove", "Route 30 Night");

            Assert.Equal([new GamePhase(GameFlavor.HGSS, "Route 30 Night", "HG-TimeMove") { followsHunt = true }], pushes[^1].GamePhases);
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Equal("save failed", entry.Exception!.Message);
        }

        [Fact]
        public async Task AFollowHuntSaveFailureThatIsNotAFileErrorThrows()
        {
            List<DashboardConfig> pushes = [];
            bool failing = false;
            RecordingLogger logger = new();
            AdminService service = new(
                config => { pushes.Add(config); return Task.CompletedTask; },
                () => Task.FromResult<(DashboardConfig Config, Appearance? Appearance)?>(null),
                () => Task.FromResult<DashboardConfig?>(null),
                _ => failing ? throw new InvalidOperationException("save failed") : Task.CompletedTask,
                () => Task.FromResult<Appearance?>(null),
                _ => Task.CompletedTask,
                logger);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);
            failing = true;

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.FollowHuntAsync(GameFlavor.HGSS, "HG-TimeMove", "Route 30 Night"));

            Assert.Equal([new GamePhase(GameFlavor.HGSS, "Route 30 Night", "HG-TimeMove") { followsHunt = true }], pushes[^1].GamePhases);
            Assert.Empty(logger.Entries);
        }

        [Fact]
        public async Task UnsubscribingAFollowsHuntCardRemovesItWhateverItShows()
        {
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service([], subscriptionSaves, []);
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove");
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);
            await service.FollowHuntAsync(GameFlavor.HGSS, "HG-TimeMove", "Route 30 Night");

            await service.UnsubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);

            Assert.Equal([new GamePhase(GameFlavor.HGSS, "Route 32", "HG-TimeMove")], subscriptionSaves[^1].GamePhases);
        }

        // The controllers' options from Startup.cs; the JsonException is what [ApiController] answers with a 400.
        [Theory]
        [InlineData("gradients")]
        [InlineData("snow")]
        [InlineData("stars")]
        public void UnknownAnimationLevelIsRejected(string kind)
        {
            var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
            options.Converters.Add(new JsonStringEnumConverter());

            Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Appearance>($$$"""{"animations":{"{{{kind}}}":"ultra"}}""", options));
        }

        [Fact]
        public async Task AppearanceFileRoundTrips()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "sub", "appearance.json");
            try
            {
                var saved = new Appearance
                {
                    DayStart = "06:30",
                    NightStart = "20:00",
                    Animations = new AnimationChoice { Gradients = AnimationLevel.off, Snow = AnimationLevel.low, Stars = AnimationLevel.medium },
                    Default = new ThemeChoice { Theme = "hgss-drift", Night = "hgss-dusk" },
                    Windows =
                    {
                        ["recent"] = new ThemeChoice { Theme = "midnight" },
                        ["phase:RS:Hoenn%20Starters:Ruby.v1"] = new ThemeChoice { Theme = "ruby", Night = "sapphire" },
                    },
                };
                var file = new AppearanceFile(path, NullLogger.Instance);

                await file.SaveAsync(saved);
                Appearance? loaded = await file.LoadAsync();

                Assert.True(Directory.Exists(Path.GetDirectoryName(path)));
                AssertSameAppearance(saved, loaded!);
                JsonNode json = JsonNode.Parse(File.ReadAllText(path))!;
                Assert.Equal("06:30", (string?)json["dayStart"]);
                Assert.Equal("low", (string?)json["animations"]!["snow"]);
                Assert.Equal("hgss-dusk", (string?)json["default"]!["night"]);
                Assert.Equal("sapphire", (string?)json["windows"]!["phase:RS:Hoenn%20Starters:Ruby.v1"]!["night"]);
                Assert.False(json["windows"]!["recent"]!.AsObject().ContainsKey("night"));
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task AppearanceFileWithoutAnAnimationMemberLoadsAsHigh()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "appearance.json");
            Directory.CreateDirectory(folder);
            try
            {
                var file = new AppearanceFile(path, NullLogger.Instance);

                File.WriteAllText(path, """{"animations":{"gradients":"off"}}""");
                Appearance oneMember = (await file.LoadAsync())!;
                File.WriteAllText(path, """{"dayStart":"06:30"}""");
                Appearance noAnimations = (await file.LoadAsync())!;

                Assert.Equal(AnimationLevel.off, oneMember.Animations.Gradients);
                Assert.Equal(AnimationLevel.high, oneMember.Animations.Snow);
                Assert.Equal(AnimationLevel.high, oneMember.Animations.Stars);
                Assert.Equal(AnimationLevel.high, noAnimations.Animations.Gradients);
                Assert.Equal(AnimationLevel.high, noAnimations.Animations.Snow);
                Assert.Equal(AnimationLevel.high, noAnimations.Animations.Stars);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task MissingAppearanceFileLoadsNull()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "appearance.json");

            Appearance? loaded = await new AppearanceFile(path, NullLogger.Instance).LoadAsync();

            Assert.Null(loaded);
            Assert.False(Directory.Exists(folder));
        }

        [Theory]
        [InlineData("""{"dayStart":"06:30","defa""")]
        [InlineData("""{"dayStart":"06:30","default":null}""")]
        [InlineData("null")]
        [InlineData("""{"windows":{"x":null}}""")]
        public async Task UnreadableAppearanceFileLoadsDefaultsAndIsLeftAlone(string text)
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "appearance.json");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(path, text);
                var logger = new RecordingLogger();

                Appearance loaded = (await new AppearanceFile(path, logger).LoadAsync())!;

                AssertSameAppearance(new Appearance(), loaded);
                Assert.Equal(text, File.ReadAllText(path));
                var entry = Assert.Single(logger.Entries);
                Assert.Equal(LogLevel.Warning, entry.Level);
                Assert.Contains(path, entry.Message);
                Assert.True(entry.Exception == null || entry.Exception is JsonException);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task SubscriptionsFileRoundTrips()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "sub", "subscriptions.json");
            try
            {
                var saved = new DashboardConfig([
                    new GamePhase(GameFlavor.HGSS, "Route 32", "HG-TimeMove"),
                    new GamePhase(GameFlavor.HGSS, "Johto Starters", null),
                    new GamePhase(GameFlavor.RS, "Route 101", "Ruby") { followsHunt = true },
                ])
                {
                    RecentEncounterCount = 25,
                    RecentWindows = [new RecentWindow("HGSS stream", [GameFlavor.HGSS]), new RecentWindow("Both", [GameFlavor.RS, GameFlavor.HGSS])],
                    PickupGameFiles = ["Ruby", "HG-TimeMove"],
                    Appearance = new Appearance { Default = new ThemeChoice { Theme = "ruby" } },
                };
                var file = new SubscriptionsFile(path, NullLogger.Instance);

                await file.SaveAsync(saved);
                DashboardConfig? loaded = await file.LoadAsync();

                JsonObject json = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                Assert.Equal(["gamePhases", "recentEncounterCount", "recentWindows", "pickupGameFiles"], json.Select(member => member.Key));
                Assert.Equal("HGSS", (string?)json["gamePhases"]![0]!["game"]);
                Assert.Equal("HGSS", (string?)json["recentWindows"]![0]!["games"]![0]);
                Assert.Equal(saved.GamePhases, loaded!.GamePhases);
                Assert.Equal(saved.GamePhases.Select(gp => gp.followsHunt), loaded.GamePhases.Select(gp => gp.followsHunt));
                Assert.Equal(25, loaded.RecentEncounterCount);
                Assert.Equal(saved.RecentWindows.Select(w => w.Name), loaded.RecentWindows.Select(w => w.Name));
                Assert.Equal(saved.RecentWindows.Select(w => w.Games), loaded.RecentWindows.Select(w => w.Games));
                Assert.Equal(["Ruby", "HG-TimeMove"], loaded.PickupGameFiles);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task OldSubscriptionsFileLoadsWithNoRecentOrPickupWindows()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "subscriptions.json");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(path, """{"gamePhases":[],"recentEncounterCount":25}""");
                var logger = new RecordingLogger();

                DashboardConfig loaded = (await new SubscriptionsFile(path, logger).LoadAsync())!;

                Assert.Empty(loaded.RecentWindows);
                Assert.Empty(loaded.PickupGameFiles);
                Assert.Equal(25, loaded.RecentEncounterCount);
                Assert.Empty(logger.Entries);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task MissingSubscriptionsFileLoadsNull()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "subscriptions.json");

            DashboardConfig? loaded = await new SubscriptionsFile(path, NullLogger.Instance).LoadAsync();

            Assert.Null(loaded);
            Assert.False(Directory.Exists(folder));
        }

        [Theory]
        [InlineData("""{"gamePhases":[{"game":"HGSS","pha""")]
        [InlineData("null")]
        [InlineData("{}")]
        [InlineData("""{"gamePhases":null,"recentEncounterCount":25}""")]
        [InlineData("""{"gamePhases":[null],"recentEncounterCount":25}""")]
        [InlineData("""{"gamePhases":[{"game":"HGSS","phase":null,"gameFileName":null,"followsHunt":false}],"recentEncounterCount":25}""")]
        [InlineData("""{"gamePhases":[{"game":"HGSS","gameFileName":null,"followsHunt":false}],"recentEncounterCount":25}""")]
        [InlineData("""{"gamePhases":[],"recentEncounterCount":null}""")]
        public async Task UnreadableSubscriptionsFileLoadsDefaultsAndIsLeftAlone(string text)
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "subscriptions.json");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(path, text);
                var logger = new RecordingLogger();

                DashboardConfig loaded = (await new SubscriptionsFile(path, logger).LoadAsync())!;

                Assert.Empty(loaded.GamePhases);
                Assert.Equal(10, loaded.RecentEncounterCount);
                Assert.Equal(text, File.ReadAllText(path));
                var entry = Assert.Single(logger.Entries);
                Assert.Equal(LogLevel.Warning, entry.Level);
                Assert.Contains(path, entry.Message);
                Assert.True(entry.Exception == null || entry.Exception is JsonException);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task EachChangeSavesOnlyItsStore()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves);
            var appearance = new Appearance { Default = new ThemeChoice { Theme = "ruby" } };

            await service.SubscribeGamePhaseAsync("HGSS", "Johto Starters", "HeartGold");
            await service.UpdateRecentEncounterCount(25);
            await service.SetAppearanceAsync(appearance);
            await service.UnsubscribeGamePhaseAsync("RS", "Hoenn Starters", "Ruby");
            await service.UnsubscribeGamePhaseAsync("HGSS", "Johto Starters", "HeartGold");
            await service.SubscribeGamePhaseAsync("HGSS", "Route 32", "HG-TimeMove", followsHunt: true);
            await service.FollowHuntAsync(GameFlavor.HGSS, "HG-TimeMove", "Route 30 Night");

            GamePhase johto = new(GameFlavor.HGSS, "Johto Starters", "HeartGold");
            Assert.Equal(6, pushes.Count);
            Assert.Equal(5, subscriptionSaves.Count);
            Assert.Equal([johto], subscriptionSaves[0].GamePhases);
            Assert.Equal(10, subscriptionSaves[0].RecentEncounterCount);
            Assert.Equal([johto], subscriptionSaves[1].GamePhases);
            Assert.Equal(25, subscriptionSaves[1].RecentEncounterCount);
            Assert.Empty(subscriptionSaves[2].GamePhases);
            Assert.Equal(25, subscriptionSaves[2].RecentEncounterCount);
            Assert.Equal([new GamePhase(GameFlavor.HGSS, "Route 30 Night", "HG-TimeMove") { followsHunt = true }], subscriptionSaves[4].GamePhases);
            Assert.Same(appearance, Assert.Single(appearanceSaves));
        }

        [Fact]
        public async Task RecentWindowsAreReplacedPushedAndSaved()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves);

            string? refused = await service.SetRecentWindowsAsync([
                new RecentWindow("  HGSS stream ", [GameFlavor.HGSS]),
                new RecentWindow("RS stream", [GameFlavor.RS]),
            ]);

            Assert.Null(refused);
            RecentWindow[] pushed = Assert.Single(pushes).RecentWindows;
            Assert.Equal(["HGSS stream", "RS stream"], pushed.Select(w => w.Name));
            Assert.Equal([[GameFlavor.HGSS], [GameFlavor.RS]], pushed.Select(w => w.Games));
            Assert.Equal(["HGSS stream", "RS stream"], Assert.Single(subscriptionSaves).RecentWindows.Select(w => w.Name));
            Assert.Empty(appearanceSaves);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task RecentWindowWithABlankNameIsRefused(string name)
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);
            await service.SetRecentWindowsAsync([new RecentWindow("HGSS stream", [GameFlavor.HGSS])]);
            pushes.Clear();
            subscriptionSaves.Clear();

            string? refused = await service.SetRecentWindowsAsync([new RecentWindow(name, [GameFlavor.RS])]);

            Assert.Equal("A Recent Encounters window needs a name.", refused);
            Assert.Empty(pushes);
            Assert.Empty(subscriptionSaves);
            await service.UpdateDashboardsAsync();
            Assert.Equal(["HGSS stream"], Assert.Single(pushes).RecentWindows.Select(w => w.Name));
        }

        [Fact]
        public async Task RecentWindowNamesEqualIgnoringCaseAreRefused()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);

            string? refused = await service.SetRecentWindowsAsync([
                new RecentWindow("HGSS stream", [GameFlavor.HGSS]),
                new RecentWindow(" hgss STREAM ", [GameFlavor.RS]),
            ]);

            Assert.Equal("Two Recent Encounters windows are named 'hgss STREAM'; names must differ, ignoring case.", refused);
            Assert.Empty(pushes);
            Assert.Empty(subscriptionSaves);
        }

        [Fact]
        public async Task RecentWindowWithNoGameSetIsRefused()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);

            string? refused = await service.SetRecentWindowsAsync([new RecentWindow("HGSS stream", [])]);

            Assert.Equal("The Recent Encounters window 'HGSS stream' needs at least one game set.", refused);
            Assert.Empty(pushes);
            Assert.Empty(subscriptionSaves);
        }

        [Fact]
        public async Task RecentWindowWithAGameSetTheBotDoesNotKnowIsRefused()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, []);

            string? refused = await service.SetRecentWindowsAsync([new RecentWindow("HGSS stream", [GameFlavor.HGSS, (GameFlavor)7])]);

            Assert.Equal("The Recent Encounters window 'HGSS stream' has a game set the bot does not know: 7.", refused);
            Assert.Empty(pushes);
            Assert.Empty(subscriptionSaves);
        }

        [Fact]
        public async Task AGameSetInTwoRecentWindowsIsAllowed()
        {
            List<DashboardConfig> pushes = [];
            AdminService service = Service(pushes, [], []);

            string? refused = await service.SetRecentWindowsAsync([
                new RecentWindow("HGSS stream", [GameFlavor.HGSS]),
                new RecentWindow("Both", [GameFlavor.HGSS, GameFlavor.RS]),
            ]);

            Assert.Null(refused);
            Assert.Equal(2, Assert.Single(pushes).RecentWindows.Length);
        }

        [Fact]
        public async Task PickupGameFilesAreAddedOnceInOrderAndRemoved()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves);

            await service.AddPickupGameFileAsync("Ruby");
            await service.AddPickupGameFileAsync("HeartGold");
            await service.AddPickupGameFileAsync("Ruby");

            Assert.Equal(3, pushes.Count);
            Assert.Equal(3, subscriptionSaves.Count);
            Assert.Equal(["Ruby", "HeartGold"], pushes[^1].PickupGameFiles);
            Assert.Equal(["Ruby", "HeartGold"], subscriptionSaves[^1].PickupGameFiles);

            await service.RemovePickupGameFileAsync("Ruby");
            await service.RemovePickupGameFileAsync("Ruby");

            Assert.Equal(4, pushes.Count);
            Assert.Equal(4, subscriptionSaves.Count);
            Assert.Equal(["HeartGold"], pushes[^1].PickupGameFiles);
            Assert.Equal(["HeartGold"], subscriptionSaves[^1].PickupGameFiles);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task AddingAGameFileTheBotDoesNotKnowIsA400()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminController controller = Controller(Service(pushes, subscriptionSaves, []), Roms(""));

            IActionResult result = await controller.AddPickupGameFile("HG-Gone");

            var refused = Assert.IsType<BadRequestObjectResult>(result);
            Assert.Equal("The bot does not know the game file 'HG-Gone'.", refused.Value);
            Assert.Empty(pushes);
            Assert.Empty(subscriptionSaves);
        }

        [Fact]
        public async Task AddingAGameFileSavesTheRomsOwnHandle()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                byte[] rom = new byte[0x200];
                "AXVE"u8.CopyTo(rom.AsSpan(0xAC));
                rom[0xB2] = 0x96;
                File.WriteAllBytes(Path.Combine(folder, "HG-Test.gba"), rom);
                RomInfoService roms = Roms(folder);
                await roms.InitAsync();
                List<DashboardConfig> subscriptionSaves = [];
                AdminController controller = Controller(Service([], subscriptionSaves, []), roms);

                IActionResult result = await controller.AddPickupGameFile("hg-test");

                Assert.IsType<OkResult>(result);
                Assert.Equal(["HG-Test"], Assert.Single(subscriptionSaves).PickupGameFiles);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task RemovingAGameFileWhoseRomIsGoneWorks()
        {
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service([], subscriptionSaves, [], subscriptions: new DashboardConfig([]) { PickupGameFiles = ["HG-Gone"] });
            await service.InitAsync();
            AdminController controller = Controller(service, Roms(""));

            IActionResult result = await controller.RemovePickupGameFile("HG-Gone");

            Assert.IsType<OkResult>(result);
            Assert.Empty(Assert.Single(subscriptionSaves).PickupGameFiles);
        }

        [Fact]
        public async Task ConnectPushDoesNotSave()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves);

            await service.UpdateDashboardsAsync();

            Assert.Single(pushes);
            Assert.Empty(subscriptionSaves);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task SavesNeverLandOutOfOrder()
        {
            List<DashboardConfig> saves = [];
            TaskCompletionSource firstSaveReleased = new(TaskCreationOptions.RunContinuationsAsynchronously);
            AdminService service = new(
                _ => Task.CompletedTask,
                () => Task.FromResult<(DashboardConfig Config, Appearance? Appearance)?>(null),
                () => Task.FromResult<DashboardConfig?>(null),
                async config =>
                {
                    bool isFirst;
                    lock (saves)
                    {
                        saves.Add(config);
                        isFirst = saves.Count == 1;
                    }
                    if (isFirst)
                    {
                        await firstSaveReleased.Task;
                    }
                },
                () => Task.FromResult<Appearance?>(null),
                _ => Task.CompletedTask,
                NullLogger.Instance);

            Task first = service.SubscribeGamePhaseAsync("HGSS", "Johto Starters", "HeartGold");
            Task second = service.UpdateRecentEncounterCount(25);
            await Task.Delay(50);
            Assert.Single(saves);
            firstSaveReleased.SetResult();
            await Task.WhenAll(first, second);

            Assert.Equal(2, saves.Count);
            Assert.Equal(10, saves[0].RecentEncounterCount);
            Assert.Single(saves[1].GamePhases);
            Assert.Equal(25, saves[1].RecentEncounterCount);
        }

        [Fact]
        public async Task DefaultsBeforeAnyChange()
        {
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves);

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            DashboardConfig pushed = Assert.Single(pushes);
            Assert.Empty(pushed.GamePhases);
            Assert.Equal(10, pushed.RecentEncounterCount);
            Assert.Equal("midnight", pushed.Appearance.Default.Theme);
            Assert.Null(pushed.Appearance.Default.Night);
            Assert.Equal("07:00", pushed.Appearance.DayStart);
            Assert.Equal("19:00", pushed.Appearance.NightStart);
            Assert.Equal(AnimationLevel.high, pushed.Appearance.Animations.Gradients);
            Assert.Equal(AnimationLevel.high, pushed.Appearance.Animations.Snow);
            Assert.Equal(AnimationLevel.high, pushed.Appearance.Animations.Stars);
            Assert.Empty(pushed.Appearance.Windows);
            Assert.Empty(subscriptionSaves);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task InitRestoresTheSavedConfig()
        {
            GamePhase johto = new(GameFlavor.HGSS, "Johto Starters", "HeartGold");
            GamePhase hoenn = new(GameFlavor.RS, "Hoenn Starters", "Ruby");
            RecentWindow[] windows = [new RecentWindow("HGSS stream", [GameFlavor.HGSS])];
            var subscriptions = new DashboardConfig([johto, hoenn]) { RecentEncounterCount = 25, RecentWindows = windows, PickupGameFiles = ["Ruby", "HeartGold"] };
            var file = new Appearance
            {
                DayStart = "06:30",
                NightStart = "20:00",
                Animations = new AnimationChoice { Gradients = AnimationLevel.off, Snow = AnimationLevel.medium, Stars = AnimationLevel.low },
                Default = new ThemeChoice { Theme = "hgss-drift", Night = "hgss-dusk" },
                Windows =
                {
                    ["admin"] = new ThemeChoice { Theme = "christmas" },
                    ["pickup:Ruby"] = new ThemeChoice { Theme = "ruby", Night = "sapphire" },
                },
            };
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves, file: file, subscriptions: subscriptions);

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            DashboardConfig pushed = Assert.Single(pushes);
            Assert.Equal([johto, hoenn], pushed.GamePhases.OrderBy(p => p.game));
            Assert.Equal(25, pushed.RecentEncounterCount);
            Assert.Equal(windows, pushed.RecentWindows);
            Assert.Equal(["Ruby", "HeartGold"], pushed.PickupGameFiles);
            AssertSameAppearance(file, pushed.Appearance);
            Assert.Empty(subscriptionSaves);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task UnknownThemeIdFallsBackToMidnight()
        {
            var file = new Appearance
            {
                Default = new ThemeChoice { Theme = "emerald", Night = "hgss-dusk" },
                Windows = { ["recent"] = new ThemeChoice { Theme = "ruby", Night = "bogus" } },
            };
            List<DashboardConfig> pushes = [];
            AdminService service = Service(pushes, [], [], file: file);

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            Appearance appearance = Assert.Single(pushes).Appearance;
            Assert.Equal("midnight", appearance.Default.Theme);
            Assert.Equal("hgss-dusk", appearance.Default.Night);
            Assert.Equal("ruby", appearance.Windows["recent"].Theme);
            Assert.Equal("midnight", appearance.Windows["recent"].Night);
        }

        [Fact]
        public async Task EveryDashboardThemeIsLoadedUnchanged()
        {
            string themeTs = File.ReadAllText(Path.Combine(RepoPaths.Root, "PokemonDashboard", "src", "renderer", "src", "utils", "theme.ts"));
            string[] ids = Regex.Matches(themeTs, @"\{ id: '([^']+)', label:").Select(match => match.Groups[1].Value).ToArray();
            Assert.Contains("distortion", ids);
            var file = new Appearance { Windows = ids.ToDictionary(id => id, id => new ThemeChoice { Theme = id, Night = id }) };
            List<DashboardConfig> pushes = [];
            AdminService service = Service(pushes, [], [], file: file);

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            Dictionary<string, ThemeChoice> windows = Assert.Single(pushes).Appearance.Windows;
            Assert.Equal(ids, windows.Values.Select(choice => choice.Theme));
            Assert.Equal(ids, windows.Values.Select(choice => choice.Night));
        }

        [Fact]
        public async Task MalformedTimeFallsBackToTheDefault()
        {
            List<DashboardConfig> pushes = [];
            AdminService badDay = Service(pushes, [], [], file: new Appearance { DayStart = "7pm", NightStart = "20:00" });
            AdminService badNight = Service(pushes, [], [], file: new Appearance { DayStart = "06:00", NightStart = "25:00" });

            await badDay.InitAsync();
            await badDay.UpdateDashboardsAsync();
            await badNight.InitAsync();
            await badNight.UpdateDashboardsAsync();

            Assert.Equal("07:00", pushes[0].Appearance.DayStart);
            Assert.Equal("20:00", pushes[0].Appearance.NightStart);
            Assert.Equal("06:00", pushes[1].Appearance.DayStart);
            Assert.Equal("19:00", pushes[1].Appearance.NightStart);
        }

        [Fact]
        public async Task OverrideForAGoneWindowStaysSaved()
        {
            var file = new Appearance { Windows = { ["pickup:Gone"] = new ThemeChoice { Theme = "ruby" } } };
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, appearanceSaves, file: file);

            await service.InitAsync();
            await service.SubscribeGamePhaseAsync("HGSS", "Johto Starters", "HeartGold");

            Assert.Equal("ruby", Assert.Single(pushes).Appearance.Windows["pickup:Gone"].Theme);
            Assert.Single(subscriptionSaves);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task DocumentAppearanceIsCopiedToTheFileOnce()
        {
            var old = new Appearance
            {
                DayStart = "06:30",
                Animations = new AnimationChoice { Snow = AnimationLevel.off },
                Default = new ThemeChoice { Theme = "sapphire" },
                Windows = { ["recent"] = new ThemeChoice { Theme = "ruby", Night = "sapphire" } },
            };
            var shared = new DashboardConfig([]) { RecentEncounterCount = 25 };
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService first = Service(pushes, subscriptionSaves, appearanceSaves, (shared, old));

            await first.InitAsync();
            await first.UpdateDashboardsAsync();
            AdminService second = Service([], subscriptionSaves, appearanceSaves, (shared, old), appearanceSaves[0], subscriptionSaves[0]);
            await second.InitAsync();

            AssertSameAppearance(old, Assert.Single(pushes).Appearance);
            AssertSameAppearance(old, Assert.Single(appearanceSaves));
            Assert.Single(subscriptionSaves);
        }

        [Fact]
        public async Task FileWinsOverTheDocumentAppearance()
        {
            var shared = new DashboardConfig([]);
            var old = new Appearance { Default = new ThemeChoice { Theme = "sapphire" } };
            var file = new Appearance { Default = new ThemeChoice { Theme = "ruby" } };
            List<DashboardConfig> pushes = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, [], appearanceSaves, (shared, old), file);

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            Assert.Equal("ruby", Assert.Single(pushes).Appearance.Default.Theme);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task DocumentWithoutAppearanceAndNoFileGivesDefaults()
        {
            GamePhase johto = new(GameFlavor.HGSS, "Johto Starters", "HeartGold");
            var shared = new DashboardConfig([johto]);
            List<DashboardConfig> pushes = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service(pushes, [], appearanceSaves, (shared, null));

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            DashboardConfig pushed = Assert.Single(pushes);
            Assert.Equal([johto], pushed.GamePhases);
            AssertSameAppearance(new Appearance(), pushed.Appearance);
            Assert.Empty(appearanceSaves);
        }

        [Fact]
        public async Task DocumentSubscriptionsAreCopiedToTheFileOnce()
        {
            GamePhase johto = new(GameFlavor.HGSS, "Johto Starters", "HeartGold");
            GamePhase follows = new(GameFlavor.HGSS, "Route 32", "HG-TimeMove") { followsHunt = true };
            var shared = new DashboardConfig([johto, follows]) { RecentEncounterCount = 25 };
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService first = Service(pushes, subscriptionSaves, [], (shared, null));

            await first.InitAsync();
            await first.UpdateDashboardsAsync();
            AdminService second = Service([], subscriptionSaves, [], (shared, null), subscriptions: subscriptionSaves[0]);
            await second.InitAsync();

            DashboardConfig pushed = Assert.Single(pushes);
            Assert.Equal([johto, follows], pushed.GamePhases.OrderBy(p => p.phase));
            Assert.Equal(25, pushed.RecentEncounterCount);
            DashboardConfig saved = Assert.Single(subscriptionSaves);
            Assert.Equal([johto, follows], saved.GamePhases.OrderBy(p => p.phase));
            Assert.True(saved.GamePhases.Single(p => p.phase == "Route 32").followsHunt);
            Assert.Equal(25, saved.RecentEncounterCount);
        }

        [Fact]
        public async Task FileWinsOverTheDocumentSubscriptions()
        {
            GamePhase fromFile = new(GameFlavor.HGSS, "Johto Starters", "HeartGold");
            var shared = new DashboardConfig([new GamePhase(GameFlavor.RS, "Hoenn Starters", "Ruby")]) { RecentEncounterCount = 50 };
            var file = new DashboardConfig([fromFile]) { RecentEncounterCount = 25 };
            List<DashboardConfig> pushes = [];
            List<DashboardConfig> subscriptionSaves = [];
            AdminService service = Service(pushes, subscriptionSaves, [], (shared, null), subscriptions: file);

            await service.InitAsync();
            await service.UpdateDashboardsAsync();

            DashboardConfig pushed = Assert.Single(pushes);
            Assert.Equal([fromFile], pushed.GamePhases);
            Assert.Equal(25, pushed.RecentEncounterCount);
            Assert.Empty(subscriptionSaves);
        }

        [Fact]
        public async Task UnreadableFileIsNotRefilledFromTheDocument()
        {
            string folder = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string path = Path.Combine(folder, "subscriptions.json");
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(path, """{"gamePhases":[{"game":"HGSS","pha""");
                DashboardConfig unreadable = (await new SubscriptionsFile(path, NullLogger.Instance).LoadAsync())!;
                var shared = new DashboardConfig([new GamePhase(GameFlavor.HGSS, "Johto Starters", "HeartGold")]) { RecentEncounterCount = 25 };
                List<DashboardConfig> pushes = [];
                List<DashboardConfig> subscriptionSaves = [];
                AdminService service = Service(pushes, subscriptionSaves, [], (shared, null), subscriptions: unreadable);

                await service.InitAsync();
                await service.UpdateDashboardsAsync();

                DashboardConfig pushed = Assert.Single(pushes);
                Assert.Empty(pushed.GamePhases);
                Assert.Equal(10, pushed.RecentEncounterCount);
                Assert.Empty(subscriptionSaves);
            }
            finally
            {
                Directory.Delete(folder, true);
            }
        }

        [Fact]
        public async Task FirstStartCopiesBothFiles()
        {
            GamePhase johto = new(GameFlavor.HGSS, "Johto Starters", "HeartGold");
            var shared = new DashboardConfig([johto]) { RecentEncounterCount = 25 };
            var old = new Appearance { Default = new ThemeChoice { Theme = "sapphire" } };
            List<DashboardConfig> subscriptionSaves = [];
            List<Appearance> appearanceSaves = [];
            AdminService service = Service([], subscriptionSaves, appearanceSaves, (shared, old));

            await service.InitAsync();

            Assert.Equal([johto], Assert.Single(subscriptionSaves).GamePhases);
            AssertSameAppearance(old, Assert.Single(appearanceSaves));
        }

        private static AdminController Controller(AdminService service, RomInfoService roms)
            => new(service, null!, roms, Options.Create(new ApplicationSettings()));

        private static RomInfoService Roms(string folder)
            => new(Options.Create(new ApplicationSettings { ROMBaseDirectory = folder }), NullLogger<RomInfoService>.Instance);

        private static AdminService Service(
            List<DashboardConfig> pushes,
            List<DashboardConfig> subscriptionSaves,
            List<Appearance> appearanceSaves,
            (DashboardConfig Config, Appearance? Appearance)? shared = null,
            Appearance? file = null,
            DashboardConfig? subscriptions = null)
            => new(
                config => { pushes.Add(config); return Task.CompletedTask; },
                () => Task.FromResult(shared),
                () => Task.FromResult(subscriptions),
                config => { subscriptionSaves.Add(config); return Task.CompletedTask; },
                () => Task.FromResult(file),
                appearance => { appearanceSaves.Add(appearance); return Task.CompletedTask; },
                NullLogger.Instance);

        private static void AssertSameAppearance(Appearance expected, Appearance actual)
        {
            Assert.Equal(expected.DayStart, actual.DayStart);
            Assert.Equal(expected.NightStart, actual.NightStart);
            Assert.Equal(expected.Animations.Gradients, actual.Animations.Gradients);
            Assert.Equal(expected.Animations.Snow, actual.Animations.Snow);
            Assert.Equal(expected.Animations.Stars, actual.Animations.Stars);
            AssertSameChoice(expected.Default, actual.Default);
            Assert.Equal(expected.Windows.Keys.Order(), actual.Windows.Keys.Order());
            foreach ((string name, ThemeChoice choice) in expected.Windows)
            {
                AssertSameChoice(choice, actual.Windows[name]);
            }
        }

        private static void AssertSameChoice(ThemeChoice expected, ThemeChoice actual)
        {
            Assert.Equal(expected.Theme, actual.Theme);
            Assert.Equal(expected.Night, actual.Night);
        }

        private class RecordingLogger : ILogger
        {
            public List<(LogLevel Level, string Message, Exception? Exception)> Entries { get; } = new();

            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                Entries.Add((logLevel, formatter(state, exception), exception));
            }
        }
    }
}
