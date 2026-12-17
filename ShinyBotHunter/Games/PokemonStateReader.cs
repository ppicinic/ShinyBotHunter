using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games
{
    public class PokemonStateReader
    {
        internal const int MaxPartySize = 6;

        // How long the emulator keeps retrying a party read before giving up. At 60fps this is about
        // two seconds, comfortably inside the memory server's 5s handler timeout.
        private const int DefaultPartyRetryFrames = 120;

        internal static bool IsPartyReadFailure(Exception ex) => ex is HttpRequestException or IOException or TaskCanceledException or PartyReadUnavailableException;

        // Party only: the box read in GetPokemonState pulls 72KB and is too slow for interactive use.
        public Task<PokemonState> GetPartyState(IBot bot) => GetPartyState(bot, bot.Profile, bot.Addresses);

        public async Task<PokemonState> GetPartyState(IMemoryClient bot, GameProfile profile, IPointerService addresses)
        {
            PokemonState state = new PokemonState();
            var blocks = await bot.ReadValidatedPartyAsync(
                anchorAddress: addresses.Anchor,
                countOffset: addresses.PartySize,
                slotsOffset: addresses.PartySlots,
                slotSize: addresses.PartyPokemonSize,
                slotStride: addresses.PartyPokemonSize,
                maxSlots: MaxPartySize,
                maxRetryFrames: DefaultPartyRetryFrames,
                addressing: addresses.PartyAddressing,
                scheme: addresses.PokemonScheme);
            state.PartySize = blocks.Length;
            for (int i = 0; i < blocks.Length; i++)
            {
                state.PartyPokemon[i] = ParseValidated(blocks[i], $"party slot {i + 1}", profile);
            }
            return state;
        }

        public Task<string> DescribePartyMemoryAsync(IBot bot) => DescribePartyMemoryAsync(bot, bot.Addresses);

        internal static async Task<string> DescribePartyMemoryAsync(IMemoryClient memory, IPointerService addresses)
        {
            try
            {
                byte count;
                byte[] head;
                if (addresses.PartyAddressing == PartyAddressing.Anchor)
                {
                    count = await memory.ReadByteViaPointerAsync(addresses.Anchor, addresses.PartySize);
                    head = await memory.ReadBytesViaPointerAsync(addresses.Anchor, 32, CancellationToken.None, addresses.PartySlots);
                }
                else
                {
                    count = await memory.ReadByteAsync((uint)(addresses.Anchor + addresses.PartySize));
                    head = await memory.ReadBytesAsync((uint)(addresses.Anchor + addresses.PartySlots), 32);
                }
                return $"count={count} slot0[0..31]={Convert.ToHexString(head)}";
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                return $"unavailable ({ex.Message})";
            }
        }

        // The emulator checked what the parser reports as IsCorrupt, so a failure means the two disagree, likely the
        // validator's crypto copy drifting from the parser's; surfaced, not retried.
        internal static PokemonData ParseValidated(byte[] block, string what, GameProfile profile)
        {
            var pokemon = profile.Parser.Parse(block);
            if (pokemon is null || pokemon.IsCorrupt)
            {
                throw new InvalidOperationException(
                    $"{what} passed emulator-side validation but the {profile.Flavor} parser rejected it. " +
                    "ApiHawk's validator and the parser may have diverged.");
            }
            return pokemon;
        }

        public Task<PokemonState> GetPokemonState(IBot bot, CancellationToken ct = default) => GetPokemonState(bot, bot.Profile, bot.Addresses, ct);

        public async Task<PokemonState> GetPokemonState(IMemoryClient bot, GameProfile profile, IPointerService addresses, CancellationToken ct = default)
        {
            if (!profile.Capabilities.CanReadBoxes) throw new InvalidOperationException($"{profile.Flavor} does not declare CanReadBoxes; read the party with GetPartyState instead.");
            IPokemonParser parser = profile.Parser;
            // The GameProfile constructor refuses CanReadBoxes without a box layout for every revision.
            BoxLayout boxes = addresses.BoxLayout!;
            int boxCount = boxes.Count;
            int boxCapacity = boxes.Capacity;
            int boxStride = boxes.Stride;
            int boxSlotSize = addresses.BoxPokemonSize;

            PokemonState state = await GetPartyState(bot, profile, addresses);
            state.BoxPokemon = new PokemonData?[boxCount][];
            for (int i = 0; i < boxCount; i++)
            {
                state.BoxPokemon[i] = new PokemonData?[boxCapacity];
            }
            // Storage is an offset from the base the party read uses: the anchor itself when the party is Absolute
            // (RS), otherwise the pointer the anchor holds (HGSS).
            async Task<uint> BoxBaseAsync() =>
                (uint)((addresses.PartyAddressing == PartyAddressing.Absolute ? addresses.Anchor : await bot.ReadUIntAsync(addresses.Anchor)) + boxes.Storage);
            // Reading slot by slot is too slow, so the whole box data is read at once.

            bool[][] checkMap = new bool[boxCount][];
            for (int i = 0; i < boxCount; i++)
            {
                checkMap[i] = new bool[boxCapacity];
                for (int j = 0; j < boxCapacity; j++)
                {
                    checkMap[i][j] = false;
                }
            }
            byte[] fullBoxData = await bot.ReadBytesAsync(await BoxBaseAsync(), boxCount * boxStride);
            for (int box = 0; box < boxCount; box++)
            {
                for (int slot = 0; slot < boxCapacity; slot++)
                {

                    byte[] data = fullBoxData[((box * boxStride) + (slot * boxSlotSize))..((box * boxStride) + (slot * boxSlotSize) + boxSlotSize)];
                    bool isEmpty = BitConverter.ToUInt32(data, 0) == 0 && BitConverter.ToUInt16(data, 4) == 0;
                    if (isEmpty)
                    {
                        checkMap[box][slot] = true;
                    }
                    else
                    {
                        var pokemon = parser.Parse(data);
                        if (pokemon is not null && !pokemon.IsCorrupt)
                        {
                            checkMap[box][slot] = true;
                            state.BoxPokemon[box][slot] = pokemon;
                        }
                    }
                }
            }
            for (uint box = 0; box < boxCount; box++)
            {
                for (uint slot = 0; slot < boxCapacity; slot++)
                {
                    if (!checkMap[box][slot])
                    {
                        var (parsed, boxPokemon) = await GameStateWait.TryUntilAsync(async () =>
                            parser.Parse(await bot.ReadBytesAsync(await BoxBaseAsync() + (box * (uint)boxStride) + (slot * (uint)boxSlotSize), boxSlotSize, ct)),
                            p => p is not null && !p.IsCorrupt, null, null, ct,
                            deadline: TimeSpan.FromSeconds(2), interval: TimeSpan.FromMilliseconds(100));
                        if (!parsed)
                        {
                            throw new PartyReadUnavailableException($"Box {box + 1}, slot {slot + 1} still read as {(boxPokemon is null ? "no Pokemon" : "corrupt")} after 2 s of re-reads.");
                        }
                        state.BoxPokemon[box][slot] = boxPokemon;
                    }
                }
            }
            // Every box slot is now either parsed or confirmed empty, so box-inclusive queries are safe.
            state.BoxesLoaded = true;
            return state;
        }
    }
}
