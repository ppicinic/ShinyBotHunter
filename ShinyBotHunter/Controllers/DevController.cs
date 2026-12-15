using ShinyBotHunter.BotControl;
using Microsoft.AspNetCore.Mvc;

namespace ShinyBotHunter.Controllers
{
    public record MacroRecordStopRequest(string? name);

    // Every action 404s unless EnableMacroRecording is on: hiding the dashboard tab is cosmetic, this is the guard.
    [ApiController]
    [Route("api")]
    public class DevController : ControllerBase
    {
        private readonly MacroRecordingService macroRecordingService;
        private readonly LocationService locationService;

        public DevController(MacroRecordingService macroRecordingService, LocationService locationService)
        {
            this.macroRecordingService = macroRecordingService;
            this.locationService = locationService;
        }

        [HttpGet("dev/location/{pos}")]
        public async Task<ActionResult<LocationInfo>> GetLocation(int pos)
        {
            if (!locationService.Enabled) return NotFound();

            return Ok(await locationService.GetLocationAsync(pos));
        }

        [HttpPost("dev/macroRecord/start/{pos}")]
        public async Task<IActionResult> StartRecording(int pos, CancellationToken ct)
        {
            if (!macroRecordingService.Enabled) return NotFound();

            await macroRecordingService.StartAsync(pos, ct);
            return Ok();
        }

        [HttpPost("dev/macroRecord/stop/{pos}")]
        public async Task<ActionResult<MacroRecordResult>> StopRecording(
            int pos, [FromBody] MacroRecordStopRequest request, CancellationToken ct)
        {
            if (!macroRecordingService.Enabled) return NotFound();

            return Ok(await macroRecordingService.StopAsync(pos, request?.name ?? "RecordedMacro", ct));
        }

        [HttpGet("dev/macroRecord/status/{pos}")]
        public async Task<ActionResult<MacroRecordStatus>> RecordingStatus(int pos, CancellationToken ct)
        {
            if (!macroRecordingService.Enabled) return NotFound();

            return Ok(await macroRecordingService.GetStatusAsync(pos, ct));
        }
    }
}
