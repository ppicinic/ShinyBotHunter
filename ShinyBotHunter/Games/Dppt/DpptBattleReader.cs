using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Dppt
{
    public static class DpptBattleReader
    {
        private const int BattlerSize = 0xC0;
        private const int PartyCountOffset = 0x04;
        private const int PartySlotsOffset = 0x08;
        private const int WildSlotOffset = 0x04;
        private const int SearchStartOffset = 0x08;
        private const int ExpShare = 216;

        private static readonly int[] BattlersHops = [0x00, 0x04, 0x1C, 0x30, 0x2D40];

        // The battle's own copy, in the party's order after a switch too: the save's is stale until the battle and the evolution have closed.
        private static readonly int[] BattlePartyHops = [0x00, 0x04, 0x1C, 0x68, 0x00];

        private static readonly int[] ExperienceBitsHops = [0x00, 0x04, 0x1C, 0x30, 0xA4];
        private static readonly int[] OfferedMoveHops = [0x00, 0x04, 0x1C, 0x30, 0x178, 0x40];
        private static readonly int[] EvolvingPokemonHops = [0x00, 0x04, 0x18, 0x198, 0x28, 0x00];
        private static readonly int[] EvolutionMoveHops = [0x00, 0x04, 0x18, 0x198, 0x6C];

        private static readonly Gen4BattlePokemonParser BattlerParser = new();

        public static Task<PokemonBattleState> ReadStateAsync(IBot bot, DpptPointerService addresses, TimeSpan window, CancellationToken ct)
        {
            return ReadUntilUsableAsync(bot, "the battle state",
            [
                ("the battlers", new(addresses.FieldSystem, BattlersHops, 2 * BattlerSize)),
                BattleParty(addresses),
                ("the wild Pokémon", new(addresses.FieldSystem, addresses.WildPartyHops, WildSlotOffset + addresses.PartyPokemonSize)),
            ], blocks => State(bot, addresses, blocks), window, ct);
        }

        public static Task<(PokemonData Learner, int Move)> ReadBattleLearnerAsync(IBot bot, DpptPointerService addresses, TimeSpan window, CancellationToken ct)
        {
            return ReadUntilUsableAsync(bot, "the battle's learner",
            [
                ("the experience bits", new(addresses.FieldSystem, ExperienceBitsHops, 4)),
                ("the offered move", new(addresses.FieldSystem, OfferedMoveHops, SearchStartOffset + 4)),
                BattleParty(addresses),
            ], blocks => BattleLearner(bot, addresses, blocks), window, ct);
        }

        public static Task<(PokemonData Learner, int Move)> ReadEvolutionLearnerAsync(IBot bot, DpptPointerService addresses, TimeSpan window, CancellationToken ct)
        {
            return ReadUntilUsableAsync<(PokemonData Learner, int Move)>(bot, "the evolution's learner",
            [
                ("the evolving Pokémon", new(addresses.FieldSystem, EvolvingPokemonHops, addresses.PartyPokemonSize)),
                ("the evolution's offered move", new(addresses.FieldSystem, EvolutionMoveHops, 2)),
            ], blocks =>
            {
                PokemonData learner = bot.Profile.Parser.Parse(blocks[0])!;
                return ((learner, BitConverter.ToUInt16(blocks[1])), learner.IsCorrupt ? "the evolving Pokémon failed its checksum" : null);
            }, window, ct);
        }

        private static (string Name, ChainBlockRequest Request) BattleParty(DpptPointerService addresses) =>
            ("the battle's party", new(addresses.FieldSystem, BattlePartyHops, PartySlotsOffset + PokemonStateReader.MaxPartySize * addresses.PartyPokemonSize));

        private static (PokemonBattleState Value, string? Unusable) State(IBot bot, DpptPointerService addresses, byte[][] blocks)
        {
            (List<PokemonData> party, string? unusable) = Party(bot, addresses, blocks[1]);
            if (unusable is not null) return (null!, unusable);
            PokemonData wild = bot.Profile.Parser.Parse(blocks[2][WildSlotOffset..])!;
            if (wild.IsCorrupt) return (null!, "the wild Pokémon failed its checksum");
            BattlePokemon? active = BattlerParser.ParseBattlePokemon(blocks[0][..BattlerSize], party);
            if (active is null) return (null!, "battler 0 is not in the battle's party");
            return (new PokemonBattleState
            {
                ActivePokemon = active,
                EnemyPokemon = BattlerParser.ParseBattlePokemon(blocks[0][BattlerSize..], wild),
                PartyPokemon = party,
            }, null);
        }

        private static ((PokemonData Learner, int Move) Value, string? Unusable) BattleLearner(IBot bot, DpptPointerService addresses, byte[][] blocks)
        {
            (List<PokemonData> party, string? unusable) = Party(bot, addresses, blocks[2]);
            if (unusable is not null) return (default, unusable);
            uint bits = BitConverter.ToUInt32(blocks[0]);
            uint start = BitConverter.ToUInt32(blocks[1], SearchStartOffset);
            // The game's own order: a Pokémon that fought has its bit, one that only holds the Exp. Share has none.
            for (uint slot = start; slot < party.Count; slot++)
            {
                PokemonData pokemon = party[(int)slot];
                if (((bits >> (int)slot) & 1) == 1 || pokemon.HeldItem == ExpShare) return ((pokemon, BitConverter.ToInt32(blocks[1])), null);
            }
            return (default, $"no learner from slot {start + 1} on, with the experience bits 0x{bits:X}");
        }

        private static (List<PokemonData> Party, string? Unusable) Party(IBot bot, DpptPointerService addresses, byte[] block)
        {
            List<PokemonData> party = [];
            uint count = BitConverter.ToUInt32(block, PartyCountOffset);
            if (count is < 1 or > PokemonStateReader.MaxPartySize) return (party, $"the battle's party count reads {count}");
            for (int slot = 0; slot < count; slot++)
            {
                int start = PartySlotsOffset + slot * addresses.PartyPokemonSize;
                PokemonData pokemon = bot.Profile.Parser.Parse(block[start..(start + addresses.PartyPokemonSize)])!;
                if (pokemon.IsCorrupt) return (party, $"slot {slot + 1} of the battle's party failed its checksum");
                party.Add(pokemon);
            }
            return (party, null);
        }

        private static async Task<T> ReadUntilUsableAsync<T>(IBot bot, string what, (string Name, ChainBlockRequest Request)[] blocks,
            Func<byte[][], (T Value, string? Unusable)> parse, TimeSpan window, CancellationToken ct)
        {
            ChainBlockRequest[] request = [.. blocks.Select(b => b.Request)];
            var (usable, last) = await GameStateWait.TryUntilAsync(async () =>
            {
                ChainBlockResult[] read = await bot.ReadChainBlocksAsync(request, ct: ct);
                int failed = Array.FindIndex(read, b => b.Status != ChainBlockStatus.Ok);
                return failed < 0
                    ? parse([.. read.Select(b => b.Bytes)])
                    : (default!, $"{blocks[failed].Name} did not read: {read[failed].Status} at hop {read[failed].Hop}");
            }, r => r.Unusable is null, null, null, ct, deadline: window);
            return usable ? last.Value : throw new GameStateTimeoutException($"{what} ({last.Unusable})", await bot.State.ReadAsync(ct));
        }
    }
}
