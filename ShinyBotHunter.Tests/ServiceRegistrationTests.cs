using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;

namespace ShinyBotHunter.Tests
{
    // A registration mistake compiles and fails only at launch. ValidateOnBuild walks every constructor without
    // instantiating anything, so this needs no database or emulator.
    [Collection("macro-registry")]
    public class ServiceRegistrationTests
    {
        public ServiceRegistrationTests()
        {
            // Registration reads appsettings.json, which is resolved against the working directory.
            Directory.SetCurrentDirectory(RepoPaths.AppProject);
        }

        // What the web host adds before CreateServices runs; without it the graph fails on logging and SignalR.
        private static ServiceCollection HostServices()
        {
            ServiceCollection services = new();
            services.AddLogging();
            services.AddSignalR();
            // SignalR wants the host lifetime: stubbed, not skipped, so the hub contexts are the real registrations.
            services.AddSingleton<IHostApplicationLifetime, StubHostLifetime>();
            return services;
        }

        private sealed class StubHostLifetime : IHostApplicationLifetime
        {
            public CancellationToken ApplicationStarted => CancellationToken.None;
            public CancellationToken ApplicationStopping => CancellationToken.None;
            public CancellationToken ApplicationStopped => CancellationToken.None;
            public void StopApplication() { }
        }

        [Fact]
        public void EveryRegisteredServiceCanBeConstructed()
        {
            ServiceCollection services = HostServices();
            new Startup().CreateServices(services);

            using var provider = services.BuildServiceProvider(new ServiceProviderOptions
            {
                ValidateOnBuild = true,
                ValidateScopes = true,
            });

            Assert.NotNull(provider);
        }

        [Theory]
        [InlineData(GameFlavor.HGSS)]
        [InlineData(GameFlavor.RS)]
        public void EveryPlayableFlavorHasAGameProfile(GameFlavor flavor)
        {
            ServiceCollection services = HostServices();
            new Startup().CreateServices(services);
            using var provider = services.BuildServiceProvider();

            // A flavor the dashboard will offer but that has no memory map or parser would fail at
            // the first read, long after the hunt reported itself as running.
            Assert.Equal(flavor, provider.GetRequiredService<GameProfiles>().Get(flavor).Flavor);
        }
    }
}
