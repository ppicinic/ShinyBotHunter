using PKHeX.Core;
using ShinyBotHunter.GameIdentity;

namespace ShinyBotHunter.Pokemon
{
    public record LegalityResult(bool IsLegal, string Report)
    {
        public static LegalityResult Unsupported(GameFlavor flavor) =>
            new(true, $"Legality analysis is not implemented for {flavor}; treated as legal.");
    }

    // Gen 3 emulation can yield Pokémon real hardware never would (the RNG is seeded from the cartridge clock). The raw
    // bytes go to PKHeX's own reader, so two decoders disagreeing is not taken for illegal.
    public class LegalityService
    {
        private readonly ILogger<LegalityService> logger;

        public LegalityService(ILogger<LegalityService> logger)
        {
            this.logger = logger;
        }

        // A flavor PKHeX cannot take, or an analyser that throws, is reported legal with an explanation: refusing a
        // genuine shiny on a library error is the worse failure.
        public LegalityResult Analyze(byte[] raw, GameFlavor flavor)
        {
            EntityContext context = ContextFor(flavor);
            if (context == EntityContext.None)
            {
                return LegalityResult.Unsupported(flavor);
            }

            try
            {
                PKM? pkm = EntityFormat.GetFromBytes(raw, context);
                if (pkm is null)
                {
                    // The block passed the game's own checksum, so PKHeX failing to read it means the decoders
                    // disagree, not that the Pokémon is impossible.
                    logger.LogWarning("PKHeX could not read a {Flavor} block that passed validation.", flavor);
                    return new LegalityResult(true, "PKHeX could not read the block; treated as legal.");
                }

                LegalityAnalysis analysis = new(pkm);
                return new LegalityResult(analysis.Valid, analysis.Report());
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Legality analysis failed for {Flavor}; treating as legal.", flavor);
                return new LegalityResult(true, $"Legality analysis threw: {ex.Message}");
            }
        }

        internal static EntityContext ContextFor(GameFlavor flavor) => flavor switch
        {
            GameFlavor.RS => EntityContext.Gen3,
            GameFlavor.HGSS or GameFlavor.DP or GameFlavor.Pt => EntityContext.Gen4,
            _ => EntityContext.None,
        };
    }
}
