using Discord;
using Microsoft.Extensions.Options;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Discord
{
    public class ShinyAlertService
    {
        private readonly DiscordBotService discordBotService;
        private readonly ApplicationSettings appSettings;
        private readonly ILogger<ShinyAlertService> logger;

        public ShinyAlertService(DiscordBotService discordBotService, IOptions<ApplicationSettings> appSettings, ILogger<ShinyAlertService> logger)
        {
            this.logger = logger;
            this.discordBotService = discordBotService;
            this.appSettings = appSettings.Value;
        }

        public async Task NotifyTargetFoundAsync(PersistPokemonData persistPokemonData)
        {
            var pokemon = persistPokemonData.PokemonData;

            string spritePath = SpritePath(appSettings.SpriteBaseDirectory, pokemon);
            string attachment = $"attachment://{Path.GetFileName(spritePath)}";
            logger.LogInformation("{Attachment}", attachment);

            int ivSum = pokemon.IVHp + pokemon.IVAtk + pokemon.IVDef + pokemon.IVSpAtk + pokemon.IVSpDef + pokemon.IVSpe;

            EmbedBuilder eb = new EmbedBuilder();
            eb.WithColor(Color.Gold);
            eb.WithThumbnailUrl(attachment);
            eb.WithTitle(Title(persistPokemonData));
            eb.AddField("Nature", PokemonData.NATURE_NAMES[pokemon.Nature]);
            eb.AddField("Shiny Value", pokemon.ShinyValue);
            eb.AddField($"IVs ({ivSum})", $"```╔═══╤═══╤═══╤═══╤═══╤═══╗\r\n║HP │ATK│DEF│SPA│SPD│SPE║\r\n╠═══╪═══╪═══╪═══╪═══╪═══╣\r\n║{PadIv(pokemon.IVHp)} │{PadIv(pokemon.IVAtk)} │{PadIv(pokemon.IVDef)} │{PadIv(pokemon.IVSpAtk)} │{PadIv(pokemon.IVSpDef)} │{PadIv(pokemon.IVSpe)} ║\r\n╚═══╧═══╧═══╧═══╧═══╧═══╝```");

            await discordBotService.SendMessageAsync(new DiscordMessage()
            {
                StringMessage = $"<@&{appSettings.ShinyLogMention}>",
                GuildId = appSettings.DiscordGuildId,
                ChannelId = appSettings.ShinyLogChannel,
                EmbedMessage = eb.Build(),
                Files = [spritePath]
            });
        }

        public Task NotifyStopAsync(string sentence) => discordBotService.SendMessageAsync(new DiscordMessage()
        {
            StringMessage = $"<@&{appSettings.ShinyLogMention}> {sentence}",
            GuildId = appSettings.DiscordGuildId,
            ChannelId = appSettings.ShinyLogChannel,
        });

        internal static string Title(PersistPokemonData found) =>
            $":sparkles: Shiny {found.PokemonData.Name} found on {found.GameFileName}! :sparkles:";

        internal static string SpritePath(string spriteDirectory, PokemonData pokemon)
        {
            bool isFemale = pokemon.FormCode.EndsWith(";f");
            string formCode = pokemon.FormCode.Split(";f")[0];
            string spriteFolder = pokemon.IsShiny ? (isFemale ? "Female_Shiny" : "Shiny") : (isFemale ? "Female_Default" : "Default");
            return Path.Combine(spriteDirectory, spriteFolder, $"{formCode}.png");
        }

        private static string PadIv(byte iv) => iv < 10 ? $"0{iv}" : $"{iv}";
    }
}
