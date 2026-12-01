using Microsoft.Extensions.Options;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Scripts;
using ShinyBotHunter.Scripts.Maps;
using ShinyBotHunter.Scripts.Milestones;
using ShinyBotHunter.Service.Pointers;

namespace ShinyBotHunter.Tools
{
    public static class SetupCommands
    {
        // Returns false when args name no setup command, so the caller starts the host.
        public static async Task<bool> TryRunAsync(string[] args)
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
                        .AddUserSecrets<Startup>()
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
                        Console.Error.WriteLine("Usage: --generatemapdatahgss <romDataDir> <decompDir> <headerCsv> <outputDir>");
                        Environment.ExitCode = 1;
                        return true;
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
                        Console.Error.WriteLine("Usage: --generatemapdatars <pokerubyDir> <outputDir>");
                        Environment.ExitCode = 1;
                        return true;
                    }
                    new RsMapProcessor(args[1], args[2]).Generate();
                    return true;
                case "--generatemilestoneshgss":
                    if (args.Length < 3)
                    {
                        Console.Error.WriteLine("Usage: --generatemilestoneshgss <pokeheartgoldDir> <outputDir>");
                        Environment.ExitCode = 1;
                        return true;
                    }
                    await new HgssMilestoneProcessor(args[1], args[2]).Generate();
                    return true;
                case "--generatemilestoners":
                    if (args.Length < 3)
                    {
                        Console.Error.WriteLine("Usage: --generatemilestoners <pokerubyDir> <outputDir>");
                        Environment.ExitCode = 1;
                        return true;
                    }
                    new RsMilestoneProcessor(args[1], args[2]).Generate();
                    return true;
                case "--repairrsspecies":
                    if (args.Length < 2)
                    {
                        Console.Error.WriteLine("Usage: --repairrsspecies <cutoff> [--apply]");
                        Environment.ExitCode = 1;
                        return true;
                    }
                    var repairConfig = new ConfigurationBuilder()
                        .AddJsonFile("appsettings.json", optional: false)
                        .AddUserSecrets<Startup>()
                        .Build();
                    // No offset in the cut-off means local time.
                    var cutoff = DateTimeOffset.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture);
                    await RsSpeciesRepair.RunAsync(repairConfig, cutoff, args.Skip(2).Contains("--apply"));
                    return true;
                default:
                    return false;
            }
        }
    }
}
