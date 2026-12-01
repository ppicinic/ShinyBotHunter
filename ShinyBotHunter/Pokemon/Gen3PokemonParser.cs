using ShinyBotHunter.Service;

namespace ShinyBotHunter.Pokemon
{
    /// <summary>
    /// Decodes the Gen 3 stored-pokemon structure (Ruby/Sapphire).
    ///
    /// Shares almost nothing with Gen 4 beyond the idea. There is no LCRNG keystream: the four
    /// twelve-byte substructures are XORed with PID ^ OTID and their order is a permutation chosen by
    /// PID % 24, rather than by bits of the PID. Text uses a one-byte character map instead of the
    /// two-byte one, and species are stored as internal indices that are not National Dex numbers.
    ///
    /// The IV word and the shiny formula happen to be identical to Gen 4, so
    /// <see cref="PokemonData"/> needs no generation-specific handling for either.
    ///
    /// IMPORTANT: the crypto here is mirrored by ApiHawk's Gen3PokemonValidator, which cannot share
    /// this code because it targets net48 against BizHawk. A change here has to be mirrored there.
    /// </summary>
    public class Gen3PokemonParser : IPokemonParser
    {
        private readonly PokemonMetadataService metadataService;

        public Gen3PokemonParser(PokemonMetadataService metadataService)
        {
            this.metadataService = metadataService;
        }

        // Unencrypted header.
        private const int PersonalityOffset = 0x00;
        private const int OtIdOffset = 0x04;
        private const int NicknameOffset = 0x08;
        private const int NicknameLength = 10;
        private const int OtNameOffset = 0x14;
        private const int OtNameLength = 7;
        private const int ChecksumOffset = 0x1C;

        // Encrypted substructures.
        private const int SubstructOffset = 0x20;
        private const int SubstructSize = 12;
        private const int SubstructTotal = SubstructSize * 4;

        // Party-only fields, past the checksummed region.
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

        /// <summary>Highest valid internal species index.</summary>
        private const int MaxInternalSpecies = 411;

        /// <summary>
        /// Substructure source slot by personality % 24: row[i] is the storage slot holding the i-th
        /// logical block (Growth, Attacks, EVs, Miscellaneous).
        ///
        /// These 24 rows are NOT the permutations in lexicographic order, which is what they were
        /// before and what looked plausible enough to survive review and a round-trip test. Ten rows
        /// differ, and with a wrong row the checksum still passes -- it sums all four blocks and is
        /// blind to their order -- so the failure was silent: whatever block landed in the Growth
        /// position was read as the species. A fresh mon's EV block gave species 0; the Attacks block
        /// gave the first move's id, which is how a Mudkip hunt logged a Nidorino (move 33, Tackle).
        /// Values verbatim from pokebot-gen3's POKEMON_DATA_SUBSTRUCTS_ORDER, which is proven against
        /// live games; pinned by test against that reference.
        /// </summary>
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

            // Enrichment, not decoding: everything above comes out of the bytes, while these need the
            // species tables. Kept separate so the structure decoding stays a pure function.
            data.Gender = metadataService.GetGender(data.PID, data.Species);

            var metadata = metadataService.TryGetPokemonMetadata(data.Species);
            data.Name = metadata?.PokemonName ?? string.Empty;
            if (metadata is not null)
            {
                // The sprite filename. Left unset, it keeps PokemonData's "missingono" default, and
                // the dashboard renders no image at all rather than a broken one. Guarded on the
                // metadata being seeded because GetFormCode indexes the same table Name tolerates a
                // gap in. FormIndex stays 0: Gen 3 derives Unown's letter from the PID rather than
                // storing it, so an Unown reads as Unown-A until that is decoded.
                data.FormCode = metadataService.GetFormCode(data.Species, data.Gender, data.FormIndex);
            }
            return data;
        }

        /// <summary>
        /// Decodes the structure with no outside dependencies, so the crypto can be exercised on its
        /// own. Returns null when the block is too short, and a record with IsCorrupt set when it
        /// decodes but fails validation.
        /// </summary>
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

            // Growth block, first after reordering.
            ushort internalSpecies = BitConverter.ToUInt16(decrypted, 0);
            if (internalSpecies == 0 || internalSpecies > MaxInternalSpecies)
            {
                return new PokemonData { IsCorrupt = true };
            }
            ushort species = ToNationalDex(internalSpecies);
            if (species == 0)
            {
                // An index inside the unused block between Celebi and Treecko: structurally valid,
                // but not a pokemon that exists.
                return new PokemonData { IsCorrupt = true };
            }

            // Miscellaneous block holds the IV word, whose bit layout matches Gen 4 exactly.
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

                // Attacks block.
                Move1 = BitConverter.ToUInt16(decrypted, SubstructSize + 0),
                Move2 = BitConverter.ToUInt16(decrypted, SubstructSize + 2),
                Move3 = BitConverter.ToUInt16(decrypted, SubstructSize + 4),
                Move4 = BitConverter.ToUInt16(decrypted, SubstructSize + 6),
                Move1PP = decrypted[SubstructSize + 8],
                Move2PP = decrypted[SubstructSize + 9],
                Move3PP = decrypted[SubstructSize + 10],
                Move4PP = decrypted[SubstructSize + 11],

                // EVs block.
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

        /// <summary>
        /// National Dex number of each Hoenn species, indexed by internal species index - 277.
        ///
        /// The Hoenn indices are in the order the species were added to the game, not dex order, so
        /// no arithmetic converts them. Generated from pokeruby's include/constants/species.h by
        /// pairing each SPECIES_NAME (internal index 277-411) with its NATIONAL_DEX_NAME.
        /// </summary>
        private static readonly ushort[] HoennNationalDex =
        {
            252, // 277 Treecko
            253, // 278 Grovyle
            254, // 279 Sceptile
            255, // 280 Torchic
            256, // 281 Combusken
            257, // 282 Blaziken
            258, // 283 Mudkip
            259, // 284 Marshtomp
            260, // 285 Swampert
            261, // 286 Poochyena
            262, // 287 Mightyena
            263, // 288 Zigzagoon
            264, // 289 Linoone
            265, // 290 Wurmple
            266, // 291 Silcoon
            267, // 292 Beautifly
            268, // 293 Cascoon
            269, // 294 Dustox
            270, // 295 Lotad
            271, // 296 Lombre
            272, // 297 Ludicolo
            273, // 298 Seedot
            274, // 299 Nuzleaf
            275, // 300 Shiftry
            290, // 301 Nincada
            291, // 302 Ninjask
            292, // 303 Shedinja
            276, // 304 Taillow
            277, // 305 Swellow
            285, // 306 Shroomish
            286, // 307 Breloom
            327, // 308 Spinda
            278, // 309 Wingull
            279, // 310 Pelipper
            283, // 311 Surskit
            284, // 312 Masquerain
            320, // 313 Wailmer
            321, // 314 Wailord
            300, // 315 Skitty
            301, // 316 Delcatty
            352, // 317 Kecleon
            343, // 318 Baltoy
            344, // 319 Claydol
            299, // 320 Nosepass
            324, // 321 Torkoal
            302, // 322 Sableye
            339, // 323 Barboach
            340, // 324 Whiscash
            370, // 325 Luvdisc
            341, // 326 Corphish
            342, // 327 Crawdaunt
            349, // 328 Feebas
            350, // 329 Milotic
            318, // 330 Carvanha
            319, // 331 Sharpedo
            328, // 332 Trapinch
            329, // 333 Vibrava
            330, // 334 Flygon
            296, // 335 Makuhita
            297, // 336 Hariyama
            309, // 337 Electrike
            310, // 338 Manectric
            322, // 339 Numel
            323, // 340 Camerupt
            363, // 341 Spheal
            364, // 342 Sealeo
            365, // 343 Walrein
            331, // 344 Cacnea
            332, // 345 Cacturne
            361, // 346 Snorunt
            362, // 347 Glalie
            337, // 348 Lunatone
            338, // 349 Solrock
            298, // 350 Azurill
            325, // 351 Spoink
            326, // 352 Grumpig
            311, // 353 Plusle
            312, // 354 Minun
            303, // 355 Mawile
            307, // 356 Meditite
            308, // 357 Medicham
            333, // 358 Swablu
            334, // 359 Altaria
            360, // 360 Wynaut
            355, // 361 Duskull
            356, // 362 Dusclops
            315, // 363 Roselia
            287, // 364 Slakoth
            288, // 365 Vigoroth
            289, // 366 Slaking
            316, // 367 Gulpin
            317, // 368 Swalot
            357, // 369 Tropius
            293, // 370 Whismur
            294, // 371 Loudred
            295, // 372 Exploud
            366, // 373 Clamperl
            367, // 374 Huntail
            368, // 375 Gorebyss
            359, // 376 Absol
            353, // 377 Shuppet
            354, // 378 Banette
            336, // 379 Seviper
            335, // 380 Zangoose
            369, // 381 Relicanth
            304, // 382 Aron
            305, // 383 Lairon
            306, // 384 Aggron
            351, // 385 Castform
            313, // 386 Volbeat
            314, // 387 Illumise
            345, // 388 Lileep
            346, // 389 Cradily
            347, // 390 Anorith
            348, // 391 Armaldo
            280, // 392 Ralts
            281, // 393 Kirlia
            282, // 394 Gardevoir
            371, // 395 Bagon
            372, // 396 Shelgon
            373, // 397 Salamence
            374, // 398 Beldum
            375, // 399 Metang
            376, // 400 Metagross
            377, // 401 Regirock
            378, // 402 Regice
            379, // 403 Registeel
            382, // 404 Kyogre
            383, // 405 Groudon
            384, // 406 Rayquaza
            380, // 407 Latias
            381, // 408 Latios
            385, // 409 Jirachi
            386, // 410 Deoxys
            358, // 411 Chimecho
        };

        /// <summary>Internal species index of each Hoenn species, indexed by National Dex number - 252.</summary>
        private static readonly ushort[] HoennInternalIndex = Enumerable.Range(0, HoennNationalDex.Length)
            .OrderBy(i => HoennNationalDex[i])
            .Select(i => (ushort)(FirstHoennIndex + i))
            .ToArray();

        private const ushort LastJohto = 251;
        private const ushort FirstHoennIndex = 277;
        private const ushort FirstHoennNational = 252;

        /// <summary>
        /// Converts a Gen 3 internal species index to a National Dex number.
        ///
        /// Kanto and Johto keep their dex numbers. Indices 252-276 are placeholders occupied only by
        /// sprites. The 135 Hoenn species then follow, converted by <see cref="HoennNationalDex"/>.
        /// </summary>
        /// <returns>0 when the index is not a real species.</returns>
        public static ushort ToNationalDex(ushort internalIndex)
        {
            if (internalIndex <= LastJohto) return internalIndex;
            if (internalIndex < FirstHoennIndex || internalIndex > MaxInternalSpecies) return 0;
            return HoennNationalDex[internalIndex - FirstHoennIndex];
        }

        /// <summary>
        /// Inverse of <see cref="ToNationalDex"/>, for comparing against species the game stores as
        /// internal indices -- the in-battle structures do, not just the stored ones.
        /// </summary>
        /// <returns>0 when no Gen 3 index maps to that dex number.</returns>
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

        /// <summary>
        /// Gen 3 text: one byte per character, terminated by 0xFF. Unmapped bytes become '?' so a
        /// name with an unusual character is still readable rather than throwing.
        /// </summary>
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

        /// <summary>
        /// The printable subset of the Gen 3 English character map. Accented and Japanese ranges are
        /// deliberately absent: nothing the bot names or reads uses them, and mapping them wrongly
        /// would be worse than showing '?'.
        /// </summary>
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
