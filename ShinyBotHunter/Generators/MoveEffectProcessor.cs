using Newtonsoft.Json;

namespace ShinyBotHunter.Generators
{
    public static class MoveEffectProcessor
    {
        private const int Moves = 468;
        private const int MoveBytes = 16;

        public static void Generate(string pokeheartgoldDir, string outputDir)
        {
            byte[] narc = File.ReadAllBytes(Path.Combine(pokeheartgoldDir, "files", "poketool", "waza", "waza_tbl.narc"));
            int entries = narc.AsSpan().IndexOf("GMIF"u8) + 8;
            var effects = Enumerable.Range(0, Moves).Select(move => BitConverter.ToUInt16(narc, entries + move * MoveBytes));
            File.WriteAllText(Path.Combine(outputDir, "move-effects.json"), JsonConvert.SerializeObject(effects));
        }
    }
}
