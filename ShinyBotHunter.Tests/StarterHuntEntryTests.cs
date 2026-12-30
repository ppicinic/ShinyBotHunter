using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.StarterHunt;
using ShinyBotHunter.Controllers;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    public class StarterHuntEntryTests
    {
        private static readonly PokemonMetadataService Metadata = Seeded();

        // Milestone name -> its location, as PhaseInfoService would give them.
        private static readonly Dictionary<string, string> Locations = new()
        {
            ["Lake Verity - Turtwig"] = "334-static-387",
            ["Lake Verity - Chimchar"] = "334-static-390",
            ["Route 201 - Turtwig"] = "342-static-387",
            ["Route 201 - Piplup"] = "342-static-393",
            ["Route 202 grass"] = "999-land",
        };

        private static PokemonMetadataService Seeded()
        {
            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 387, PokemonName = "Turtwig", PokeApiName = "turtwig" });
            metadata.Seed(new PokemonMetadata { Id = 390, PokemonName = "Chimchar", PokeApiName = "chimchar" });
            metadata.Seed(new PokemonMetadata { Id = 393, PokemonName = "Piplup", PokeApiName = "piplup" });
            return metadata;
        }

        private static RomInfo Rom(RomVersion version) => version switch
        {
            RomVersion.Ruby => new RomInfo("ruby", @"D:\R\ruby.gba", ".gba", ConsoleType.GBA, GameFlavor.RS, "Pokemon Ruby", "AXVE", "POKEMON RUBY", "English", 2, RevisionSupport.Tested) { Version = version },
            RomVersion.Diamond => new RomInfo("diamond", @"D:\R\diamond.nds", ".nds", ConsoleType.DS, GameFlavor.DP, "Pokemon Diamond", "ADAE", "POKEMON D", "English", 5, RevisionSupport.Tested) { Version = version },
            _ => new RomInfo("platinum", @"D:\R\platinum.nds", ".nds", ConsoleType.DS, GameFlavor.Pt, "Pokemon Platinum", "CPUE", "POKEMON PL", "English", 1, RevisionSupport.Tested) { Version = version },
        };

        private static StarterHuntEntry From(RomVersion version, NewEventLegArguments box, string? huntMilestone = null)
        {
            RomInfo rom = Rom(version);
            GameFlavor flavor = rom.Flavor!.Value;
            GameProfile profile = flavor switch
            {
                GameFlavor.DP => DpptProfile.CreateDp(Metadata, new MapService(new Dictionary<int, Map>())),
                GameFlavor.Pt => DpptProfile.CreatePt(Metadata, new MapService(new Dictionary<int, Map>())),
                // The Ruby and Sapphire branch reads no profile.
                _ => null!,
            };
            box.GameName ??= rom.Handle;
            return MultiStarterHuntEvent.From(box, rom, huntMilestone, StarterHuntConfig.Load(StarterHuntConfig.PathFor(flavor)),
                name => Locations.GetValueOrDefault(name), profile, Metadata);
        }

        private static NewEventLegArguments DpptBox(string starter = "Turtwig") => new()
        {
            Starter = starter,
            PhaseName = "Free",
            TrainerName = "Lucas",
            RivalName = "Barry",
        };

        private static void AssertRefused(string sentence, Func<StarterHuntEntry> start)
        {
            var ex = Assert.Throws<ArgumentException>(() => start());
            Assert.Equal(sentence, ex.Message);
        }

        [Theory]
        [InlineData(RomVersion.Platinum, "Treecko", "Platinum has Turtwig, Chimchar and Piplup.")]
        [InlineData(RomVersion.Diamond, "Mudkip", "Diamond has Turtwig, Chimchar and Piplup.")]
        [InlineData(RomVersion.Ruby, "Turtwig", "Ruby has Treecko, Torchic and Mudkip.")]
        public void Starter_TheFlavorLacks_IsRefusedNamingItsThree(RomVersion version, string starter, string sentence)
        {
            AssertRefused(sentence, () => From(version, new NewEventLegArguments { Starter = starter }, "Starters"));
        }

        [Theory]
        [InlineData("PhaseName")]
        [InlineData("TrainerName")]
        [InlineData("TrainerGender")]
        [InlineData("RivalName")]
        public void RsEntry_WithANewField_IsRefused(string field)
        {
            var box = new NewEventLegArguments { Starter = "Mudkip" };
            typeof(NewEventLegArguments).GetProperty(field)!.SetValue(box, "Boy");

            AssertRefused("Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum.",
                () => From(RomVersion.Ruby, box, "Starters"));
        }

        [Fact]
        public void RsEntry_NoHuntMilestone_IsRefused()
        {
            AssertRefused("A milestone must be chosen for the shiny starter hunt.",
                () => From(RomVersion.Ruby, new NewEventLegArguments { Starter = "Mudkip" }));
        }

        [Fact]
        public void RsEntry_TakesTheHuntMilestone_WithNoNewFields()
        {
            StarterHuntEntry entry = From(RomVersion.Ruby, new NewEventLegArguments { Starter = "Mudkip", RecordingName = "Ruby Mudkip", RequireFemale = true }, "Starters");

            Assert.Equal(new StarterHuntEntry("ruby", "Mudkip", "Ruby Mudkip", true, "Starters"), entry);
        }

        [Fact]
        public void Dppt_NoTrainerName_IsRefused()
        {
            var box = DpptBox();
            box.TrainerName = "";

            AssertRefused("Every Diamond, Pearl or Platinum starter needs a trainer name.", () => From(RomVersion.Diamond, box));
        }

        [Fact]
        public void Dppt_NoRivalName_IsRefused()
        {
            var box = DpptBox();
            box.RivalName = null;

            AssertRefused("Every Diamond, Pearl or Platinum starter needs a rival name.", () => From(RomVersion.Platinum, box));
        }

        [Fact]
        public void Dppt_NoMilestone_IsRefused()
        {
            var box = DpptBox();
            box.PhaseName = " ";

            AssertRefused("Every Diamond, Pearl or Platinum starter needs a milestone.", () => From(RomVersion.Diamond, box));
        }

        [Theory]
        [InlineData("Barry123")]
        [InlineData("Ba-ry")]
        [InlineData("Bé")]
        [InlineData("Ba ry")]
        public void Dppt_BadTrainerName_IsRefused(string name)
        {
            var box = DpptBox();
            box.TrainerName = name;

            AssertRefused("TrainerName must be 1 to 7 letters or digits.", () => From(RomVersion.Platinum, box));
        }

        [Theory]
        [InlineData("Barry123")]
        [InlineData("Ba-ry")]
        [InlineData("Bé")]
        [InlineData("Ba ry")]
        public void Dppt_BadRivalName_IsRefused(string name)
        {
            var box = DpptBox();
            box.RivalName = name;

            AssertRefused("RivalName must be 1 to 7 letters or digits.", () => From(RomVersion.Platinum, box));
        }

        [Theory]
        [InlineData("boy")]
        [InlineData("Other")]
        public void Dppt_BadGender_IsRefused(string gender)
        {
            var box = DpptBox();
            box.TrainerGender = gender;

            AssertRefused("TrainerGender must be Boy or Girl.", () => From(RomVersion.Diamond, box));
        }

        [Theory]
        [InlineData(RomVersion.Diamond, "Turtwig", "Lake Verity - Chimchar", "That milestone is for Chimchar at Lake Verity.")]
        [InlineData(RomVersion.Platinum, "Piplup", "Route 201 - Turtwig", "That milestone is for Turtwig at Route 201.")]
        public void Dppt_MilestoneOfAnotherStarter_IsRefusedNamingItsStarterAndPlace(RomVersion version, string starter, string milestone, string sentence)
        {
            var box = DpptBox(starter);
            box.PhaseName = milestone;

            AssertRefused(sentence, () => From(version, box));
        }

        [Fact]
        public void Dppt_MilestoneAtAnyOtherPlace_IsRefused()
        {
            var box = DpptBox();
            box.PhaseName = "Route 202 grass";

            AssertRefused("That milestone is not at a Diamond, Pearl or Platinum starter's place.", () => From(RomVersion.Diamond, box));
        }

        [Theory]
        [InlineData(RomVersion.Diamond, "Turtwig", "Lake Verity - Turtwig")]
        [InlineData(RomVersion.Platinum, "Piplup", "Route 201 - Piplup")]
        public void Dppt_MilestoneAtItsOwnStartersPlace_IsAccepted(RomVersion version, string starter, string milestone)
        {
            var box = DpptBox(starter);
            box.PhaseName = milestone;

            Assert.Equal(milestone, From(version, box).PhaseName);
        }

        [Fact]
        public void Dppt_MilestoneWithNoLocation_IsAccepted()
        {
            Assert.Equal("Free", From(RomVersion.Platinum, DpptBox()).PhaseName);
        }

        [Fact]
        public void DpptEntry_CarriesItsFields()
        {
            var box = DpptBox("Chimchar");
            box.RivalName = "Rival7";

            StarterHuntEntry entry = From(RomVersion.Platinum, box, "Ignored");

            Assert.Equal(new StarterHuntEntry("platinum", "Chimchar", "platinum", false, "Free", "Lucas", "Boy", "Rival7"), entry);
        }

        [Fact]
        public void DpptEntry_KeepsAGirl()
        {
            var box = DpptBox();
            box.TrainerGender = "Girl";

            Assert.Equal("Girl", From(RomVersion.Diamond, box).TrainerGender);
        }

        // A ROM folder of hand-made headers, as RomInfoServiceTests builds them.
        private static void WriteGba(string dir, string fileName, string gameCode, byte revision)
        {
            byte[] rom = new byte[0x200];
            "POKEMON TEST"u8.ToArray().CopyTo(rom, 0xA0);
            System.Text.Encoding.ASCII.GetBytes(gameCode).CopyTo(rom, 0xAC);
            "01"u8.ToArray().CopyTo(rom, 0xB0);
            rom[0xB2] = 0x96;
            rom[0xBC] = revision;
            File.WriteAllBytes(Path.Combine(dir, fileName), rom);
        }

        private static void WriteNds(string dir, string fileName, string gameCode, byte revision)
        {
            byte[] rom = new byte[0x200];
            "POKEMON D\0\0\0"u8.ToArray().CopyTo(rom, 0x00);
            System.Text.Encoding.ASCII.GetBytes(gameCode).CopyTo(rom, 0x0C);
            "01"u8.ToArray().CopyTo(rom, 0x10);
            rom[0x1E] = revision;
            File.WriteAllBytes(Path.Combine(dir, fileName), rom);
        }

        private static async Task<ArgumentException> StartAsync(NewEventArguments args)
        {
            string dir = Path.Combine(Path.GetTempPath(), "sbh-starter-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                WriteGba(dir, "ruby.gba", "AXVE", 2);
                WriteNds(dir, "diamond.nds", "ADAE", 5);
                WriteNds(dir, "platinum.nds", "CPUE", 1);
                var settings = Options.Create(new ApplicationSettings
                {
                    ROMBaseDirectory = dir + Path.DirectorySeparatorChar,
                    MaxEmulators = new() { ["DS"] = 2, ["GBA"] = 2 },
                });
                var roms = new RomInfoService(settings, NullLogger<RomInfoService>.Instance);
                await roms.InitAsync();
                var profiles = new GameProfiles(RsProfile.Create(Metadata, new MapService(new Dictionary<int, Map>())), DpptProfile.CreateDp(Metadata, new MapService(new Dictionary<int, Map>())), DpptProfile.CreatePt(Metadata, new MapService(new Dictionary<int, Map>())));
                IServiceProvider provider = new ServiceCollection().AddSingleton(Metadata).AddSingleton(roms).AddSingleton(profiles).AddSingleton(settings).BuildServiceProvider();
                var service = new BotService(settings, null!, provider, null!, roms, profiles, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);

                return await Assert.ThrowsAnyAsync<ArgumentException>(() => new BotController(service).StartTopLevelAction(args));
            }
            finally
            {
                Directory.Delete(dir, recursive: true);
            }
        }

        [Fact]
        public async Task MixedQueue_IsA400()
        {
            var args = new NewEventArguments
            {
                EventName = "Shiny Starter Hunt",
                Mode = "DP",
                Legs = [DpptBox(), DpptBox()],
            };
            args.Legs[0].GameName = "diamond";
            args.Legs[1].GameName = "platinum";

            var ex = await StartAsync(args);

            Assert.Equal("One hunt takes its starters from one game: Ruby and Sapphire, Diamond and Pearl, or Platinum.", ex.Message);
        }

        [Fact]
        public async Task RsBoxWithATrainerName_IsA400()
        {
            var args = new NewEventArguments
            {
                EventName = "Shiny Starter Hunt",
                Mode = "RS",
                PhaseName = "Starters",
                Legs = [new NewEventLegArguments { GameName = "ruby", Starter = "Mudkip", TrainerName = "Brendan" }],
            };

            var ex = await StartAsync(args);

            Assert.Equal("Milestone per starter, trainer name, gender and rival name are for Diamond, Pearl and Platinum.", ex.Message);
        }
    }
}
