using ShinyBotHunter.Games;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Tests
{
    public class Gen4BattlePokemonParserTests
    {
        private static byte[] Struct(params (int Offset, byte[] Bytes)[] fields)
        {
            byte[] data = new byte[0xC0];
            foreach ((int offset, byte[] bytes) in fields) bytes.CopyTo(data, offset);
            return data;
        }

        private static byte[] U16(params ushort[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

        private static BattlePokemon Parse(byte[] data) => new Gen4BattlePokemonParser().ParseBattlePokemon(data, new PokemonData());

        [Fact]
        public void ParsesTheResearchDocsCaterpie()
        {
            BattlePokemon caterpie = Parse(Struct((0x00, U16(10)), (0x0C, U16(33, 81, 450, 0)), (0x34, [15]), (0x4C, [39]), (0x50, [39])));

            Assert.Equal(10, caterpie.Species);
            Assert.Equal(new ushort[] { 33, 81, 450, 0 }, caterpie.MoveIds);
            Assert.Equal(15, caterpie.Level);
            Assert.Equal((39, 39), (caterpie.HP, caterpie.MaxHP));
            Assert.Equal(0u, caterpie.Status);
        }

        [Fact]
        public void ParsesTheLeadsMovesAndPP()
        {
            BattlePokemon lead = Parse(Struct((0x0C, U16(206, 147, 98, 172)), (0x2C, [40, 15, 30, 25])));

            Assert.Equal(new ushort[] { 206, 147, 98, 172 }, lead.MoveIds);
            Assert.Equal(new byte[] { 40, 15, 30, 25 }, lead.MovePP);
        }

        [Theory]
        [InlineData(4)]
        [InlineData(0x40)]
        public void ParsesStatus(byte status)
        {
            Assert.Equal(status, Parse(Struct((0x6C, [status]))).Status);
        }

        [Fact]
        public void ParsesStatus2AndTheMoveLocks()
        {
            BattlePokemon pokemon = Parse(Struct(
                (0x70, BitConverter.GetBytes(0x01000007u)), (0x88, BitConverter.GetBytes(0xFFFFFBFFu)), (0xA8, U16(95, 1, 147)), (0xB8, U16(206))));

            Assert.Equal(0x01000007u, pokemon.Status2);
            Assert.Equal(3, pokemon.TauntTurns);
            Assert.Equal(95, pokemon.DisabledMove);
            Assert.Equal(147, pokemon.EncoredMove);
            Assert.Equal(206, pokemon.MoveNoChoice);
        }

        [Fact]
        public void ParsesTheFiveStats()
        {
            BattlePokemon pokemon = Parse(Struct((0x02, U16(301, 302, 303, 304, 305))));

            Assert.Equal((301, 302, 303, 304, 305), (pokemon.Attack, pokemon.Defense, pokemon.Speed, pokemon.SpAttack, pokemon.SpDefense));
        }

        [Fact]
        public void ParsesStagesTypesAbilityAndItem()
        {
            BattlePokemon pokemon = Parse(Struct((0x18, [6, 6, 6, 5, 8, 6, 6, 6]), (0x24, [10, 3]), (0x27, [66]), (0x78, U16(260))));

            Assert.Equal(new sbyte[] { 0, 0, 0, -1, 2, 0, 0, 0 }, pokemon.StatStages);
            Assert.Equal((10, 3), (pokemon.Type1, pokemon.Type2));
            Assert.Equal(66, pokemon.Ability);
            Assert.Equal(260, pokemon.HeldItem);
        }
    }
}
