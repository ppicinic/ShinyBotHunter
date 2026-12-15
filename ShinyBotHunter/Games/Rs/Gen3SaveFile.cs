namespace ShinyBotHunter.Games.Rs
{
    public static class Gen3SaveFile
    {
        private const int SectionSize = 4096;
        private const int SectionCount = 14;
        // Each section's footer: id, checksum, a fixed signature and a counter.
        private const int FooterOffset = 0xFF4;
        private const uint SectionSignature = 0x08012025;
        // In section 0. Only the trainer ID is read, never the secret ID: the player cannot see it, and saves made on
        // the same frame share both, so a trainer ID collision is what a duplicated save looks like.
        private const int TrainerIdOffset = 0x0A;
        private const int PlayTimeOffset = 0x0E;
        private const int PokedexFlagOffset = 0x3A0;
        private const int PartyCountOffset = 0x234;

        // Two blocks of 14 sections, alternated on each save; the live one's section 0 has the higher counter.
        private static readonly int[] BlockOffsets = [0x0000, 0xE000];

        // Checksummed data bytes of each section, indexed by section id (pret/PKHeX Gen 3 layout).
        private static readonly int[] SectionDataSizes =
        [
            0xF2C,
            0xF80, 0xF80, 0xF80, 0xF08,
            0xF80, 0xF80, 0xF80, 0xF80, 0xF80, 0xF80, 0xF80, 0xF80,
            0x7D0,
        ];

        public static (int Offset, ushort Id, uint Counter, ushort StoredChecksum, ushort ComputedChecksum, bool Valid)[] ReadSections(ReadOnlySpan<byte> save, int blockOffset)
        {
            var sections = new (int Offset, ushort Id, uint Counter, ushort StoredChecksum, ushort ComputedChecksum, bool Valid)[SectionCount];
            for (int i = 0; i < SectionCount; i++)
            {
                int start = blockOffset + i * SectionSize;
                ReadOnlySpan<byte> footer = save[(start + FooterOffset)..];
                ushort id = BitConverter.ToUInt16(footer);
                ushort stored = BitConverter.ToUInt16(footer[2..]);
                uint signature = BitConverter.ToUInt32(footer[4..]);
                uint counter = BitConverter.ToUInt32(footer[8..]);

                ushort computed = 0;
                if (id < SectionCount)
                {
                    uint sum = 0;
                    ReadOnlySpan<byte> data = save.Slice(start, SectionDataSizes[id]);
                    for (int w = 0; w < data.Length; w += 4)
                    {
                        sum += BitConverter.ToUInt32(data[w..]);
                    }
                    computed = (ushort)((sum >> 16) + (sum & 0xFFFF));
                }

                bool valid = signature == SectionSignature && id < SectionCount && stored == computed;
                sections[i] = (start, id, counter, stored, computed, valid);
            }
            return sections;
        }

        public static int? LiveBlockOffset(ReadOnlySpan<byte> save)
        {
            int? bestBlock = null;
            uint bestCounter = 0;

            foreach (int block in BlockOffsets)
            {
                for (int i = 0; i < SectionCount; i++)
                {
                    int start = block + i * SectionSize;
                    if (start + SectionSize > save.Length)
                    {
                        continue;
                    }

                    ReadOnlySpan<byte> footer = save[(start + FooterOffset)..];
                    ushort sectionId = BitConverter.ToUInt16(footer);
                    uint signature = BitConverter.ToUInt32(footer[4..]);
                    uint counter = BitConverter.ToUInt32(footer[8..]);

                    if (signature != SectionSignature || sectionId != 0)
                    {
                        continue;
                    }
                    if (bestBlock is null || counter >= bestCounter)
                    {
                        bestBlock = block;
                        bestCounter = counter;
                    }
                }
            }
            return bestBlock;
        }

        public static ushort? ReadTrainerId(ReadOnlySpan<byte> save)
        {
            int? block = LiveBlockOffset(save);
            if (block is null)
            {
                return null;
            }
            return BitConverter.ToUInt16(save[(SectionOffset(save, block.Value, 0) + TrainerIdOffset)..]);
        }

        public static bool HasCompleteBlockAfter(ReadOnlySpan<byte> save, uint counter)
        {
            foreach (int block in BlockOffsets)
            {
                var sections = ReadSections(save, block);
                if (sections.All(s => s.Valid && s.Counter > counter))
                {
                    return true;
                }
            }
            return false;
        }

        private static readonly TimeSpan SavePoll = TimeSpan.FromSeconds(1);
        private const int FlashSize = 131072;

        internal static async Task<(bool Matched, string Last)> TryUntilSavedAsync(
            IBot bot, string saveRamFile, uint counterBefore, TimeSpan deadline, CancellationToken cancellationToken)
        {
            var (matched, last) = await GameStateWait.TryUntilAsync(async Task<(byte[]? Save, string Seen)> () =>
            {
                await bot.FlushSave(cancellationToken);
                byte[] save;
                try
                {
                    using var stream = new FileStream(saveRamFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    save = new byte[stream.Length];
                    stream.ReadExactly(save);
                }
                catch (IOException ex)
                {
                    return ((byte[]?)null, ex.Message);
                }
                return save.Length < FlashSize ? (null, $"a {save.Length}-byte file") : (save, Counters(save));
            }, s => s.Save is not null && Gen3SaveFile.HasCompleteBlockAfter(s.Save, counterBefore),
                stale: null, changed: null, cancellationToken, deadline, SavePoll);
            return (matched, last.Seen);
        }

        private static string Counters(byte[] save) =>
            string.Join("; ", new[] { 0x0000, 0xE000 }.Select(block =>
                $"block 0x{block:X4} [{string.Join(",", Gen3SaveFile.ReadSections(save, block).Select(s => $"{s.Counter}{(s.Valid ? "" : "x")}"))}]"));

        // The Wishmaker seed is the stored checksum of section 0 in the block at 0x0000, whichever block is live.
        public static ushort ReadWishmakerSeed(ReadOnlySpan<byte> save)
        {
            return BitConverter.ToUInt16(save[(SectionOffset(save, BlockOffsets[0], 0) + FooterOffset + 2)..]);
        }

        // The Bonus Disc's Jirachi PID for this seed: two LCRNG steps, the first output's high half, then the second's.
        public static uint PredictWishmakerPid(ushort seed)
        {
            uint state = seed;
            state = state * 0x41C64E6D + 0x6073;
            uint high = state >> 16;
            state = state * 0x41C64E6D + 0x6073;
            return (high << 16) | (state >> 16);
        }

        public static (ushort Hours, byte Minutes, byte Seconds, byte Frames) ReadPlayTime(ReadOnlySpan<byte> save)
        {
            ReadOnlySpan<byte> time = save[(LiveSectionOffset(save, 0) + PlayTimeOffset)..];
            return (BitConverter.ToUInt16(time), time[2], time[3], time[4]);
        }

        // FLAG_SYS_POKEDEX_GET, flag 0x801.
        public static bool HasPokedex(ReadOnlySpan<byte> save)
        {
            return (save[LiveSectionOffset(save, 2) + PokedexFlagOffset] & 0x02) != 0;
        }

        public static int ReadPartyCount(ReadOnlySpan<byte> save)
        {
            return save[LiveSectionOffset(save, 1) + PartyCountOffset];
        }

        // Unreadable is not an error: files are read while saves are created, so missing or half-written is ordinary.
        public static ushort? ReadTrainerIdFromFile(string saveRamPath)
        {
            try
            {
                return File.Exists(saveRamPath) ? ReadTrainerId(File.ReadAllBytes(saveRamPath)) : null;
            }
            catch (IOException)
            {
                // Being written right now. The caller re-reads on its next attempt.
                return null;
            }
        }

        private static int LiveSectionOffset(ReadOnlySpan<byte> save, int id)
        {
            int block = LiveBlockOffset(save) ?? throw new InvalidOperationException("The save has no live block.");
            return SectionOffset(save, block, id);
        }

        // Sections rotate on disk, so the section is found by its footer id.
        private static int SectionOffset(ReadOnlySpan<byte> save, int blockOffset, int id)
        {
            for (int i = 0; i < SectionCount; i++)
            {
                int start = blockOffset + i * SectionSize;
                if (start + SectionSize > save.Length)
                {
                    continue;
                }
                ReadOnlySpan<byte> footer = save[(start + FooterOffset)..];
                if (BitConverter.ToUInt32(footer[4..]) == SectionSignature && BitConverter.ToUInt16(footer) == id)
                {
                    return start;
                }
            }
            throw new InvalidOperationException($"Save block 0x{blockOffset:X4} has no section {id}.");
        }
    }
}
