using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;

namespace ShinyBotHunter.Tests
{
    // A wrong offset does not throw: it returns believable garbage that is parsed and persisted, so these assert the
    // numbers the reader asks for.
    public class PokemonStateReaderTests
    {
        private sealed class StubParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => new PokemonData();
        }

        private sealed class NullParser : IPokemonParser
        {
            public PokemonData? Parse(byte[] raw) => null;
        }

        private sealed class StubBattleParser : IBattlePokemonParser
        {
            public BattlePokemon ParseBattlePokemon(byte[] data, PokemonData pokemon) => new BattlePokemon();
            public BattlePokemon? ParseBattlePokemon(byte[] data, List<PokemonData> pokemonState) => new BattlePokemon();
        }

        private static readonly HgssPointerService Addresses = new();

        private static readonly GameProfile Profile = new(
            GameFlavor.HGSS,
            new GameCapabilities(false, false, false, false, true, false, false, false),
            [0],
            (_, _) => Addresses,
            new StubParser(),
            battleParser: new StubBattleParser());

        private static PokemonStateReader BuildReader() => new();

        [Fact]
        public async Task PartyRead_UsesTheHgssMemoryMap()
        {
            FakeMemoryClient memory = new(partySize: 2);

            await BuildReader().GetPartyState(memory, Profile, Addresses);

            FakeMemoryClient.PartyRead read = Assert.IsType<FakeMemoryClient.PartyRead>(memory.LastPartyRead);
            Assert.Equal(0x21D4158u, read.Anchor);
            Assert.Equal(-0x23F44, read.CountOffset);
            Assert.Equal(-0x23F40, read.SlotsOffset);
            Assert.Equal(0xEC, read.SlotSize);
            Assert.Equal(0xEC, read.SlotStride);
            Assert.Equal(6, read.MaxSlots);
            // Gen 4 reaches the party through a pointer and stores it in its own structure; asking
            // the emulator to validate it any other way rejects every slot.
            Assert.Equal(PartyAddressing.Anchor, read.Addressing);
            Assert.Equal(PokemonScheme.Gen4, read.Scheme);
        }

        [Fact]
        public async Task PartyRead_ReturnsOneParsedPokemonPerBlock()
        {
            FakeMemoryClient memory = new(partySize: 3);

            var state = await BuildReader().GetPartyState(memory, Profile, Addresses);

            Assert.Equal(3, state.PartySize);
            Assert.NotNull(state.PartyPokemon[0]);
            Assert.NotNull(state.PartyPokemon[2]);
        }

        [Fact]
        public async Task BattleRead_ReadsTheFoeThroughAppSetup()
        {
            FakeMemoryClient memory = new(partySize: 1);
            // FieldSystem -> sub0 -> battle app -> BattleSetup, so every block of the chain read is Ok.
            memory.Place(0x21D4158, BitConverter.GetBytes(0x02100000u));
            memory.Place(0x02100000, BitConverter.GetBytes(0x02110000u));
            memory.Place(0x02110004, BitConverter.GetBytes(0x02120000u));
            memory.Place(0x02120018, BitConverter.GetBytes(0x02130000u));

            await HgssFieldSystemStateReader.GetPokemonBattleState(memory, Profile, Addresses, NullLogger.Instance);

            var read = Assert.Single(memory.ChainReads);
            Assert.Equal(0, read.RetryFrames);
            Assert.Equal(2, read.Blocks.Count);
            // Foe count, then the foe block, both from app.setup: AppSlots, SubApp, AppSetup, then the field.
            Assert.Equal(0x21D4158u, read.Blocks[0].Anchor);
            Assert.Equal([0x00, 0x04, 0x18, 0xC14], read.Blocks[0].Hops);
            Assert.Equal(1, read.Blocks[0].Length);
            Assert.Equal(0x21D4158u, read.Blocks[1].Anchor);
            Assert.Equal([0x00, 0x04, 0x18, 0xC18], read.Blocks[1].Hops);
            Assert.Equal(0xEC, read.Blocks[1].Length);
            // Nothing reads through the heap coincidence at FS + 0x6930.
            Assert.DoesNotContain(memory.PointerReads, r => r.Hops.Contains(0x6930));
        }

        [Fact]
        public async Task BattleRead_FoeNeverReadable_ReturnsNullAndWarnsNamingTheLastRead()
        {
            FakeMemoryClient memory = new(partySize: 1);
            RecordingLogger<PokemonStateReaderTests> logger = new();

            var state = await HgssFieldSystemStateReader.GetPokemonBattleState(memory, Profile, Addresses, logger);

            Assert.Null(state);
            var warning = Assert.Single(logger.Entries, e => e.Level == LogLevel.Warning);
            Assert.Contains("Foe block unreadable for 2 s: NullPointer at hop 0", warning.Message);
            Assert.InRange(memory.ChainReads.Count, 2, 21);
        }

        [Fact]
        public async Task BoxRead_DumpsEveryBoxInOneRead()
        {
            FakeMemoryClient memory = new(partySize: 0);

            await BuildReader().GetPokemonState(memory, Profile, Addresses);

            // 18 boxes of 4096 bytes, read as a single block rather than slot by slot.
            Assert.Contains(memory.ByteReads, r => r.Length == 18 * 4096);
            // The box base is the dereferenced anchor less 0x148D8; the fake anchor reads as 0.
            Assert.Contains(memory.ByteReads, r => r.Address == unchecked((uint)(0 - 0x148D8)));
            Assert.Contains(0x21D4158u, memory.UIntReads);
        }

        private static readonly GameProfile NeverParses = new(
            GameFlavor.HGSS,
            new GameCapabilities(false, false, false, false, true, false, false, false),
            [0],
            (_, _) => Addresses,
            new NullParser(),
            battleParser: new StubBattleParser());

        [Fact]
        public async Task BoxRead_SlotNeverParses_ThrowsPartyReadUnavailableNamingTheSlot()
        {
            FakeMemoryClient memory = new(partySize: 0);
            memory.Place(unchecked((uint)(0 - 0x148D8)), [1, 0, 0, 0]);

            var ex = await Assert.ThrowsAsync<PartyReadUnavailableException>(() => BuildReader().GetPokemonState(memory, NeverParses, Addresses));

            Assert.Equal("Box 1, slot 1 still read as no Pokemon after 2 s of re-reads.", ex.Message);
            Assert.InRange(memory.ByteReads.Count(r => r.Length == Addresses.BoxPokemonSize), 2, 21);
        }

        [Fact]
        public async Task BoxRead_CancelledDuringTheReRead_ThrowsOperationCanceled()
        {
            FakeMemoryClient memory = new(partySize: 0);
            memory.Place(unchecked((uint)(0 - 0x148D8)), [1, 0, 0, 0]);
            using CancellationTokenSource cts = new(TimeSpan.FromMilliseconds(200));
            Stopwatch elapsed = Stopwatch.StartNew();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => BuildReader().GetPokemonState(memory, NeverParses, Addresses, cts.Token));

            Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(1.5), $"took {elapsed.Elapsed}");
        }

        [Fact]
        public async Task BoxRead_WithoutCanReadBoxes_ThrowsNamingIt()
        {
            GameProfile noBoxes = new(
                GameFlavor.HGSS,
                new GameCapabilities(false, false, false, false, false, false, false, false),
                [0],
                (_, _) => Addresses,
                new StubParser(),
                battleParser: new StubBattleParser());
            FakeMemoryClient memory = new(partySize: 0);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => BuildReader().GetPokemonState(memory, noBoxes, Addresses));

            Assert.Contains("CanReadBoxes", ex.Message);
            Assert.Null(memory.LastPartyRead);
            Assert.Empty(memory.ByteReads);
        }
    }
}
