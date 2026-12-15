using System.Text;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Games.Dppt
{
    public static class DpptSaveFile
    {
        // The text speed FAST, the low 4 bits of the options byte.
        public const int FastTextSpeed = 2;

        // Two copies, at 0 and 0x40000 (docs/research/dppt-starter.md); the live one's footer has the magic and the
        // higher (save, block) counter pair. A first save leaves the copy at 0 all 0xFF, so the magic is checked first.
        private const int SecondCopyOffset = 0x40000;
        // The general block ends in this footer: save counter, block counter, size, magic, block index, CRC16.
        private const int FooterSize = 20;
        private const int FooterMagicOffset = 12;
        private const uint FooterMagic = 0x20060623;
        private const int NameLength = 8;
        private const ushort NameEnd = 0xFFFF;

        private static readonly int[] CopyOffsets = [0, SecondCopyOffset];

        private sealed record Layout(int BlockSize, int Options, int TrainerName, int TrainerId, int Gender, int RivalName);

        // Only the trainer ID is read, never the secret ID beside it, for the reason Gen3SaveFile gives.
        private static readonly Layout DpLayout = new(0xC100, 0x60, 0x64, 0x74, 0x7C, 0x25A8);
        private static readonly Layout PtLayout = new(0xCF2C, 0x64, 0x68, 0x78, 0x80, 0x27E8);

        public sealed record Save((uint Save, uint Block) Counters, string TrainerName, bool Girl, string RivalName, int TextSpeed, ushort TrainerId);

        // Null when no copy carries the magic or the file is too short for the second copy: a fresh or empty SaveRAM,
        // which EmuHawk writes on close.
        public static Save? Read(ReadOnlySpan<byte> save, GameFlavor flavor)
        {
            Layout layout = flavor == GameFlavor.Pt ? PtLayout : DpLayout;
            if (save.Length < SecondCopyOffset + layout.BlockSize)
            {
                return null;
            }

            int? live = null;
            (uint Save, uint Block) liveCounters = (0, 0);
            foreach (int copy in CopyOffsets)
            {
                ReadOnlySpan<byte> footer = save[(copy + layout.BlockSize - FooterSize)..];
                if (BitConverter.ToUInt32(footer[FooterMagicOffset..]) != FooterMagic)
                {
                    continue;
                }
                (uint Save, uint Block) counters = (BitConverter.ToUInt32(footer), BitConverter.ToUInt32(footer[4..]));
                if (live is null || counters.CompareTo(liveCounters) > 0)
                {
                    live = copy;
                    liveCounters = counters;
                }
            }
            if (live is null)
            {
                return null;
            }

            ReadOnlySpan<byte> block = save[live.Value..];
            return new Save(
                liveCounters,
                ReadName(block[layout.TrainerName..]),
                block[layout.Gender] == 1,
                ReadName(block[layout.RivalName..]),
                block[layout.Options] & 0x0F,
                BitConverter.ToUInt16(block[layout.TrainerId..]));
        }

        // Unreadable is not an error: the other copies' files are read while they may be written, as in Gen3SaveFile.
        public static Save? ReadFromFile(string path, GameFlavor flavor)
        {
            try
            {
                return File.Exists(path) ? Read(File.ReadAllBytes(path), flavor) : null;
            }
            catch (IOException)
            {
                // Being written right now. The caller re-reads on its next attempt.
                return null;
            }
        }

        public static string? Difference(Save save, string trainerName, bool girl, string rivalName)
        {
            var differences = new List<string>();
            if (save.TrainerName != trainerName)
            {
                differences.Add($"trainer name \"{save.TrainerName}\", the entry has \"{trainerName}\"");
            }
            if (save.Girl != girl)
            {
                differences.Add($"gender {GenderName(save.Girl)}, the entry has {GenderName(girl)}");
            }
            if (save.RivalName != rivalName)
            {
                differences.Add($"rival name \"{save.RivalName}\", the entry has \"{rivalName}\"");
            }
            if (save.TextSpeed != FastTextSpeed)
            {
                differences.Add($"text speed {save.TextSpeed}, not fast ({FastTextSpeed})");
            }
            return differences.Count == 0 ? null : string.Join("; ", differences);
        }

        private static string GenderName(bool girl) => girl ? "girl" : "boy";

        // Up to 8 u16 characters ending at 0xFFFF. Only 0-9, A-Z and a-z decode, the characters a name may hold; any
        // other code reads as U+FFFD, so the name differs from the entry.
        private static string ReadName(ReadOnlySpan<byte> name)
        {
            var text = new StringBuilder();
            for (int i = 0; i < NameLength; i++)
            {
                ushort code = BitConverter.ToUInt16(name[(i * 2)..]);
                if (code == NameEnd)
                {
                    break;
                }
                text.Append(code switch
                {
                    >= 0x0121 and <= 0x012A => (char)('0' + code - 0x0121),
                    >= 0x012B and <= 0x0144 => (char)('A' + code - 0x012B),
                    >= 0x0145 and <= 0x015E => (char)('a' + code - 0x0145),
                    _ => '�',
                });
            }
            return text.ToString();
        }
    }
}
