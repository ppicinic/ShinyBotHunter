using Microsoft.Extensions.Options;
using ShinyBotHunter.Bot;
using ShinyBotHunter.Games;
using ShinyBotHunter.Pathfinding;

namespace ShinyBotHunter.Service
{
    // MapId is the raw game map id, as Pathfind takes and the M. warp guard compares; BotMapId is the internal layout
    // id many locations share, null when the raw id is not in the lookup table.
    public record LocationInfo(
        int MapId,
        int? BotMapId,
        string? InternalName,
        int X,
        int Y,
        byte Facing,
        string FacingName);

    // Reads over the memory server, a separate path from the command server, so it works during a macro recording or a
    // bot event.
    public class LocationService
    {
        private readonly BotService botService;
        private readonly ApplicationSettings settings;

        public LocationService(BotService botService, IOptions<ApplicationSettings> appSettings)
        {
            this.botService = botService;
            this.settings = appSettings.Value;
        }

        public bool Enabled => settings.EnableMacroRecording;

        public async Task<LocationInfo> GetLocationAsync(int pos)
        {
            IBot bot = botService.GetBotAt(pos)
                ?? throw new InvalidOperationException($"No emulator running at position {pos}.");

            // Sequential, not concurrent: each read is serviced on the emulator's frame thread, and the memory client
            // is not built for parallel requests.
            ushort mapId = await bot.Overworld.GetMapIdAsync(CancellationToken.None);
            (short x, short y) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
            Direction facing = await bot.Overworld.GetFacingAsync(CancellationToken.None);

            (int? botMapId, string? internalName) = LookupMap(bot.Profile.Maps!, mapId);

            return new LocationInfo(mapId, botMapId, internalName, x, y, (byte)facing, DescribeFacing(facing));
        }

        // GetMapLookup throws on an unmapped raw id, which is a normal place to stand while exploring, not a server
        // error: the raw id is reported with no name.
        private (int? BotMapId, string? InternalName) LookupMap(MapService maps, int mapId)
        {
            try
            {
                MapLookup lookup = maps.GetMapLookup(mapId);
                return (lookup.BotMapId, lookup.InternalName);
            }
            catch (KeyNotFoundException)
            {
                return (null, null);
            }
        }

        private static string DescribeFacing(Direction facing)
            => Enum.IsDefined(facing) ? facing.ToString() : ((byte)facing).ToString();
    }
}
