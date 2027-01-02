using Microsoft.AspNetCore.Mvc;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Milestones;

namespace ShinyBotHunter.Controllers
{
    [ApiController]
    [Route("api")]
    public class BotController : ControllerBase
    {
        private BotService botService;

        public BotController(BotService botService)
        {
            this.botService = botService;
        }

        [HttpGet("getTopLevelActions")]
        public ActionResult<EventArgumentOptions[]> GetTopLevelActions()
        {
            return Ok(botService.GetTopLevelOptions());
        }

        [HttpPost("startTopLevelAction")]
        public async Task<ActionResult<Dictionary<int, EmulatorState>>> StartTopLevelAction([FromBody] NewEventArguments args)
        {
            return Ok(await botService.ExecuteNewBotOrSpecialEvent(args));
        }

        [HttpGet("bot/getDashboardState")]
        public ActionResult<Dictionary<int, EmulatorState>> GetDashboardState()
        {
            var state = botService.GetBotDashboardState();
            return Ok(state);
        }

        [HttpGet("bot/getPickupItems")]
        public ActionResult<List<PickupItemsResponse>> GetPickupItems([FromServices] PickupTally pickupTally) => Ok(pickupTally.Read());

        [HttpGet("bot/getBotActions/{pos}")]
        public async Task<ActionResult<EventArgumentOptions>> GetBotActions(int pos, [FromServices] MongoHuntPlanDao plans)
            => Ok((await botService.GetBotActionsWithSavedPlansAsync(pos, plans)).ToArray());

        [HttpGet("bot/milestones/{pos}")]
        public async Task<ActionResult<BotMilestones>> GetMilestones(int pos)
            => await botService.GetMilestonesAsync(pos) is { } milestones ? Ok(milestones) : NotFound();

        [HttpGet("bot/getParty/{pos}")]
        public async Task<ActionResult<List<PartySlotInfo>>> GetParty(int pos)
        {
            return Ok(await botService.ReloadPartyAsync(pos));
        }

        [HttpGet("bot/phoneStonesEstimate/{pos}")]
        public async Task<ActionResult<PhoneStonesEstimate>> GetPhoneStonesEstimate(int pos, int leaf = 0, int fire = 0)
            => Ok(await botService.EstimatePhoneStonesAsync(pos, leaf, fire));

        [HttpGet("bot/centerWarning/{pos}")]
        public async Task<ActionResult<string>> GetCenterWarning(int pos, int? map = null, int? x = null, int? y = null)
        {
            (int Map, int X, int Y)? anchor = (map, x, y) switch
            {
                ({ } m, { } tileX, { } tileY) => (m, tileX, tileY),
                (null, null, null) => null,
                _ => throw new ArgumentException("Send map, x and y together, or none of them."),
            };
            return await botService.CenterWarningAsync(pos, anchor) is { } warning ? Content(warning) : NoContent();
        }

        [HttpGet("bot/resync/{pos}")]
        public async Task<ActionResult<ResyncDraft>> GetResync(int pos) => Ok(await botService.ResyncAsync(pos));

        [HttpPost("bot/resync/{pos}")]
        public async Task<ActionResult<ResyncDraft>> CommitResync(int pos, [FromBody] List<ResyncChange> reviewed) => Ok(await botService.ResyncAsync(pos, reviewed));

        [HttpPost("bot/startAction/{pos}")]
        public async Task<ActionResult<Dictionary<int, EmulatorState>>> StartAction(int pos, [FromBody] NewEventArguments args)
        {
            return Ok(await botService.ExecuteEvent(pos, args));
        }

        [HttpPost("bot/cancelAction")]
        public async Task<ActionResult<Dictionary<int, EmulatorState>>> CancelAction([FromBody] int pos)
        {
            return Ok(await botService.CancelBotOrEventAsync(pos));
        }
    }
}
