using MongoDB.Bson.Serialization;
using PKHeX.Core;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class MilestonePickerTests
    {
        private const string File = "Pokemon SoulSilver";
        private const int Pidgey = 16;

        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Hgss =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "HGSS"));
        private static readonly IReadOnlyDictionary<RomVersion, IReadOnlyList<Milestone>> Rs =
            MilestoneFile.Load(Path.Combine(RepoPaths.AppProject, "Data", "RS"));

        private static PokemonMetadataService Metadata()
        {
            var metadata = new PokemonMetadataService(null!);
            for (ushort id = 1; id <= 493; id++)
            {
                string name = SpeciesName.GetSpeciesName(id, (int)LanguageID.English);
                metadata.Seed(new PokemonMetadata { Id = id, PokemonName = name, PokeApiName = name.ToLowerInvariant() });
            }
            return metadata;
        }

        // Production's 20 phase documents as stored (read-only export), loaded as PhaseInfoService.InitAsync does.
        private static List<PhaseInfo> ProductionPhases(PokemonMetadataService metadata)
        {
            var phases = BsonSerializer.Deserialize<List<PhaseInfo>>(
                System.IO.File.ReadAllText(Path.Combine(RepoPaths.Root, "ShinyBotHunter.Tests", "Fixtures", "production-phases.json")));
            phases.ForEach(p => PhaseInfoService.Normalize(p, metadata));
            return phases;
        }

        // TID 0, SID 0 and PID 0 give shiny value 0, so a Pokemon made here is shiny.
        private static CaughtPokemon Caught(string name, int species, string formCode, string gameFileName = File)
            => new() { Pokemon = new PokemonData { Name = name, Species = (ushort)species, FormCode = formCode }, Phase = "phase", GameFileName = gameFileName };

        private static PhaseInfo Phase(string name) => new() { Name = name, Pokemon = [] };

        private static PhaseInfo Located(string name, string location, params PhasePokemonInfo[] rows) => new() { Name = name, Location = location, Pokemon = [.. rows] };

        private static PhasePokemonInfo Row(string name, int species, int amount)
            => new() { Name = name, SpeciesId = species, Amount = amount, FormCode = name.ToLowerInvariant() };

        // UpdateMilestoneState's loop, copied verbatim from OrchestratorEvent.cs at e5c50cd as the oracle; do not edit.
        private static bool MainIsComplete(PhaseInfo phaseInfo, List<CaughtPokemon> caughtPokemon)
        {
            bool complete = true;
            if (phaseInfo is not null)
            {
                foreach (var targetPokemon in phaseInfo.Pokemon)
                {
                    if (targetPokemon.RequireSpecificForm)
                    {
                        if (caughtPokemon.Where(x => x.Pokemon.IsShiny && x.Pokemon.FormCode == targetPokemon.FormCode).Count() < targetPokemon.Amount)
                        {
                            complete = false;
                        }
                    }
                    else
                    {
                        if (caughtPokemon.Where(x => x.Pokemon.IsShiny && x.Pokemon.Name == targetPokemon.Name).Count() < targetPokemon.Amount)
                        {
                            complete = false;
                        }
                    }
                }
            }
            return complete;
        }

        [Fact]
        public void ProductionPhases_SameCompletionAsMain()
        {
            var metadata = Metadata();
            var phases = ProductionPhases(metadata);
            int cases = 0, complete = 0;

            Assert.Equal(20, phases.Count);
            foreach (var phase in phases)
            {
                foreach (var entry in phase.Pokemon.DefaultIfEmpty())
                {
                    foreach (int caughtCount in new[] { 0, (entry?.Amount ?? 0) - 1, entry?.Amount ?? 0 }.Where(n => n >= 0).Distinct())
                    {
                        // Every row caught to caughtCount, so a phase is complete only when each of its rows is.
                        var caught = phase.Pokemon.SelectMany(p => Enumerable.Range(0, Math.Min(caughtCount, p.Amount)).Select(_ => Caught(p.Name, p.SpeciesId, p.FormCode))).ToList();

                        bool expected = MainIsComplete(phase, caught);
                        Assert.Equal(expected, MilestoneRows.IsPhaseComplete(phase, phase.Pokemon, caught, metadata));
                        cases++;
                        complete += expected ? 1 : 0;
                    }
                }
            }
            Assert.True(cases > 40 && complete > 0 && complete < cases, $"{complete} complete in {cases} cases");
        }

        // No location, no ticked file and not archived: each of the 20 is on every file, hunted where the bot stands.
        [Fact]
        public void Picker_ProductionPhases_ListedOnEveryFile()
        {
            var phases = ProductionPhases(Metadata());
            var versions = new[] { (GameFlavor.HGSS, Hgss, RomVersion.SoulSilver), (GameFlavor.RS, Rs, RomVersion.Sapphire) };

            foreach (var (game, milestones, version) in versions)
            {
                var stored = phases.Where(p => p.Game == game).ToList();
                var caught = new List<CaughtPokemon> { Caught("Pidgey", Pidgey, "pidgey") };

                var list = MilestonePicker.List(stored, milestones, version, File, caught, Metadata());

                Assert.Equal(stored.Select(p => p.Name).Order(), list.Select(e => e.Name).Order());
                Assert.All(list, e =>
                {
                    Assert.Equal((null, true, null, false), (e.Modality, e.Huntable, e.Anchor, e.AnchorSet));
                    Assert.Equal(MainIsComplete(stored.Single(p => p.Name == e.Name), caught), e.Complete);
                });
            }
            Assert.Equal(20, phases.Count);
        }

        [Fact]
        public void Picker_ProductionNamesInTheOwnersOrder()
        {
            var hgss = ProductionPhases(Metadata()).Where(p => p.Game == GameFlavor.HGSS).Reverse().ToList();

            var list = MilestonePicker.List(hgss, null, null, File, [], Metadata());

            Assert.Equal(
            [
                "0c Training", "1-1 Starters", "1-2 Route 29", "1-2c Route 29", "1-3 Route 46", "1-3b Route 46", "1-4 Route 30",
                "1-4b Route 30", "1-4c Route 30", "1-6 Dark Cave", "1-6b Dark Cave", "1-8 Route 32", "1-8b Route 32", "1-9 Sprout Tower",
                "1-10 Ruins of Alph", "2-1c Togepi", "2-2c Slowpoke Well", "2-3c Azalea Town Headbutt"
            ], list.Select(e => e.Name));
        }

        [Fact]
        public void Picker_GeneratedMilestonesNeverListed()
        {
            Assert.Equal(["X"], MilestonePicker.List([Phase("X")], Hgss, RomVersion.SoulSilver, File, [], Metadata()).Select(e => e.Name));
            Assert.Empty(MilestonePicker.List([], Hgss, RomVersion.SoulSilver, File, [], Metadata()));
        }

        [Fact]
        public void Picker_GameFiles_TickedFileOnly_NoneTickedEveryFile()
        {
            var x = Phase("X");
            x.GameFiles = ["A"];
            PhaseInfo[] phases = [x, Phase("Y")];

            Assert.Equal(["X", "Y"], MilestonePicker.List(phases, null, null, "A", [], Metadata()).Select(e => e.Name));
            Assert.Equal(["Y"], MilestonePicker.List(phases, null, null, "B", [], Metadata()).Select(e => e.Name));
        }

        [Fact]
        public void Picker_Archived_LeftOut_TargetUnchanged()
        {
            var plain = Located("1-4 Route 30", "34-land", Row("Pidgey", Pidgey, 1));
            var archived = Located("1-4 Route 30", "34-land", Row("Pidgey", Pidgey, 1));
            archived.Archived = true;
            var pidgey = new PokemonData { Name = "Pidgey", Species = Pidgey, FormCode = "pidgey" };

            Assert.Single(MilestonePicker.List([plain], Hgss, RomVersion.SoulSilver, File, [], Metadata()));
            Assert.Empty(MilestonePicker.List([archived], Hgss, RomVersion.SoulSilver, File, [], Metadata()));
            Assert.True(MilestoneRows.IsTarget(plain, MilestoneRows.Counted(plain, Hgss, RomVersion.SoulSilver), [], pidgey, Metadata()));
            Assert.True(MilestoneRows.IsTarget(archived, MilestoneRows.Counted(archived, Hgss, RomVersion.SoulSilver), [], pidgey, Metadata()));
        }

        [Fact]
        public void Picker_Anchor_GeneratedAndSetOnTheMilestone()
        {
            var set = new MilestoneAnchor(new Anchor(34, 546, 300, 2, 0), Direction.Left);
            PhaseInfo[] phases = [Located("1-4 Route 30", "34-land"), Phase("X")];

            var before = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, [], Metadata());
            phases = [PhaseInfoService.WithAnchor(phases[0], set), PhaseInfoService.WithAnchor(phases[1], set)];
            var after = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, [], Metadata());
            var otherFile = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, "other.nds", [], Metadata());

            Assert.Equal((Modality.Land, new Anchor(34, 556, 376, 4, 0), false), (before[0].Modality, before[0].Anchor, before[0].AnchorSet));
            Assert.Equal((null, false), (before[1].Anchor, before[1].AnchorSet));
            Assert.Equal((set.Anchor, true), (after[0].Anchor, after[0].AnchorSet));
            Assert.Equal(((Modality?)null, set.Anchor, true), (after[1].Modality, after[1].Anchor, after[1].AnchorSet));
            Assert.Equal(after, otherFile);
        }

        [Fact]
        public void Picker_StaticLocation_DataAnchorAndChoice()
        {
            var set = new MilestoneAnchor(new Anchor(158, 5, 5, 0, 0), Direction.Left);
            PhaseInfo[] phases = [PhaseInfoService.WithAnchor(Located("Primo Slugma", "158-static-218"), set), Located("1-4 Route 30", "34-land")];

            var list = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, [], Metadata());

            var slugma = list.Single(e => e.Name == "Primo Slugma");
            Assert.Equal(((Modality?)Modality.Static, true, (Anchor?)new Anchor(158, 12, 12, 0, 0), false, (int?)null, (string?)"Slugma (Primo's egg)"),
                (slugma.Modality, slugma.Huntable, slugma.Anchor, slugma.AnchorSet, slugma.Tree, slugma.Choice));
            Assert.Null(list.Single(e => e.Name == "1-4 Route 30").Choice);
        }

        [Fact]
        public void List_HeadbuttMilestone_NoneChosen_NoAnchorNoTree()
        {
            PhaseInfo[] phases = [Located("2-3c Azalea Town Headbutt", "74-headbutt", Row("Heracross", 214, 1))];

            var entry = Assert.Single(MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, File, [], Metadata()));

            Assert.Equal(((Anchor?)null, false, (int?)null), (entry.Anchor, entry.AnchorSet, entry.Tree));
        }

        // Marked chosen even when the tree gives nothing still wanted; another file has none chosen.
        [Fact]
        public void List_HeadbuttMilestone_ChosenTreeForThisFileOnly()
        {
            const int heracross = 214;
            const uint ownersId = 2318286077;
            var azalea = Hgss[RomVersion.HeartGold].Single(m => m.Id == "74-headbutt");
            int useless = HeadbuttTrees.Options(azalea, ownersId, new HashSet<int> { heracross }).Last().Tree;
            PhaseInfo[] phases = [PhaseInfoService.WithTrees(Located("2-3c Azalea Town Headbutt", "74-headbutt", Row("Heracross", heracross, 1)),
                [new TreeChoice(File, useless)])];

            var chosen = Assert.Single(MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, File, [], Metadata()));
            var otherFile = Assert.Single(MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, "HG-Headbutt", [], Metadata()));

            Assert.Equal((azalea.Trees[useless].Anchor, true, (int?)useless), (chosen.Anchor, chosen.AnchorSet, chosen.Tree));
            Assert.Equal(((Anchor?)null, false, (int?)null), (otherFile.Anchor, otherFile.AnchorSet, otherFile.Tree));
        }

        [Fact]
        public void List_HeadbuttMilestone_ChosenTreeWithNoStand_ListedWithNoAnchor()
        {
            var azalea = Hgss[RomVersion.HeartGold].Single(m => m.Id == "74-headbutt");
            int noStand = Enumerable.Range(0, azalea.Trees.Length + 1).First(i => !HeadbuttTrees.HasStand(azalea, i));
            PhaseInfo[] phases = [PhaseInfoService.WithTrees(Located("2-3c Azalea Town Headbutt", "74-headbutt"), [new TreeChoice(File, noStand)]),
                Located("1-4 Route 30", "34-land")];

            var list = MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, File, [], Metadata());

            Assert.Equal(2, list.Count);
            Assert.Equal(((Anchor?)null, true, (int?)noStand), (list[1].Anchor, list[1].AnchorSet, list[1].Tree));
            Assert.Equal(MilestonePicker.List([phases[1]], Hgss, RomVersion.HeartGold, File, [], Metadata()).Single(), list[0]);
        }

        [Fact]
        public void Picker_Complete_ByItsOwnAmounts()
        {
            PhaseInfo[] phases = [Located("1-4 Route 30", "34-land", Row("Pidgey", Pidgey, 1))];

            bool Complete(List<CaughtPokemon> caught) => MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, caught, Metadata()).Single().Complete;

            Assert.False(Complete([]));
            Assert.False(Complete([Caught("Pidgey", Pidgey, "pidgey", "Pokemon HeartGold")]));
            Assert.True(Complete([Caught("Pidgey", Pidgey, "pidgey")]));
        }

        [Fact]
        public void Picker_UnhuntableLocation_HuntableFalse()
        {
            var entry = Assert.Single(MilestonePicker.List([Located("Route 30 surf", "34-surf")], Hgss, RomVersion.SoulSilver, File, [], Metadata()));

            Assert.Equal((Modality.Surf, false), (entry.Modality, entry.Huntable));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Picker_RodLocation_HuntableByTheCapability(bool fishing)
        {
            var entry = Assert.Single(MilestonePicker.List([Located("Route 32 Old Rod", "36-oldrod")], Hgss, RomVersion.SoulSilver, File, [], Metadata(), fishing));

            Assert.Equal((Modality.OldRod, fishing), (entry.Modality, entry.Huntable));
        }

        [Fact]
        public void OffFile_Archived_Refused()
        {
            PhaseInfo archived = Phase("Route 30 Night");
            archived.Archived = true;

            Assert.Equal("Route 30 Night is archived.", PhaseInfoService.OffFileRefusal(archived, File));
        }

        [Fact]
        public void OffFile_TickedForAnotherFile_Refused_TickedForThisOne_Accepted()
        {
            PhaseInfo ticked = Phase("Route 30 Night");
            ticked.GameFiles = ["other.nds"];

            Assert.Equal($"Route 30 Night is not ticked for {File}.", PhaseInfoService.OffFileRefusal(ticked, File));
            ticked.GameFiles.Add(File);
            Assert.Null(PhaseInfoService.OffFileRefusal(ticked, File));
        }

        // The owner's existing milestones have no ticks, so they are offered and hunted on every file;
        // a name that is no saved milestone is left to the checks after this one.
        [Fact]
        public void OffFile_NoTicks_AcceptedOnAnyFile()
        {
            Assert.Null(PhaseInfoService.OffFileRefusal(Phase("Route 30 Night"), File));
            Assert.Null(PhaseInfoService.OffFileRefusal(Phase("Route 30 Night"), "other.nds"));
            Assert.Null(PhaseInfoService.OffFileRefusal(null, File));
        }

        [Fact]
        public void NoHuntYet_RodsByTheCapability()
        {
            var soulSilver = Hgss[RomVersion.SoulSilver];
            var sapphire = Rs[RomVersion.Sapphire];
            Modality[] rodKinds = [Modality.OldRod, Modality.GoodRod, Modality.SuperRod];
            var hgssRods = rodKinds.Select(rod => soulSilver.First(m => m.Modality == rod)).ToList();
            var rsRods = rodKinds.Select(rod => sapphire.First(m => m.Modality == rod)).ToList();
            var surfAndSmash = new[] { soulSilver, sapphire }.SelectMany(game => new[] { Modality.Surf, Modality.RockSmash }.Select(kind => game.First(m => m.Modality == kind))).ToList();

            Assert.All(hgssRods, m => Assert.Null(Milestone.NoHuntYet(m, fishing: true)));
            Assert.All(rsRods.Concat(surfAndSmash), m => Assert.Equal($"{m.Name}: no hunt yet.", Milestone.NoHuntYet(m, fishing: false)));
            Assert.All(surfAndSmash, m => Assert.Equal($"{m.Name}: no hunt yet.", Milestone.NoHuntYet(m, fishing: true)));
            Assert.Null(Milestone.NoHuntYet(soulSilver.Single(m => m.Id == "34-land"), fishing: false));
            Assert.Null(Milestone.NoHuntYet(soulSilver.First(m => m.Modality == Modality.Headbutt), fishing: false));
            Assert.Null(Milestone.NoHuntYet(sapphire.First(m => m.Modality == Modality.Land), fishing: false));
            Assert.Null(Milestone.NoHuntYet(null, fishing: false));
        }
    }
}
