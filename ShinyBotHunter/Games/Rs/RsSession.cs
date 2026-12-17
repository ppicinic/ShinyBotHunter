namespace ShinyBotHunter.Games.Rs
{
    public class RsSession(IBot bot)
    {
        public RsPointerService Addresses { get; } = RsPointerService.For(bot.GameCode);

        public Task<(byte[] Flags, byte[] Vars)> ReadScriptStateAsync(CancellationToken ct) => new RsOverworldReader(bot, Addresses).ReadScriptStateAsync(ct);

        public Task<byte> ReadPlayerObjectIdAsync(CancellationToken ct) => new RsOverworldReader(bot, Addresses).GetPlayerObjectIdAsync(ct);
    }
}
