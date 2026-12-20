using Discord.Interactions;
using Discord.WebSocket;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.Discord;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Threading.Channels;

namespace ShinyBotHunter.Tests
{
    public class DiscordBotServiceTests
    {
        [Fact]
        public async Task StopAsync_completes_after_a_message_when_Discord_never_logged_in()
        {
            var client = new DiscordSocketClient();
            var service = new DiscordBotService(
                client,
                new InteractionService(client),
                Options.Create(new ApplicationSettings { DiscordGuildId = 1, DiscordNewMoveChannelId = 1 }),
                null!,
                null!,
                NullLogger<DiscordBotService>.Instance);

            await service.SendMessageAsync(new DiscordMessage { StringMessage = "x", GuildId = 1, ChannelId = 1 });
            await service.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }

        [Fact]
        public async Task SendNewMoveDecisionAndWaitAsync_declines_the_move_when_Discord_never_logged_in()
        {
            var client = new DiscordSocketClient();
            var service = new DiscordBotService(
                client,
                new InteractionService(client),
                Options.Create(new ApplicationSettings { DiscordGuildId = 1, DiscordNewMoveChannelId = 1 }),
                null!,
                null!,
                NullLogger<DiscordBotService>.Instance);

            var choice = await service.SendNewMoveDecisionAndWaitAsync(
                new PokemonData { Name = "Bulbasaur" },
                new PokemonLevelUpMoveMetadata { Id = 36, Name = "Take Down", Level = 15 })
                .WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal(-1, choice);
        }

        [Fact]
        public async Task SendLoop_AFailedSendIsLoggedAndTheNextMessageStillGoes()
        {
            var queue = Channel.CreateUnbounded<DiscordMessage>();
            var first = new DiscordMessage { StringMessage = "first" };
            var second = new DiscordMessage { StringMessage = "second" };
            var third = new DiscordMessage { StringMessage = "third" };
            await queue.Writer.WriteAsync(first);
            await queue.Writer.WriteAsync(second);
            await queue.Writer.WriteAsync(third);
            queue.Writer.Complete();
            var failure = new FileNotFoundException("sprite.png");
            var sent = new List<DiscordMessage>();
            var logger = new RecordingLogger<DiscordBotService>();

            await DiscordBotService.RunSendLoopAsync(queue.Reader, message =>
            {
                if (message == first)
                {
                    throw failure;
                }
                sent.Add(message);
                return Task.CompletedTask;
            }, logger).WaitAsync(TimeSpan.FromSeconds(5));

            Assert.Equal([second, third], sent);
            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Error, entry.Level);
            Assert.Same(failure, entry.Exception);
        }

        [Fact]
        public async Task SendMessageAsync_NotLoggedIn_DropsWithAWarning()
        {
            var client = new DiscordSocketClient();
            var logger = new RecordingLogger<DiscordBotService>();
            var service = new DiscordBotService(
                client,
                new InteractionService(client),
                Options.Create(new ApplicationSettings { DiscordGuildId = 1, DiscordNewMoveChannelId = 1 }),
                null!,
                null!,
                logger);

            await service.SendMessageAsync(new DiscordMessage { StringMessage = "shiny found", GuildId = 1, ChannelId = 1 });

            var entry = Assert.Single(logger.Entries);
            Assert.Equal(LogLevel.Warning, entry.Level);
            Assert.Contains("shiny found", entry.Message);
        }
    }
}
