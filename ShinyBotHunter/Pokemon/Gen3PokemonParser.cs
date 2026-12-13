using ShinyBotHunter.Service;

namespace ShinyBotHunter.Pokemon
{
    // ApiHawk's Gen3PokemonValidator (net48) mirrors this crypto and cannot share the code: change both together.
    public class Gen3PokemonParser : IPokemonParser
    {
        private readonly PokemonMetadataService metadataService;

        public Gen3PokemonParser(PokemonMetadataService metadataService)
        {
            this.metadataService = metadataService;
        }

        private const int PersonalityOffset = 0x00;
        private const int OtIdOffset = 0x04;
        private const int NicknameOffset = 0x08;
        private const int NicknameLength = 10;
        private const int OtNameOffset = 0x14;
        private const int OtNameLength = 7;
        private const int ChecksumOffset = 0x1C;

        private const int SubstructOffset = 0x20;
        private const int SubstructSize = 12;
        private const int SubstructTotal = SubstructSize * 4;

        private const int LevelOffset = 0x54;
        private const int HpOffset = 0x56;
        private const int MaxHpOffset = 0x58;
        private const int AttackOffset = 0x5A;
        private const int DefenseOffset = 0x5C;
        private const int SpeedOffset = 0x5E;
        private const int SpAttackOffset = 0x60;
        private const int SpDefenseOffset = 0x62;

        public const int BoxBlockSize = 0x50;
        public const int PartyBlockSize = 0x64;

        private const int MaxInternalSpecies = 411;

        // Row[personality % 24][i] is the slot of logical block i (Growth, Attacks, EVs, Misc). From pokebot-gen3's
        // POKEMON_DATA_SUBSTRUCTS_ORDER, not lexicographic: a wrong row still passes the checksum, so a test pins it.
        private static readonly int[][] SubstructOrder =
        {
            new[] { 0, 1, 2, 3 }, new[] { 0, 1, 3, 2 }, new[] { 0, 2, 1, 3 }, new[] { 0, 3, 1, 2 },
            new[] { 0, 2, 3, 1 }, new[] { 0, 3, 2, 1 }, new[] { 1, 0, 2, 3 }, new[] { 1, 0, 3, 2 },
            new[] { 2, 0, 1, 3 }, new[] { 3, 0, 1, 2 }, new[] { 2, 0, 3, 1 }, new[] { 3, 0, 2, 1 },
            new[] { 1, 2, 0, 3 }, new[] { 1, 3, 0, 2 }, new[] { 2, 1, 0, 3 }, new[] { 3, 1, 0, 2 },
            new[] { 2, 3, 0, 1 }, new[] { 3, 2, 0, 1 }, new[] { 1, 2, 3, 0 }, new[] { 1, 3, 2, 0 },
            new[] { 2, 1, 3, 0 }, new[] { 3, 1, 2, 0 }, new[] { 2, 3, 1, 0 }, new[] { 3, 2, 1, 0 },
        };

        public PokemonData? Parse(byte[] raw)
        {
            PokemonData? data = Decode(raw);
            if (data is null || data.IsCorrupt) return data;

            data.Gender = metadataService.GetGender(data.PID, data.Species);

            var metadata = metadataService.TryGetPokemonMetadata(data.Species);
            data.Name = metadata?.PokemonName ?? string.Empty;
            if (metadata is not null)
            {
                // FormIndex stays 0: Gen 3 derives Unown's letter from the PID, which is not decoded, so Unown reads as Unown-A.
                data.FormCode = metadataService.GetFormCode(data.Species, data.Gender, data.FormIndex);
            }
            return data;
        }

        public static PokemonData? Decode(byte[] raw)
        {
            if (raw is null || raw.Length < BoxBlockSize)
            {
                return null;
            }

            uint pid = BitConverter.ToUInt32(raw, PersonalityOffset);
            uint otId = BitConverter.ToUInt32(raw, OtIdOffset);
            ushort storedChecksum = BitConverter.ToUInt16(raw, ChecksumOffset);

            byte[] decrypted = Decrypt(raw, pid, otId);

            ushort computed = 0;
            for (int i = 0; i < SubstructTotal; i += 2)
            {
                computed += BitConverter.ToUInt16(decrypted, i);
            }
            if (computed != storedChecksum)
            {
                return new PokemonData { IsCorrupt = true };
            }

            ushort internalSpecies = BitConverter.ToUInt16(decrypted, 0);
            if (internalSpecies == 0 || internalSpecies > MaxInternalSpecies)
            {
                return new PokemonData { IsCorrupt = true };
            }
            ushort species = ToNationalDex(internalSpecies);
            if (species == 0)
            {
                // An unused index between Celebi and Treecko: structurally valid, but no pokemon.
                return new PokemonData { IsCorrupt = true };
            }

            uint ivs = BitConverter.ToUInt32(decrypted, (SubstructSize * 3) + 4);

            PokemonData data = new()
            {
                RawBytes = raw,
                PID = pid,
                Checksum = storedChecksum,
                Species = species,
                OTId = otId,
                TID = (ushort)(otId & 0xFFFF),
                SID = (ushort)(otId >> 16),
                HeldItem = BitConverter.ToUInt16(decrypted, 2),
                IVs = ivs,
                Nature = (byte)(pid % 25),
                Nickname = ReadString(raw, NicknameOffset, NicknameLength),
                OTName = ReadString(raw, OtNameOffset, OtNameLength),

                Move1 = BitConverter.ToUInt16(decrypted, SubstructSize + 0),
                Move2 = BitConverter.ToUInt16(decrypted, SubstructSize + 2),
                Move3 = BitConverter.ToUInt16(decrypted, SubstructSize + 4),
                Move4 = BitConverter.ToUInt16(decrypted, SubstructSize + 6),
                Move1PP = decrypted[SubstructSize + 8],
                Move2PP = decrypted[SubstructSize + 9],
                Move3PP = decrypted[SubstructSize + 10],
                Move4PP = decrypted[SubstructSize + 11],

                EVHP = decrypted[(SubstructSize * 2) + 0],
                EVAtk = decrypted[(SubstructSize * 2) + 1],
                EVDef = decrypted[(SubstructSize * 2) + 2],
                EVSpeed = decrypted[(SubstructSize * 2) + 3],
                EVSpAtk = decrypted[(SubstructSize * 2) + 4],
                EVSpDef = decrypted[(SubstructSize * 2) + 5],

                // Gen 3 stores which of the species' two ability slots is used, not an ability id.
                Ability = (byte)((ivs >> 31) & 1),
            };

            if (raw.Length >= PartyBlockSize)
            {
                data.Level = raw[LevelOffset];
                data.HP = BitConverter.ToUInt16(raw, HpOffset);
                data.MaxHP = BitConverter.ToUInt16(raw, MaxHpOffset);
                data.Attack = BitConverter.ToUInt16(raw, AttackOffset);
                data.Defense = BitConverter.ToUInt16(raw, DefenseOffset);
                data.Speed = BitConverter.ToUInt16(raw, SpeedOffset);
                data.SpAttack = BitConverter.ToUInt16(raw, SpAttackOffset);
                data.SpDefense = BitConverter.ToUInt16(raw, SpDefenseOffset);
            }

            return data;
        }

        // Hoenn internal indices are in game order, not dex order; from pokeruby's include/constants/species.h.
        private static readonly ushort[] HoennNationalDex =
        {
            252,
            253,
            254,
            255,
            256,
            257,
            258,
            259,
            260,
            261,
            262,
            263,
            264,
            265,
            266,
            267,
            268,
            269,
            270,
            271,
            272,
            273,
            274,
            275,
            290,
            291,
            292,
            276,
            277,
            285,
            286,
            327,
            278,
            279,
            283,
            284,
            320,
            321,
            300,
            301,
            352,
            343,
            344,
            299,
            324,
            302,
            339,
            340,
            370,
            341,
            342,
            349,
            350,
            318,
            319,
            328,
            329,
            330,
            296,
            297,
            309,
            310,
            322,
            323,
            363,
            364,
            365,
            331,
            332,
            361,
            362,
            337,
            338,
            298,
            325,
            326,
            311,
            312,
            303,
            307,
            308,
            333,
            334,
            360,
            355,
            356,
            315,
            287,
            288,
            289,
            316,
            317,
            357,
            293,
            294,
            295,
            366,
            367,
            368,
            359,
            353,
            354,
            336,
            335,
            369,
            304,
            305,
            306,
            351,
            313,
            314,
            345,
            346,
            347,
            348,
            280,
            281,
            282,
            371,
            372,
            373,
            374,
            375,
            376,
            377,
            378,
            379,
            382,
            383,
            384,
            380,
            381,
            385,
            386,
            358,
        };

        private static readonly ushort[] HoennInternalIndex = Enumerable.Range(0, HoennNationalDex.Length)
            .OrderBy(i => HoennNationalDex[i])
            .Select(i => (ushort)(FirstHoennIndex + i))
            .ToArray();

        private const ushort LastJohto = 251;
        private const ushort FirstHoennIndex = 277;
        private const ushort FirstHoennNational = 252;

        // Indices 252-276 are sprite-only placeholders, so they map to 0.
        public static ushort ToNationalDex(ushort internalIndex)
        {
            if (internalIndex <= LastJohto) return internalIndex;
            if (internalIndex < FirstHoennIndex || internalIndex > MaxInternalSpecies) return 0;
            return HoennNationalDex[internalIndex - FirstHoennIndex];
        }

        public static ushort ToInternalSpecies(ushort nationalDex)
        {
            if (nationalDex <= LastJohto) return nationalDex;
            if (nationalDex >= FirstHoennNational + HoennInternalIndex.Length) return 0;
            return HoennInternalIndex[nationalDex - FirstHoennNational];
        }

        private static byte[] Decrypt(byte[] raw, uint pid, uint otId)
        {
            uint key = pid ^ otId;
            byte[] plain = new byte[SubstructTotal];
            for (int i = 0; i < SubstructTotal; i += 4)
            {
                uint word = BitConverter.ToUInt32(raw, SubstructOffset + i) ^ key;
                BitConverter.GetBytes(word).CopyTo(plain, i);
            }

            int[] order = SubstructOrder[pid % 24];
            byte[] ordered = new byte[SubstructTotal];
            for (int logical = 0; logical < 4; logical++)
            {
                Buffer.BlockCopy(plain, order[logical] * SubstructSize, ordered, logical * SubstructSize, SubstructSize);
            }
            return ordered;
        }

        public static string ReadString(byte[] data, int offset, int length)
        {
            System.Text.StringBuilder sb = new();
            for (int i = 0; i < length && offset + i < data.Length; i++)
            {
                byte b = data[offset + i];
                if (b == 0xFF) break;
                sb.Append(CharMap.TryGetValue(b, out char c) ? c : '?');
            }
            return sb.ToString();
        }

        // English printable subset only: nothing the bot reads uses the accented or Japanese ranges.
        private static readonly Dictionary<byte, char> CharMap = BuildCharMap();

        private static Dictionary<byte, char> BuildCharMap()
        {
            Dictionary<byte, char> map = new() { [0x00] = ' ' };
            for (byte i = 0; i < 10; i++) map[(byte)(0xA1 + i)] = (char)('0' + i);
            map[0xAB] = '!';
            map[0xAC] = '?';
            map[0xAD] = '.';
            map[0xAE] = '-';
            map[0xB8] = ',';
            map[0xBA] = '/';
            for (byte i = 0; i < 26; i++) map[(byte)(0xBB + i)] = (char)('A' + i);
            for (byte i = 0; i < 26; i++) map[(byte)(0xD5 + i)] = (char)('a' + i);
            return map;
        }
    }
}
