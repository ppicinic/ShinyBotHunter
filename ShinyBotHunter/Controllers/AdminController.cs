using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;

namespace ShinyBotHunter.Controllers
{
    public record GamePhaseRaw(string game, string phase, string? gameName, bool followsHunt = false);
    [ApiController]
    [Route("api")]
    public class AdminController : ControllerBase
    {
        private AdminService adminService;
        private PhaseInfoService phaseInfoService;
        private RomInfoService romInfoService;
        private bool macroRecordingEnabled;
        public AdminController(AdminService adminService, PhaseInfoService phaseInfoService, RomInfoService romInfoService, IOptions<ApplicationSettings> appSettings)
        {
            this.adminService = adminService;
            this.phaseInfoService = phaseInfoService;
            this.romInfoService = romInfoService;
            this.macroRecordingEnabled = appSettings.Value.EnableMacroRecording;
        }

        
        [HttpPost("subcribeGamePhase")]
        public async Task<IActionResult> SubscribeGamePhase([FromBody] GamePhaseRaw gamePhase)
        {
            if (gamePhase.followsHunt && gamePhase.gameName == null)
            {
                return BadRequest("A card that follows the hunt needs a game file.");
            }
            await adminService.SubscribeGamePhaseAsync(gamePhase.game, gamePhase.phase, gamePhase.gameName, gamePhase.followsHunt);
            return Ok();
        }

        [HttpPost("unsubcribeGamePhase")]
        public async Task<IActionResult> UnsubscribeGamePhase([FromBody] GamePhaseRaw gamePhase)
        {
            await adminService.UnsubscribeGamePhaseAsync(gamePhase.game, gamePhase.phase, gamePhase.gameName, gamePhase.followsHunt);
            return Ok();
        }

        [HttpPost("updateRecentEncounterConfig")]
        public async Task<IActionResult> UpdateRecentEncounterConfig([FromBody] int recountEncounterCount)
        {
            await adminService.UpdateRecentEncounterCount(recountEncounterCount);
            return Ok();
        }

        [HttpPost("updateRecentEncounterWindows")]
        public async Task<IActionResult> UpdateRecentEncounterWindows([FromBody] RecentWindow[] windows)
        {
            string? refused = await adminService.SetRecentWindowsAsync(windows);
            return refused == null ? Ok() : BadRequest(refused);
        }

        [HttpPost("admin/pickupGameFiles/add")]
        public async Task<IActionResult> AddPickupGameFile([FromBody] string gameFileName)
        {
            RomInfo? rom = romInfoService.GetByHandle(gameFileName);
            if (rom == null)
            {
                return BadRequest($"The bot does not know the game file '{gameFileName}'.");
            }
            await adminService.AddPickupGameFileAsync(rom.Handle);
            return Ok();
        }

        // No ROM check, so a game file whose ROM has left the folder can still be removed.
        [HttpPost("admin/pickupGameFiles/remove")]
        public async Task<IActionResult> RemovePickupGameFile([FromBody] string gameFileName)
        {
            await adminService.RemovePickupGameFileAsync(gameFileName);
            return Ok();
        }

        [HttpPost("admin/appearance")]
        public async Task<IActionResult> SetAppearance([FromBody] Appearance appearance)
        {
            await adminService.SetAppearanceAsync(appearance);
            return Ok();
        }

        [HttpGet("metadata")]
        public ActionResult<AdminMetadata> GetMetadata()
        {
            GameFlavor[] gameFlavors = Enum.GetValues<GameFlavor>();
            var phases = this.phaseInfoService.GetAllPhases(gameFlavors);
            AdminMetadata metadata = new AdminMetadata()
            {
                Games = gameFlavors.Select(x => new KeyValuePair<string, GameMetadata>(x.ToString(), new GameMetadata() { Phases = phases[x] })).ToDictionary(),
                MacroRecordingEnabled = macroRecordingEnabled
            };
            return Ok(metadata);
        }

        [HttpGet("getAllGames")]
        public ActionResult<GameRomInfo[]> GetAllGames() => Ok(Describe(romInfoService.GetAll()));

        // Rescans and rehashes the ROM folder; scanning reads every ROM, so it runs only at startup and on request.
        [HttpPost("refreshGames")]
        public async Task<ActionResult<GameRomInfo[]>> RefreshGames()
            => Ok(Describe(await romInfoService.RefreshAsync()));

        private static GameRomInfo[] Describe(IEnumerable<RomInfo> roms)
        {
            return roms
                .Select(r => new GameRomInfo
                {
                    Handle = r.Handle,
                    Console = r.Console.ToString(),
                    Flavor = r.Flavor?.ToString(),
                    GameName = r.GameName,
                    GameCode = r.GameCode,
                    Language = r.Language,
                    Revision = r.Revision,
                    DisplayName = r.DisplayName,
                    RevisionSupport = r.RevisionSupport.ToString(),
                })
                .ToArray();
        }
    }

    public class AdminMetadata
    {
        public Dictionary<string, GameMetadata> Games { get; set; } = null!;

        public bool MacroRecordingEnabled { get; set; }
    }

    public class GameMetadata
    {
        public PhaseInfo[] Phases { get;set; } = null!;
    }

    public class GameRomInfo
    {
        public string Handle { get; set; } = null!;
        public string Console { get; set; } = null!;
        public string? Flavor { get; set; }
        public string GameName { get; set; } = null!;
        public string GameCode { get; set; } = null!;
        public string Language { get; set; } = null!;
        public int Revision { get; set; }
        public string DisplayName { get; set; } = null!;
        public string RevisionSupport { get; set; } = null!;
    }
}
