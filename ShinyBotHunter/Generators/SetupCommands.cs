using CmdScale.EntityFrameworkCore.TimescaleDB;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Options;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Generators.Maps;
using ShinyBotHunter.Generators.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence.PostgreSQL;

namespace ShinyBotHunter.Generators
{
    public static class SetupCommands
    {
        // Returns false when args name no setup command, so the caller starts the host.
        public static async Task<bool> TryRunAsync(string[] args, Func<string[], IConfiguration> readConfiguration, Func<ILoggingBuilder, IConfiguration, string?> configureLogging)
        {
            if (args.Length == 0)
            {
                return false;
            }
            switch (args[0].ToLower())
            {
                case "--parseitemsprites":
                case "--parsepokeapi":
                    var config = new ConfigurationBuilder()
                        .AddJsonFile("appsettings.json", optional: false)
                        .AddUserSecrets(typeof(SetupCommands).Assembly)
                        .Build();
                    var settings = config.GetSection("ApplicationSettings").Get<ApplicationSettings>()!;
                    var parser = new PokeApiParser(Options.Create(settings));
                    if (args[0].ToLower() == "--parsepokeapi")
                    {
                        await parser.ScrapePokeApi();
                    }
                    await parser.ScrapeItemSprites();
                    return true;
                case "--generatemapdatahgss":
                    if (args.Length < 5)
                    {
                        return Usage("--generatemapdatahgss <romDataDir> <decompDir> <headerCsv> <outputDir>");
                    }
                    string romDataDir = args[1];
                    string decompDir = args[2];
                    string headerCsv = args[3];
                    string outputDir = args[4];
                    var maps = new MapProcessor(romDataDir, decompDir, outputDir);
                    maps.ExtractMovePermissionsFile();
                    new MatrixProcessor(headerCsv, romDataDir, outputDir).GenerateAllMaps();
                    maps.GenerateMapFiles();
                    var mapService = new MapService(HgssProfile.DataDirectory);
                    var graphService = new GraphService(HgssProfile.DataDirectory);
                    var table = new HgssPointerService();
                    var pathfinding = new PathfindingService(mapService, graphService, table.TrainerX, table.TrainerY, table.Anchor, table.MapIdOffset);
                    await new GraphProcessor(mapService, pathfinding, outputDir).CreateBaseGraph();
                    return true;
                case "--generatemapdatars":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemapdatars <pokerubyDir> <outputDir>");
                    }
                    new RsMapProcessor(args[1], args[2]).Generate();
                    return true;
                case "--generatemapdatadp":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemapdatadp <pokediamondDir> <outputDir>");
                    }
                    return Print(new DpMapProcessor(PokediamondReader.Read(args[1]), args[2]).Generate());
                case "--generatemapdatapt":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemapdatapt <pokeplatinumDir> <outputDir>");
                    }
                    return Print(new DpMapProcessor(PokeplatinumReader.Read(args[1]), args[2]).Generate());
                case "--generatemilestoneshgss":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemilestoneshgss <pokeheartgoldDir> <outputDir>");
                    }
                    await new HgssMilestoneProcessor(args[1], args[2]).Generate();
                    return true;
                case "--generatemoveeffectshgss":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemoveeffectshgss <pokeheartgoldDir> <outputDir>");
                    }
                    MoveEffectProcessor.Generate(args[1], args[2]);
                    return true;
                case "--generatemilestoners":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemilestoners <pokerubyDir> <outputDir>");
                    }
                    new RsMilestoneProcessor(args[1], args[2]).Generate();
                    return true;
                case "--generatemilestonesdp":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemilestonesdp <pokediamondDir> <outputDir>");
                    }
                    return Print(await new DpMilestoneProcessor(PokediamondReader.Read(args[1]), args[2]).Generate());
                case "--generatemilestonespt":
                    if (args.Length < 3)
                    {
                        return Usage("--generatemilestonespt <pokeplatinumDir> <outputDir>");
                    }
                    return Print(await new DpMilestoneProcessor(PokeplatinumReader.Read(args[1]), args[2]).Generate());
                case "--rebuildcounts":
                    var countsConfig = readConfiguration(args[1..]);
                    using (var loggerFactory = LoggerFactory.Create(b => configureLogging(b, countsConfig)))
                    {
                        var options = new DbContextOptionsBuilder<PokemonDbContext>()
                            .UseNpgsql(countsConfig.GetConnectionString("DefaultConnection"))
                            .UseTimescaleDb()
                            .Options;
                        var dao = new PostgreSQLEncounterDao(new PooledDbContextFactory<PokemonDbContext>(options), loggerFactory.CreateLogger<PostgreSQLEncounterDao>());
                        await dao.RebuildCountsAsync();
                    }
                    return true;
                default:
                    return false;
            }
        }

        private static bool Print(string report)
        {
            Console.WriteLine(report);
            return true;
        }

        private static bool Usage(string line)
        {
            Console.Error.WriteLine($"Usage: {line}");
            Environment.ExitCode = 1;
            return true;
        }
    }
}
