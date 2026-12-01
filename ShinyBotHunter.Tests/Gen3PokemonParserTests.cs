using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    /// <summary>
    /// Round-trips the Gen 3 structure: build one the way the game would, then assert the parser
    /// recovers it. This is where the Gen 3 crypto is actually proven -- ApiHawk's validator mirrors
    /// the same algorithm but cannot be tested here, since it targets net48 against BizHawk.
    /// </summary>
    public class Gen3PokemonParserTests
    {
        // Transcribed independently from pokebot-gen3's POKEMON_DATA_SUBSTRUCTS_ORDER, NOT copied
        // from the parser. The pin test below compares the parser's table against this, which is the
        // only defence that works here: a round trip shares the table with the decoder, so it passes
        // with any permutation table -- including the wrong lexicographic one this file used to hold.
        private static readonly int[][] ReferenceSubstructOrder =
        {
            new[] { 0, 1, 2, 3 }, new[] { 0, 1, 3, 2 }, new[] { 0, 2, 1, 3 }, new[] { 0, 3, 1, 2 },
            new[] { 0, 2, 3, 1 }, new[] { 0, 3, 2, 1 }, new[] { 1, 0, 2, 3 }, new[] { 1, 0, 3, 2 },
            new[] { 2, 0, 1, 3 }, new[] { 3, 0, 1, 2 }, new[] { 2, 0, 3, 1 }, new[] { 3, 0, 2, 1 },
            new[] { 1, 2, 0, 3 }, new[] { 1, 3, 0, 2 }, new[] { 2, 1, 0, 3 }, new[] { 3, 1, 0, 2 },
            new[] { 2, 3, 0, 1 }, new[] { 3, 2, 0, 1 }, new[] { 1, 2, 3, 0 }, new[] { 1, 3, 2, 0 },
            new[] { 2, 1, 3, 0 }, new[] { 3, 1, 2, 0 }, new[] { 2, 3, 1, 0 }, new[] { 3, 2, 1, 0 },
        };

        /// <summary>
        /// Encodes a pokemon the way the game stores it: substructures filled in logical order, then
        /// scrambled by PID % 24 and XORed with PID ^ OTID, with the checksum taken before scrambling.
        /// </summary>
        private static byte[] Build(uint pid, uint otId, ushort internalSpecies, byte level = 5,
            ushort hp = 20, ushort maxHp = 20, uint ivs = 0, ushort move1 = 33, bool partySized = true, byte[]? pp = null)
        {
            byte[] logical = new byte[48];
            BitConverter.GetBytes(internalSpecies).CopyTo(logical, 0);      // Growth: species
            BitConverter.GetBytes((ushort)0).CopyTo(logical, 2);            // Growth: held item
            BitConverter.GetBytes(move1).CopyTo(logical, 12);               // Attacks: first move
            (pp ?? []).CopyTo(logical, 20);                                 // Attacks: the four PP bytes after the moves
            logical[24] = 4;                                                // EVs: HP
            BitConverter.GetBytes(ivs).CopyTo(logical, 36 + 4);             // Misc: IV word

            ushort checksum = 0;
            for (int i = 0; i < 48; i += 2) checksum += BitConverter.ToUInt16(logical, i);

            // Scramble into stored order, which is the inverse of how the parser unscrambles.
            byte[] scrambled = new byte[48];
            int[] order = ReferenceSubstructOrder[pid % 24];
            for (int slot = 0; slot < 4; slot++)
            {
                Buffer.BlockCopy(logical, slot * 12, scrambled, order[slot] * 12, 12);
            }

            byte[] block = new byte[partySized ? 0x64 : 0x50];
            BitConverter.GetBytes(pid).CopyTo(block, 0x00);
            BitConverter.GetBytes(otId).CopyTo(block, 0x04);
            BitConverter.GetBytes(checksum).CopyTo(block, 0x1C);

            uint key = pid ^ otId;
            for (int i = 0; i < 48; i += 4)
            {
                uint word = BitConverter.ToUInt32(scrambled, i) ^ key;
                BitConverter.GetBytes(word).CopyTo(block, 0x20 + i);
            }

            if (partySized)
            {
                block[0x54] = level;
                BitConverter.GetBytes(hp).CopyTo(block, 0x56);
                BitConverter.GetBytes(maxHp).CopyTo(block, 0x58);
            }
            return block;
        }

        

        [Theory]
        // Every residue class picks a different substructure permutation, so this walks all 24.
        [InlineData(0u)]
        [InlineData(1u)]
        [InlineData(7u)]
        [InlineData(23u)]
        [InlineData(0x9C4B2E71u)]
        public void RoundTrips_UnderEverySubstructurePermutation(uint pid)
        {
            byte[] block = Build(pid, otId: 0x11223344, internalSpecies: 277, level: 5);

            var mon = Gen3PokemonParser.Decode(block);

            Assert.NotNull(mon);
            Assert.False(mon!.IsCorrupt, $"PID {pid} (order {pid % 24}) failed to decode.");
            Assert.Equal(252, mon.Species);   // Treecko, national
            Assert.Equal(5, mon.Level);
        }


        [Fact]
        public void SubstructOrderMatchesThePokebotReferenceExactly()
        {
            // The failure a wrong table produces is silent: the checksum sums all four blocks and is
            // blind to their order, so whatever block lands in the Growth position is read as the
            // species. Live, that logged a Nidorino (move 33, Tackle, read as species 33) and a run
            // of species-0 mons (the zeroed EV block) in a Mudkip hunt.
            var field = typeof(Gen3PokemonParser).GetField("SubstructOrder",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
            var actual = (int[][])field.GetValue(null)!;

            Assert.Equal(24, actual.Length);
            for (int row = 0; row < 24; row++)
            {
                Assert.True(actual[row].SequenceEqual(ReferenceSubstructOrder[row]),
                    $"row {row}: parser has [{string.Join(",", actual[row])}], reference is [{string.Join(",", ReferenceSubstructOrder[row])}]");
            }
        }

        [Fact]
        public void ObservedNidorinoPidDecodesToTheChosenSpecies()
        {
            // PID A705319E is class 22, one of the ten rows the old table had wrong; live it decoded a
            // Mudkip as Nidorino. Mudkip is internal 283.
            var mon = Gen3PokemonParser.Decode(Build(0xA705319E, 0x12345678, internalSpecies: 283))!;

            Assert.False(mon.IsCorrupt);
            Assert.Equal(258, mon.Species);
        }

        [Fact]
        public void ReadsTrainerIdsAndTheFieldsShininessDependsOn()
        {
            byte[] block = Build(pid: 0xABCD1234, otId: 0x56780042, internalSpecies: 280);

            var mon = Gen3PokemonParser.Decode(block)!;

            Assert.Equal(0xABCD1234u, mon.PID);
            Assert.Equal(0x0042, mon.TID);
            Assert.Equal(0x5678, mon.SID);
            Assert.Equal(255, mon.Species);   // Torchic
        }

        [Fact]
        public void ShinyPidIsRecognised()
        {
            // Shiny when TID ^ SID ^ PIDhigh ^ PIDlow < 8; this makes it exactly 0.
            const ushort tid = 0x1234, sid = 0x5678;
            uint otId = (uint)(sid << 16) | tid;
            uint pid = ((uint)(tid ^ sid) << 16) | 0u;

            var mon = Gen3PokemonParser.Decode(Build(pid, otId, internalSpecies: 283))!;

            Assert.True(mon.IsShiny, $"shiny value was {mon.ShinyValue}");
        }

        [Fact]
        public void IvWordUnpacksTheSameWayAsGen4()
        {
            // hp=1 atk=2 def=3 spe=4 spatk=5 spdef=6, packed five bits each.
            uint ivs = 1u | (2u << 5) | (3u << 10) | (4u << 15) | (5u << 20) | (6u << 25);

            var mon = Gen3PokemonParser.Decode(Build(0x2468ACE0, 0x13579BDF, 277, ivs: ivs))!;

            Assert.Equal(1, mon.IVHp);
            Assert.Equal(2, mon.IVAtk);
            Assert.Equal(3, mon.IVDef);
            Assert.Equal(4, mon.IVSpe);
            Assert.Equal(5, mon.IVSpAtk);
            Assert.Equal(6, mon.IVSpDef);
        }

        [Fact]
        public void CorruptedBytesAreReportedRatherThanReturnedAsData()
        {
            byte[] block = Build(0x1111AAAA, 0x2222BBBB, 277);
            block[0x21] ^= 0xFF;   // flip a bit inside the encrypted region

            var mon = Gen3PokemonParser.Decode(block);

            Assert.NotNull(mon);
            Assert.True(mon!.IsCorrupt);
        }

        [Fact]
        public void PartyRecordCarriesPp()
        {
            // A non-zero key (pid ^ otId) and order 7 (pid % 24), so the Attacks block is neither in place nor in clear.
            var mon = Gen3PokemonParser.Decode(Build(0x12345607, 0x0BADF00D, 283, pp: [35, 0, 10, 5]))!;

            Assert.False(mon.IsCorrupt);
            Assert.Equal([35, 0, 10, 5], mon.Moves.Select(m => (int)m.PP));
        }

        [Fact]
        public void BoxSizedBlockParsesWithoutBattleStats()
        {
            var mon = Gen3PokemonParser.Decode(Build(0x33334444, 0x55556666, 277, partySized: false))!;

            Assert.False(mon.IsCorrupt);
            Assert.Equal(252, mon.Species);
            Assert.Equal(0, mon.Level);   // not present in a box-sized block
        }

        [Theory]
        // Every Hoenn species, internal index to National Dex, written out from pokeruby's
        // include/constants/species.h (SPECIES_NAME paired with NATIONAL_DEX_NAME). Kept as its own
        // copy of the header rather than read from the parser's table.
        [InlineData(277, 252)] // Treecko
        [InlineData(278, 253)] // Grovyle
        [InlineData(279, 254)] // Sceptile
        [InlineData(280, 255)] // Torchic
        [InlineData(281, 256)] // Combusken
        [InlineData(282, 257)] // Blaziken
        [InlineData(283, 258)] // Mudkip
        [InlineData(284, 259)] // Marshtomp
        [InlineData(285, 260)] // Swampert
        [InlineData(286, 261)] // Poochyena
        [InlineData(287, 262)] // Mightyena
        [InlineData(288, 263)] // Zigzagoon
        [InlineData(289, 264)] // Linoone
        [InlineData(290, 265)] // Wurmple
        [InlineData(291, 266)] // Silcoon
        [InlineData(292, 267)] // Beautifly
        [InlineData(293, 268)] // Cascoon
        [InlineData(294, 269)] // Dustox
        [InlineData(295, 270)] // Lotad
        [InlineData(296, 271)] // Lombre
        [InlineData(297, 272)] // Ludicolo
        [InlineData(298, 273)] // Seedot
        [InlineData(299, 274)] // Nuzleaf
        [InlineData(300, 275)] // Shiftry
        [InlineData(301, 290)] // Nincada
        [InlineData(302, 291)] // Ninjask
        [InlineData(303, 292)] // Shedinja
        [InlineData(304, 276)] // Taillow
        [InlineData(305, 277)] // Swellow
        [InlineData(306, 285)] // Shroomish
        [InlineData(307, 286)] // Breloom
        [InlineData(308, 327)] // Spinda
        [InlineData(309, 278)] // Wingull
        [InlineData(310, 279)] // Pelipper
        [InlineData(311, 283)] // Surskit
        [InlineData(312, 284)] // Masquerain
        [InlineData(313, 320)] // Wailmer
        [InlineData(314, 321)] // Wailord
        [InlineData(315, 300)] // Skitty
        [InlineData(316, 301)] // Delcatty
        [InlineData(317, 352)] // Kecleon
        [InlineData(318, 343)] // Baltoy
        [InlineData(319, 344)] // Claydol
        [InlineData(320, 299)] // Nosepass
        [InlineData(321, 324)] // Torkoal
        [InlineData(322, 302)] // Sableye
        [InlineData(323, 339)] // Barboach
        [InlineData(324, 340)] // Whiscash
        [InlineData(325, 370)] // Luvdisc
        [InlineData(326, 341)] // Corphish
        [InlineData(327, 342)] // Crawdaunt
        [InlineData(328, 349)] // Feebas
        [InlineData(329, 350)] // Milotic
        [InlineData(330, 318)] // Carvanha
        [InlineData(331, 319)] // Sharpedo
        [InlineData(332, 328)] // Trapinch
        [InlineData(333, 329)] // Vibrava
        [InlineData(334, 330)] // Flygon
        [InlineData(335, 296)] // Makuhita
        [InlineData(336, 297)] // Hariyama
        [InlineData(337, 309)] // Electrike
        [InlineData(338, 310)] // Manectric
        [InlineData(339, 322)] // Numel
        [InlineData(340, 323)] // Camerupt
        [InlineData(341, 363)] // Spheal
        [InlineData(342, 364)] // Sealeo
        [InlineData(343, 365)] // Walrein
        [InlineData(344, 331)] // Cacnea
        [InlineData(345, 332)] // Cacturne
        [InlineData(346, 361)] // Snorunt
        [InlineData(347, 362)] // Glalie
        [InlineData(348, 337)] // Lunatone
        [InlineData(349, 338)] // Solrock
        [InlineData(350, 298)] // Azurill
        [InlineData(351, 325)] // Spoink
        [InlineData(352, 326)] // Grumpig
        [InlineData(353, 311)] // Plusle
        [InlineData(354, 312)] // Minun
        [InlineData(355, 303)] // Mawile
        [InlineData(356, 307)] // Meditite
        [InlineData(357, 308)] // Medicham
        [InlineData(358, 333)] // Swablu
        [InlineData(359, 334)] // Altaria
        [InlineData(360, 360)] // Wynaut
        [InlineData(361, 355)] // Duskull
        [InlineData(362, 356)] // Dusclops
        [InlineData(363, 315)] // Roselia
        [InlineData(364, 287)] // Slakoth
        [InlineData(365, 288)] // Vigoroth
        [InlineData(366, 289)] // Slaking
        [InlineData(367, 316)] // Gulpin
        [InlineData(368, 317)] // Swalot
        [InlineData(369, 357)] // Tropius
        [InlineData(370, 293)] // Whismur
        [InlineData(371, 294)] // Loudred
        [InlineData(372, 295)] // Exploud
        [InlineData(373, 366)] // Clamperl
        [InlineData(374, 367)] // Huntail
        [InlineData(375, 368)] // Gorebyss
        [InlineData(376, 359)] // Absol
        [InlineData(377, 353)] // Shuppet
        [InlineData(378, 354)] // Banette
        [InlineData(379, 336)] // Seviper
        [InlineData(380, 335)] // Zangoose
        [InlineData(381, 369)] // Relicanth
        [InlineData(382, 304)] // Aron
        [InlineData(383, 305)] // Lairon
        [InlineData(384, 306)] // Aggron
        [InlineData(385, 351)] // Castform
        [InlineData(386, 313)] // Volbeat
        [InlineData(387, 314)] // Illumise
        [InlineData(388, 345)] // Lileep
        [InlineData(389, 346)] // Cradily
        [InlineData(390, 347)] // Anorith
        [InlineData(391, 348)] // Armaldo
        [InlineData(392, 280)] // Ralts
        [InlineData(393, 281)] // Kirlia
        [InlineData(394, 282)] // Gardevoir
        [InlineData(395, 371)] // Bagon
        [InlineData(396, 372)] // Shelgon
        [InlineData(397, 373)] // Salamence
        [InlineData(398, 374)] // Beldum
        [InlineData(399, 375)] // Metang
        [InlineData(400, 376)] // Metagross
        [InlineData(401, 377)] // Regirock
        [InlineData(402, 378)] // Regice
        [InlineData(403, 379)] // Registeel
        [InlineData(404, 382)] // Kyogre
        [InlineData(405, 383)] // Groudon
        [InlineData(406, 384)] // Rayquaza
        [InlineData(407, 380)] // Latias
        [InlineData(408, 381)] // Latios
        [InlineData(409, 385)] // Jirachi
        [InlineData(410, 386)] // Deoxys
        [InlineData(411, 358)] // Chimecho
        public void HoennInternalIndicesMapToNationalDex(int internalIndex, int expectedNational)
        {
            Assert.Equal(expectedNational, Gen3PokemonParser.ToNationalDex((ushort)internalIndex));
        }

        [Theory]
        [InlineData(1)]
        [InlineData(251)]
        public void KantoAndJohtoKeepTheirDexNumbers(int index)
        {
            Assert.Equal(index, Gen3PokemonParser.ToNationalDex((ushort)index));
            Assert.Equal(index, Gen3PokemonParser.ToInternalSpecies((ushort)index));
        }

        [Theory]
        [InlineData(252)]
        [InlineData(276)]
        [InlineData(412)]   // SPECIES_EGG
        [InlineData(439)]   // the last Unown form
        public void IndicesThatAreNotSpeciesConvertToZero(int internalIndex)
        {
            Assert.Equal(0, Gen3PokemonParser.ToNationalDex((ushort)internalIndex));
        }

        [Theory]
        [InlineData(0)]
        [InlineData(387)]
        public void DexNumbersOutsideGen3HaveNoInternalIndex(int nationalDex)
        {
            Assert.Equal(0, Gen3PokemonParser.ToInternalSpecies((ushort)nationalDex));
        }

        [Fact]
        public void HoennIndicesMapOntoEveryHoennDexNumberOnce()
        {
            var mapped = Enumerable.Range(277, 135)
                .Select(i => (int)Gen3PokemonParser.ToNationalDex((ushort)i))
                .OrderBy(n => n);

            Assert.Equal(Enumerable.Range(252, 135), mapped);
        }

        [Fact]
        public void ConversionRoundTripsBothWays()
        {
            foreach (int i in Enumerable.Range(277, 135))
            {
                Assert.Equal(i, Gen3PokemonParser.ToInternalSpecies(Gen3PokemonParser.ToNationalDex((ushort)i)));
            }
            foreach (int n in Enumerable.Range(1, 386))
            {
                Assert.Equal(n, Gen3PokemonParser.ToNationalDex(Gen3PokemonParser.ToInternalSpecies((ushort)n)));
            }
        }
    }
}
