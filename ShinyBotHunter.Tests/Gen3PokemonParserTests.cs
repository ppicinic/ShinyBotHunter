using ShinyBotHunter.Games.Rs;

namespace ShinyBotHunter.Tests
{
    // ApiHawk's validator mirrors this crypto but targets net48 against BizHawk, so the Gen 3 crypto is proven here.
    public class Gen3PokemonParserTests
    {
        // Transcribed from pokebot-gen3's POKEMON_DATA_SUBSTRUCTS_ORDER, not copied from the parser: a round trip
        // shares the table with the decoder and passes with any permutation, so only the pin test catches a wrong row.
        private static readonly int[][] ReferenceSubstructOrder =
        {
            new[] { 0, 1, 2, 3 }, new[] { 0, 1, 3, 2 }, new[] { 0, 2, 1, 3 }, new[] { 0, 3, 1, 2 },
            new[] { 0, 2, 3, 1 }, new[] { 0, 3, 2, 1 }, new[] { 1, 0, 2, 3 }, new[] { 1, 0, 3, 2 },
            new[] { 2, 0, 1, 3 }, new[] { 3, 0, 1, 2 }, new[] { 2, 0, 3, 1 }, new[] { 3, 0, 2, 1 },
            new[] { 1, 2, 0, 3 }, new[] { 1, 3, 0, 2 }, new[] { 2, 1, 0, 3 }, new[] { 3, 1, 0, 2 },
            new[] { 2, 3, 0, 1 }, new[] { 3, 2, 0, 1 }, new[] { 1, 2, 3, 0 }, new[] { 1, 3, 2, 0 },
            new[] { 2, 1, 3, 0 }, new[] { 3, 1, 2, 0 }, new[] { 2, 3, 1, 0 }, new[] { 3, 2, 1, 0 },
        };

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
            // A wrong table fails silently: the checksum is blind to block order, so whatever block lands in Growth is
            // read as the species (live: a Nidorino from move 33, Tackle, and species-0 mons from the zeroed EV block).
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
            // PID A705319E is order 22, a row a lexicographic table gets wrong; live, a Mudkip (283) read as Nidorino.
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
            block[0x21] ^= 0xFF;   // flip a byte inside the encrypted region

            var mon = Gen3PokemonParser.Decode(block);

            Assert.NotNull(mon);
            Assert.True(mon!.IsCorrupt);
        }

        [Fact]
        public void PartyRecordCarriesPp()
        {
            // A non-zero key (pid ^ otId) and order 7 (pid % 24): the Attacks block is neither in place nor in clear.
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
        // Every Hoenn species, internal index to National Dex, from pokeruby's include/constants/species.h
        // (SPECIES_NAME paired with NATIONAL_DEX_NAME); a copy of the header, not read from the parser's table.
        [InlineData(277, 252)]
        [InlineData(278, 253)]
        [InlineData(279, 254)]
        [InlineData(280, 255)]
        [InlineData(281, 256)]
        [InlineData(282, 257)]
        [InlineData(283, 258)]
        [InlineData(284, 259)]
        [InlineData(285, 260)]
        [InlineData(286, 261)]
        [InlineData(287, 262)]
        [InlineData(288, 263)]
        [InlineData(289, 264)]
        [InlineData(290, 265)]
        [InlineData(291, 266)]
        [InlineData(292, 267)]
        [InlineData(293, 268)]
        [InlineData(294, 269)]
        [InlineData(295, 270)]
        [InlineData(296, 271)]
        [InlineData(297, 272)]
        [InlineData(298, 273)]
        [InlineData(299, 274)]
        [InlineData(300, 275)]
        [InlineData(301, 290)]
        [InlineData(302, 291)]
        [InlineData(303, 292)]
        [InlineData(304, 276)]
        [InlineData(305, 277)]
        [InlineData(306, 285)]
        [InlineData(307, 286)]
        [InlineData(308, 327)]
        [InlineData(309, 278)]
        [InlineData(310, 279)]
        [InlineData(311, 283)]
        [InlineData(312, 284)]
        [InlineData(313, 320)]
        [InlineData(314, 321)]
        [InlineData(315, 300)]
        [InlineData(316, 301)]
        [InlineData(317, 352)]
        [InlineData(318, 343)]
        [InlineData(319, 344)]
        [InlineData(320, 299)]
        [InlineData(321, 324)]
        [InlineData(322, 302)]
        [InlineData(323, 339)]
        [InlineData(324, 340)]
        [InlineData(325, 370)]
        [InlineData(326, 341)]
        [InlineData(327, 342)]
        [InlineData(328, 349)]
        [InlineData(329, 350)]
        [InlineData(330, 318)]
        [InlineData(331, 319)]
        [InlineData(332, 328)]
        [InlineData(333, 329)]
        [InlineData(334, 330)]
        [InlineData(335, 296)]
        [InlineData(336, 297)]
        [InlineData(337, 309)]
        [InlineData(338, 310)]
        [InlineData(339, 322)]
        [InlineData(340, 323)]
        [InlineData(341, 363)]
        [InlineData(342, 364)]
        [InlineData(343, 365)]
        [InlineData(344, 331)]
        [InlineData(345, 332)]
        [InlineData(346, 361)]
        [InlineData(347, 362)]
        [InlineData(348, 337)]
        [InlineData(349, 338)]
        [InlineData(350, 298)]
        [InlineData(351, 325)]
        [InlineData(352, 326)]
        [InlineData(353, 311)]
        [InlineData(354, 312)]
        [InlineData(355, 303)]
        [InlineData(356, 307)]
        [InlineData(357, 308)]
        [InlineData(358, 333)]
        [InlineData(359, 334)]
        [InlineData(360, 360)]
        [InlineData(361, 355)]
        [InlineData(362, 356)]
        [InlineData(363, 315)]
        [InlineData(364, 287)]
        [InlineData(365, 288)]
        [InlineData(366, 289)]
        [InlineData(367, 316)]
        [InlineData(368, 317)]
        [InlineData(369, 357)]
        [InlineData(370, 293)]
        [InlineData(371, 294)]
        [InlineData(372, 295)]
        [InlineData(373, 366)]
        [InlineData(374, 367)]
        [InlineData(375, 368)]
        [InlineData(376, 359)]
        [InlineData(377, 353)]
        [InlineData(378, 354)]
        [InlineData(379, 336)]
        [InlineData(380, 335)]
        [InlineData(381, 369)]
        [InlineData(382, 304)]
        [InlineData(383, 305)]
        [InlineData(384, 306)]
        [InlineData(385, 351)]
        [InlineData(386, 313)]
        [InlineData(387, 314)]
        [InlineData(388, 345)]
        [InlineData(389, 346)]
        [InlineData(390, 347)]
        [InlineData(391, 348)]
        [InlineData(392, 280)]
        [InlineData(393, 281)]
        [InlineData(394, 282)]
        [InlineData(395, 371)]
        [InlineData(396, 372)]
        [InlineData(397, 373)]
        [InlineData(398, 374)]
        [InlineData(399, 375)]
        [InlineData(400, 376)]
        [InlineData(401, 377)]
        [InlineData(402, 378)]
        [InlineData(403, 379)]
        [InlineData(404, 382)]
        [InlineData(405, 383)]
        [InlineData(406, 384)]
        [InlineData(407, 380)]
        [InlineData(408, 381)]
        [InlineData(409, 385)]
        [InlineData(410, 386)]
        [InlineData(411, 358)]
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
