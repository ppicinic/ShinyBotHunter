using Microsoft.Extensions.DependencyInjection;
using PKHeX.Core;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using System.Text.Json;

namespace ShinyBotHunter.Tests
{
    public class DpptProfileTests
    {
        private static readonly PokemonMetadataService Metadata = new(null!);

        [Fact]
        public void Addresses_TestedRevision_ReturnsTheTable()
        {
            Assert.Same(DpptPointerService.Dp, DpptProfile.CreateDp(Metadata).Addresses(null, 5));
            Assert.Same(DpptPointerService.Pt, DpptProfile.CreatePt(Metadata).Addresses(null, 1));
        }

        [Fact]
        public void Addresses_OtherRevision_ThrowsNamingFlavorAndRevision()
        {
            var dp = Assert.Throws<NotSupportedException>(() => DpptProfile.CreateDp(Metadata).Addresses(null, 4));
            var pt = Assert.Throws<NotSupportedException>(() => DpptProfile.CreatePt(Metadata).Addresses(null, 0));

            Assert.Contains("DP revision 4", dp.Message);
            Assert.Contains("Pt revision 0", pt.Message);
        }

        [Fact]
        public void Profiles_DeclareTheStarterHuntOnly_WithTheGen4Parser()
        {
            var starterHuntOnly = new GameCapabilities(
                HasOverworldNavigation: false,
                HasWildEncounters: false,
                HasTraining: false,
                HasEggs: false,
                CanReadBoxes: false,
                HasSoftResetStarterHunt: true,
                HasShinyStarterHunt: false,
                HasWishmakerJirachi: false);

            GameProfile dp = DpptProfile.CreateDp(Metadata);
            GameProfile pt = DpptProfile.CreatePt(Metadata);

            Assert.Equal(GameFlavor.DP, dp.Flavor);
            Assert.Equal(GameFlavor.Pt, pt.Flavor);
            Assert.Equal(starterHuntOnly, dp.Capabilities);
            Assert.Equal(starterHuntOnly, pt.Capabilities);
            Assert.IsType<HgssPokemonParser>(dp.Parser);
            Assert.IsType<HgssPokemonParser>(pt.Parser);
        }

        [Fact]
        public void Profiles_HaveStarterHuntSteps()
        {
            var entry = new StarterHuntEntry("copy", "Turtwig", "copy", false, "phase", "Spike", "Boy", "Barry");
            foreach (GameProfile profile in new[] { DpptProfile.CreateDp(Metadata), DpptProfile.CreatePt(Metadata) })
            {
                Assert.IsType<DpptStarterHuntSteps>(profile.CreateStarterHuntSteps!(new ServiceCollection().AddLogging().BuildServiceProvider(), new FakeBot(Task.CompletedTask, profile), entry, new StarterHuntConfig()));
            }
        }

        [Fact]
        public void Profiles_ExposeTheStaticEntriesAsMilestones()
        {
            GameProfile dp = DpptProfile.CreateDp(Metadata);
            GameProfile pt = DpptProfile.CreatePt(Metadata);

            Assert.Equal([RomVersion.Diamond, RomVersion.Pearl], dp.Milestones!.Keys.Order());
            Assert.Equal([RomVersion.Platinum], pt.Milestones!.Keys);
            Assert.All(dp.Milestones.Values, m => Assert.Equal(
                ["Lake Verity - Turtwig", "Lake Verity - Chimchar", "Lake Verity - Piplup"], m.Select(x => x.Name)));
            Assert.Equal(["Route 201 - Turtwig", "Route 201 - Chimchar", "Route 201 - Piplup"], pt.Milestones[RomVersion.Platinum].Select(x => x.Name));

            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 390, PokemonName = "Chimchar", PokeApiName = "chimchar", HasFemaleForm = false });
            var row = Assert.Single(PhaseInfoService.Seed(dp.Milestones, "334-static-390", [RomVersion.Diamond, RomVersion.Pearl], GoalPreset.None, metadata));

            Assert.Equal(390, row.Entry.Species);
            Assert.Null(row.Version);
        }

        [Theory]
        [InlineData("DP", "dp-party-slot1.bin", 0xB9D06DB8u)]
        [InlineData("Pt", "pt-party-slot1.bin", 0x1E87716Cu)]
        public void PartyBlock_ParsesToTheSpeciesAndPersonalityReadAtCapture(string flavor, string file, uint pid)
        {
            // Party slot 1 as read from memory with Turtwig out in the first battle (research doc, "Sweeps and replays
            // for the macros (T5)").
            var metadata = new PokemonMetadataService(null!);
            metadata.Seed(new PokemonMetadata { Id = 387, PokemonName = "Turtwig", PokeApiName = "turtwig" });
            GameProfile profile = flavor == "DP" ? DpptProfile.CreateDp(metadata) : DpptProfile.CreatePt(metadata);
            byte[] raw = File.ReadAllBytes(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", file));

            var parsed = profile.Parser.Parse(raw);

            Assert.NotNull(parsed);
            Assert.False(parsed.IsCorrupt);
            Assert.Equal(387, parsed.Species);
            Assert.Equal(pid, parsed.PID);
        }

        [Theory]
        [InlineData("DP", "Turtwig")]
        [InlineData("DP", "Chimchar")]
        [InlineData("DP", "Piplup")]
        [InlineData("Pt", "Turtwig")]
        [InlineData("Pt", "Chimchar")]
        [InlineData("Pt", "Piplup")]
        public void ShippedMilestones_NameTheirEntrysSpecies_AndResolveToIt(string flavor, string file)
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant() });
            }
            var phase = JsonSerializer.Deserialize<PhaseInfo>(File.ReadAllText(Path.Combine(RepoPaths.AppProject, "Phases", flavor, file + ".json")))!;
            PhaseInfoService.Normalize(phase, metadata);
            GameProfile profile = flavor == "DP" ? DpptProfile.CreateDp(Metadata) : DpptProfile.CreatePt(Metadata);

            Assert.Equal(flavor, phase.GameName);
            var row = Assert.Single(phase.Pokemon);
            Assert.Equal(1, row.Amount);
            foreach (var version in profile.Milestones!.Keys)
            {
                var milestone = PhaseTarget.FindMilestone(profile.Milestones, version, phase.Location);

                Assert.NotNull(milestone);
                Assert.Equal(phase.Name, milestone.Static!.Name);
                Assert.Equal(row.SpeciesId, milestone.Static.Species);
            }
        }
    }
}
