using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.Games.Dppt;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;
using ShinyBotHunter.Service.Pointers;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    // The keep decision, the encounter row, the party dump a failed read logs, and what is told on Discord. Shininess comes from PID, TID and SID:
    // with TID and SID 0, PID 0 is shiny and PID 0x12345678 is not.
    public class StarterHuntEventTests
    {
        private const uint ShinyPid = 0;
        private const uint PlainPid = 0x12345678;
        private const byte Male = 1;
        private const byte Female = 2;

        private static readonly LegalityResult Legal = new(true, "");
        private static readonly LegalityResult Illegal = new(false, "illegal");

        private static PokemonData Starter(uint pid, byte gender) => new() { Name = "Chimchar", PID = pid, Gender = gender };

        private static StarterHuntEntry Entry(bool requireFemale) => new("Platinum", "Chimchar", "Platinum (2)", requireFemale, "Route 201 - Chimchar");

        [Fact]
        public void ResetLine_NotShiny_IsAPlainReset()
        {
            Assert.Equal("", StarterHuntEvent.ResetLine(Starter(PlainPid, Male), Entry(requireFemale: true), Legal));
        }

        [Fact]
        public void ResetLine_ShinyMaleWithRequireFemale_IsTheLoudLine()
        {
            string? line = StarterHuntEvent.ResetLine(Starter(ShinyPid, Male), Entry(requireFemale: true), Legal);

            Assert.NotNull(line);
            Assert.Contains("!!!", line);
            Assert.Contains("not female", line);
        }

        [Fact]
        public void ResetLine_ShinyFemaleWithRequireFemale_IsKept()
        {
            Assert.Null(StarterHuntEvent.ResetLine(Starter(ShinyPid, Female), Entry(requireFemale: true), Legal));
        }

        [Fact]
        public void ResetLine_ShinyIllegal_Resets()
        {
            string? line = StarterHuntEvent.ResetLine(Starter(ShinyPid, Male), Entry(requireFemale: false), Illegal);

            Assert.NotNull(line);
            Assert.Contains("illegal", line);
        }

        [Fact]
        public void ResetLine_ShinyLegal_IsKept()
        {
            Assert.Null(StarterHuntEvent.ResetLine(Starter(ShinyPid, Male), Entry(requireFemale: false), Legal));
        }

        [Fact]
        public void EncounterRow_ShinyIllegal_IsMarked()
        {
            Assert.True(StarterHuntEvent.EncounterRow(Starter(ShinyPid, Male), GameFlavor.Pt, "Route 201 - Chimchar", Entry(false), Illegal).LegalityFailed);
        }

        [Fact]
        public void EncounterRow_NotShinyIllegal_IsNotMarked()
        {
            Assert.False(StarterHuntEvent.EncounterRow(Starter(PlainPid, Male), GameFlavor.Pt, "Route 201 - Chimchar", Entry(false), Illegal).LegalityFailed);
        }

        [Fact]
        public void EncounterRow_ShinyMaleRequireFemale_IsAShinyRow()
        {
            PokemonData starter = Starter(ShinyPid, Male);

            PersistPokemonData row = StarterHuntEvent.EncounterRow(starter, GameFlavor.Pt, "Route 201 - Chimchar", Entry(requireFemale: true), Legal);

            Assert.False(row.LegalityFailed);
            Assert.True(row.PokemonData.IsShiny);
            Assert.Same(starter, row.PokemonData);
            Assert.Equal(GameFlavor.Pt, row.Game);
            Assert.Equal("Route 201 - Chimchar", row.Phase);
            Assert.Equal("Platinum (2)", row.GameFileName);
        }

        [Fact]
        public async Task ReportReset_NotShiny_ResetsAndTellsNothing()
        {
            var told = new List<string>();

            bool reset = await StarterHuntEvent.ReportResetAsync(Starter(PlainPid, Male), Entry(requireFemale: true), Legal, s => { told.Add(s); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.True(reset);
            Assert.Empty(told);
        }

        [Fact]
        public async Task ReportReset_ShinyIllegal_ResetsAndTellsNothing()
        {
            var told = new List<string>();

            bool reset = await StarterHuntEvent.ReportResetAsync(Starter(ShinyPid, Male), Entry(requireFemale: false), Illegal, s => { told.Add(s); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.True(reset);
            Assert.Empty(told);
        }

        [Fact]
        public async Task ReportReset_ShinyIllegalMaleWithRequireFemale_ResetsAndTellsNothing()
        {
            var told = new List<string>();

            bool reset = await StarterHuntEvent.ReportResetAsync(Starter(ShinyPid, Male), Entry(requireFemale: true), Illegal, s => { told.Add(s); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.True(reset);
            Assert.Empty(told);
        }

        [Fact]
        public async Task ReportReset_ShinyMaleWithRequireFemale_TellsTheLoudLineWithoutThePrefix()
        {
            var told = new List<string>();
            PokemonData starter = Starter(ShinyPid, Male);

            bool reset = await StarterHuntEvent.ReportResetAsync(starter, Entry(requireFemale: true), Legal, s => { told.Add(s); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.True(reset);
            string sentence = Assert.Single(told);
            Assert.Equal($"[StarterHunt] {sentence}", StarterHuntEvent.ResetLine(starter, Entry(requireFemale: true), Legal));
            Assert.StartsWith("!!!", sentence);
            Assert.Contains("not female", sentence);
            Assert.Contains("PID 00000000", sentence);
        }

        [Fact]
        public async Task ReportReset_ShinyLegal_IsKeptAndTellsNothing()
        {
            var told = new List<string>();

            bool reset = await StarterHuntEvent.ReportResetAsync(Starter(ShinyPid, Male), Entry(requireFemale: false), Legal, s => { told.Add(s); return Task.CompletedTask; }, NullLogger.Instance);

            Assert.False(reset);
            Assert.Empty(told);
        }

        [Fact]
        public async Task ReportReset_TellThrows_StillResets()
        {
            bool reset = await StarterHuntEvent.ReportResetAsync(Starter(ShinyPid, Male), Entry(requireFemale: true), Legal, _ => throw new ChannelClosedException(), NullLogger.Instance);

            Assert.True(reset);
        }

        [Fact]
        public async Task AlertParked_SendsOneAlertNamingTheCopy()
        {
            var shiny = new PersistPokemonData { PokemonData = Starter(ShinyPid, Female), Phase = "Route 201 - Chimchar", GameFileName = "Pt-Shiny1" };
            var sent = new List<(PersistPokemonData Shiny, string Verb)>();

            await MultiStarterHuntEvent.AlertParkedAsync(shiny, "Pt-Shiny1", (p, verb) => { sent.Add((p, verb)); return Task.CompletedTask; }, NullLogger.Instance);

            var (alerted, verb) = Assert.Single(sent);
            Assert.Same(shiny, alerted);
            Assert.Contains("Pt-Shiny1", verb);
            Assert.Contains("Resume", verb);
        }

        [Fact]
        public async Task AlertParked_AlertThrows_DoesNotThrow()
        {
            var shiny = new PersistPokemonData { PokemonData = Starter(ShinyPid, Female), Phase = "Route 201 - Chimchar", GameFileName = "Pt-Shiny1" };

            await MultiStarterHuntEvent.AlertParkedAsync(shiny, "Pt-Shiny1", (_, _) => throw new ChannelClosedException(), NullLogger.Instance);
        }

        [Fact]
        public async Task DescribePartyMemory_PointerAnchor_ReadsThroughThePointer()
        {
            const uint block = 0x02200000;
            var memory = new FakeMemoryClient();
            memory.Place(DpptPointerService.Pt.Anchor, BitConverter.GetBytes(block));
            memory.Place((uint)(block + DpptPointerService.Pt.PartySize), [1]);
            memory.Place((uint)(block + DpptPointerService.Pt.PartySlots), [0xAB, 0xCD]);

            string dump = await StarterHuntEvent.DescribePartyMemoryAsync(memory, DpptPointerService.Pt);

            Assert.Equal($"count=1 slot0[0..31]=ABCD{new string('0', 60)}", dump);
        }

        [Fact]
        public async Task DescribePartyMemory_Absolute_ReadsTheAddress()
        {
            RsPointerService rs = RsPointerService.For("AXVE");
            var memory = new FakeMemoryClient();
            memory.Place((uint)(rs.Anchor + rs.PartySlots), [0xAB, 0xCD]);

            string dump = await StarterHuntEvent.DescribePartyMemoryAsync(memory, rs);

            Assert.Equal($"count=0 slot0[0..31]=ABCD{new string('0', 60)}", dump);
            Assert.Equal([((uint)(rs.Anchor + rs.PartySlots), 32)], memory.ByteReads);
            Assert.Empty(memory.PointerReads);
        }
    }
}
