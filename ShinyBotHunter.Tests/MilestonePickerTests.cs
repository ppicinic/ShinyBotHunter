using MongoDB.Bson.Serialization;
using PKHeX.Core;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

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

        // Production's 20 phase documents as stored (read-only export), loaded as PhaseInfoService.InitAsync loads them.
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

        // UpdateMilestoneState's loop, copied verbatim from OrchestratorEvent.cs at e5c50cd. It is the FR-42 oracle; do not edit it.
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
            var phases = ProductionPhases(Metadata());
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
                        Assert.Equal(expected, OrchestratorEvent.IsPhaseComplete(phase.Pokemon, caught));
                        cases++;
                        complete += expected ? 1 : 0;
                    }
                }
            }
            Assert.True(cases > 40 && complete > 0 && complete < cases, $"{complete} complete in {cases} cases");
        }

        // FR-42: the 20 have no location, no ticked file and are not archived, so each is on every file, hunted where the bot stands.
        [Fact]
        public void Picker_ProductionPhases_ListedOnEveryFile()
        {
            var phases = ProductionPhases(Metadata());
            var versions = new[] { (GameFlavor.HGSS, Hgss, RomVersion.SoulSilver), (GameFlavor.RS, Rs, RomVersion.Sapphire) };

            foreach (var (game, milestones, version) in versions)
            {
                var stored = phases.Where(p => p.Game == game).ToList();
                var caught = new List<CaughtPokemon> { Caught("Pidgey", Pidgey, "pidgey") };

                var list = MilestonePicker.List(stored, milestones, version, File, caught);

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

            var list = MilestonePicker.List(hgss, null, null, File, []);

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
            Assert.Equal(["X"], MilestonePicker.List([Phase("X")], Hgss, RomVersion.SoulSilver, File, []).Select(e => e.Name));
            Assert.Empty(MilestonePicker.List([], Hgss, RomVersion.SoulSilver, File, []));
        }

        [Fact]
        public void Picker_GameFiles_TickedFileOnly_NoneTickedEveryFile()
        {
            var x = Phase("X");
            x.GameFiles = ["A"];
            PhaseInfo[] phases = [x, Phase("Y")];

            Assert.Equal(["X", "Y"], MilestonePicker.List(phases, null, null, "A", []).Select(e => e.Name));
            Assert.Equal(["Y"], MilestonePicker.List(phases, null, null, "B", []).Select(e => e.Name));
        }

        [Fact]
        public void Picker_Archived_LeftOut_TargetUnchanged()
        {
            var plain = Located("1-4 Route 30", "34-land", Row("Pidgey", Pidgey, 1));
            var archived = Located("1-4 Route 30", "34-land", Row("Pidgey", Pidgey, 1));
            archived.Archived = true;
            var pidgey = new PokemonData { Name = "Pidgey", Species = Pidgey, FormCode = "pidgey" };

            Assert.Single(MilestonePicker.List([plain], Hgss, RomVersion.SoulSilver, File, []));
            Assert.Empty(MilestonePicker.List([archived], Hgss, RomVersion.SoulSilver, File, []));
            Assert.True(PhaseTarget.IsPhaseTarget(MilestoneRows.Counted(plain, Hgss, RomVersion.SoulSilver), [], pidgey));
            Assert.True(PhaseTarget.IsPhaseTarget(MilestoneRows.Counted(archived, Hgss, RomVersion.SoulSilver), [], pidgey));
        }

        // E-5: the anchor set on the milestone, with or without a location, on every file.
        [Fact]
        public void Picker_Anchor_GeneratedAndSetOnTheMilestone()
        {
            var set = new MilestoneAnchor(new Anchor(34, 546, 300, 2, 0), Direction.Left);
            PhaseInfo[] phases = [Located("1-4 Route 30", "34-land"), Phase("X")];

            var before = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, []);
            phases = [PhaseInfoService.WithAnchor(phases[0], set), PhaseInfoService.WithAnchor(phases[1], set)];
            var after = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, []);
            var otherFile = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, "other.nds", []);

            Assert.Equal((Modality.Land, new Anchor(34, 556, 376, 4, 0), false), (before[0].Modality, before[0].Anchor, before[0].AnchorSet));
            Assert.Equal((null, false), (before[1].Anchor, before[1].AnchorSet));
            Assert.Equal((set.Anchor, true), (after[0].Anchor, after[0].AnchorSet));
            Assert.Equal(((Modality?)null, set.Anchor, true), (after[1].Modality, after[1].Anchor, after[1].AnchorSet));
            Assert.Equal(after, otherFile);
        }

        // FR-13 and spec default 6: a static location lists the data's anchor, not the set one, and its drop-down choice.
        [Fact]
        public void Picker_StaticLocation_DataAnchorAndChoice()
        {
            var set = new MilestoneAnchor(new Anchor(158, 5, 5, 0, 0), Direction.Left);
            PhaseInfo[] phases = [PhaseInfoService.WithAnchor(Located("Primo Slugma", "158-static-218"), set), Located("1-4 Route 30", "34-land")];

            var list = MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, []);

            var slugma = list.Single(e => e.Name == "Primo Slugma");
            Assert.Equal(((Modality?)Modality.Static, true, (Anchor?)new Anchor(158, 12, 12, 0, 0), false, (int?)null, (string?)"Slugma (Primo's egg)"),
                (slugma.Modality, slugma.Huntable, slugma.Anchor, slugma.AnchorSet, slugma.Tree, slugma.Choice));
            Assert.Null(list.Single(e => e.Name == "1-4 Route 30").Choice);
        }

        // E-13: with no tree chosen for the file, a headbutt entry has no anchor and no tree; no trainer ID is read.
        [Fact]
        public void List_HeadbuttMilestone_NoneChosen_NoAnchorNoTree()
        {
            PhaseInfo[] phases = [Located("2-3c Azalea Town Headbutt", "74-headbutt", Row("Heracross", 214, 1))];

            var entry = Assert.Single(MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, File, []));

            Assert.Equal(((Anchor?)null, false, (int?)null), (entry.Anchor, entry.AnchorSet, entry.Tree));
        }

        // E-12: the tree chosen for this file is in use there, and marked chosen, even one that gives nothing still wanted; another
        // file has none chosen.
        [Fact]
        public void List_HeadbuttMilestone_ChosenTreeForThisFileOnly()
        {
            const int heracross = 214;
            const uint ownersId = 2318286077;
            var azalea = Hgss[RomVersion.HeartGold].Single(m => m.Id == "74-headbutt");
            int useless = HeadbuttTrees.Options(azalea, ownersId, new HashSet<int> { heracross }).Last().Tree;
            PhaseInfo[] phases = [PhaseInfoService.WithTrees(Located("2-3c Azalea Town Headbutt", "74-headbutt", Row("Heracross", heracross, 1)),
                [new TreeChoice(File, useless)])];

            var chosen = Assert.Single(MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, File, []));
            var otherFile = Assert.Single(MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, "HG-Headbutt", []));

            Assert.Equal((azalea.Trees[useless].Anchor, true, (int?)useless), (chosen.Anchor, chosen.AnchorSet, chosen.Tree));
            Assert.Equal(((Anchor?)null, false, (int?)null), (otherFile.Anchor, otherFile.AnchorSet, otherFile.Tree));
        }

        // A choice whose tree has no stand any more lists that entry with no anchor, its Tree and AnchorSet true; the others are
        // listed as before.
        [Fact]
        public void List_HeadbuttMilestone_ChosenTreeWithNoStand_ListedWithNoAnchor()
        {
            var azalea = Hgss[RomVersion.HeartGold].Single(m => m.Id == "74-headbutt");
            int noStand = Enumerable.Range(0, azalea.Trees.Length + 1).First(i => !HeadbuttTrees.HasStand(azalea, i));
            PhaseInfo[] phases = [PhaseInfoService.WithTrees(Located("2-3c Azalea Town Headbutt", "74-headbutt"), [new TreeChoice(File, noStand)]),
                Located("1-4 Route 30", "34-land")];

            var list = MilestonePicker.List(phases, Hgss, RomVersion.HeartGold, File, []);

            Assert.Equal(2, list.Count);
            Assert.Equal(((Anchor?)null, true, (int?)noStand), (list[1].Anchor, list[1].AnchorSet, list[1].Tree));
            Assert.Equal(MilestonePicker.List([phases[1]], Hgss, RomVersion.HeartGold, File, []).Single(), list[0]);
        }

        [Fact]
        public void Picker_Complete_ByItsOwnAmounts()
        {
            PhaseInfo[] phases = [Located("1-4 Route 30", "34-land", Row("Pidgey", Pidgey, 1))];

            bool Complete(List<CaughtPokemon> caught) => MilestonePicker.List(phases, Hgss, RomVersion.SoulSilver, File, caught).Single().Complete;

            Assert.False(Complete([]));
            Assert.False(Complete([Caught("Pidgey", Pidgey, "pidgey", "Pokemon HeartGold")]));
            Assert.True(Complete([Caught("Pidgey", Pidgey, "pidgey")]));
        }

        [Fact]
        public void Picker_UnhuntableLocation_HuntableFalse()
        {
            var entry = Assert.Single(MilestonePicker.List([Located("Route 30 surf", "34-surf")], Hgss, RomVersion.SoulSilver, File, []));

            Assert.Equal((Modality.Surf, false), (entry.Modality, entry.Huntable));
        }

        [Fact]
        public void OffFile_Archived_Refused()
        {
            PhaseInfo archived = Phase("Route 30 Night");
            archived.Archived = true;

            Assert.Equal("Route 30 Night is archived.", BotService.OffFileRefusal(archived, File));
        }

        [Fact]
        public void OffFile_TickedForAnotherFile_Refused_TickedForThisOne_Accepted()
        {
            PhaseInfo ticked = Phase("Route 30 Night");
            ticked.GameFiles = ["other.nds"];

            Assert.Equal($"Route 30 Night is not ticked for {File}.", BotService.OffFileRefusal(ticked, File));
            ticked.GameFiles.Add(File);
            Assert.Null(BotService.OffFileRefusal(ticked, File));
        }

        // The owner's existing milestones have no ticks, so they are offered and hunted on every file; a name that is no saved
        // milestone is left to the checks after this one.
        [Fact]
        public void OffFile_NoTicks_AcceptedOnAnyFile()
        {
            Assert.Null(BotService.OffFileRefusal(Phase("Route 30 Night"), File));
            Assert.Null(BotService.OffFileRefusal(Phase("Route 30 Night"), "other.nds"));
            Assert.Null(BotService.OffFileRefusal(null, File));
        }

        [Fact]
        public void NoHuntYet_SurfRodsRockSmash_Refused()
        {
            var soulSilver = Hgss[RomVersion.SoulSilver];
            var sapphire = Rs[RomVersion.Sapphire];
            var refused = new[] { "34-surf", "34-oldrod", "34-goodrod", "34-superrod" }.Select(id => soulSilver.Single(m => m.Id == id))
                .Append(soulSilver.First(m => m.Modality == Modality.RockSmash))
                .Append(sapphire.First(m => m.Modality == Modality.Surf));

            Assert.All(refused, m => Assert.Equal($"{m.Name}: no hunt yet.", BotService.NoHuntYet(m)));
            Assert.Null(BotService.NoHuntYet(soulSilver.Single(m => m.Id == "34-land")));
            Assert.Null(BotService.NoHuntYet(soulSilver.First(m => m.Modality == Modality.Headbutt)));
            Assert.Null(BotService.NoHuntYet(sapphire.First(m => m.Modality == Modality.Land)));
            Assert.Null(BotService.NoHuntYet(null));
        }
    }
}
