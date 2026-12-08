using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Context;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Service;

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
                GameFlavor.DP => DpptProfile.CreateDp(Metadata),
                GameFlavor.Pt => DpptProfile.CreatePt(Metadata),
                // The Ruby and Sapphire branch reads no profile.
                _ => null!,
            };
            box.GameName ??= rom.Handle;
            return StarterHuntEntry.From(box, rom, huntMilestone, StarterHuntConfig.Load(StarterHuntConfig.PathFor(flavor)),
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
    }
}
