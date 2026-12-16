using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.Configuration.Memory;

namespace ShinyBotHunter.Tests
{
    public class SmokeConfigurationTests
    {
        private const int Postgres = 15432;
        private const int Mongo = 37017;

        private static IConfiguration Smoke(string key, string value)
        {
            var values = Startup.SmokeConfiguration(Postgres, Mongo);
            values[key] = value;
            return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        }

        [Theory]
        [InlineData("ConnectionStrings:DefaultConnection", "Host=192.168.1.4;Port=15432;Database=smoke;Username=postgres;Password=smoke")]
        [InlineData("ConnectionStrings:DefaultConnection", "Host=db.example.org;Port=15432;Database=smoke;Username=postgres;Password=smoke")]
        [InlineData("ConnectionStrings:DefaultConnection", "Host=127.0.0.1;Port=5432;Database=smoke;Username=postgres;Password=smoke")]
        [InlineData("ConnectionStrings:DefaultConnection", "Host=127.0.0.1;Database=smoke;Username=postgres;Password=smoke")]
        [InlineData("ConnectionStrings:DefaultConnection", "Host=localhost;Port=15432;Database=smoke;Username=postgres;Password=smoke")]
        [InlineData("ApplicationSettings:MongoDbUrl", "192.168.1.4:37017")]
        [InlineData("ApplicationSettings:MongoDbUrl", "db.example.org:37017")]
        [InlineData("ApplicationSettings:MongoDbUrl", "127.0.0.1:27017")]
        [InlineData("ApplicationSettings:MongoDbUrl", "127.0.0.1")]
        [InlineData("ApplicationSettings:MongoDbUrl", "localhost:37017")]
        [InlineData("ApplicationSettings:MongoDbUrl", "127.0.0.1:37017,192.168.1.4:27017")]
        [InlineData("ApplicationSettings:DiscordToken", "a-discord-token")]
        public void RefuseOtherStores_RefusesEveryOtherStore(string key, string value)
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Startup.RefuseOtherStores(Smoke(key, value), Postgres, Mongo));

            Assert.Contains(key, ex.Message);
            Assert.DoesNotContain(value, ex.Message);
            Assert.DoesNotContain("Password", ex.Message);
        }

        [Fact]
        public void RefuseOtherStores_PassesTheContainers()
        {
            var config = new ConfigurationBuilder().AddInMemoryCollection(Startup.SmokeConfiguration(Postgres, Mongo)).Build();

            Startup.RefuseOtherStores(config, Postgres, Mongo);
        }

        [Fact]
        public void SmokeConfiguration_IgnoresEveryLowerLayer()
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:DefaultConnection"] = "Host=192.168.1.4;Port=5432;Database=ShinyBotHunter;Username=postgres;Password=secret",
                    ["ApplicationSettings:MongoDbUrl"] = "192.168.1.4:27017",
                    ["ApplicationSettings:DiscordToken"] = "a-discord-token",
                })
                .AddInMemoryCollection(Startup.SmokeConfiguration(Postgres, Mongo))
                .Build();

            Assert.Equal("Host=127.0.0.1;Port=15432;Database=smoke;Username=postgres;Password=smoke", config.GetConnectionString("DefaultConnection"));
            Assert.Equal("127.0.0.1:37017", config["ApplicationSettings:MongoDbUrl"]);
            Assert.Equal("", config["ApplicationSettings:DiscordToken"]);
            Startup.RefuseOtherStores(config, Postgres, Mongo);
        }

        [Fact]
        public void ReadConfiguration_Smoke_ReadsNoUserSecrets()
        {
            Directory.SetCurrentDirectory(RepoPaths.AppProject);

            var config = Startup.ReadConfiguration(["--smoke", "15432", "37017"]);

            Assert.Equal(new[] { "appsettings.json", nameof(MemoryConfigurationProvider) },
                config.Providers.Select(p => p is JsonConfigurationProvider json ? json.Source.Path : p.GetType().Name));
            Assert.Equal("Development", config["ApplicationSettings:LogMode"]);
            Assert.Equal("smoke", config["ApplicationSettings:MongoDbDatabase"]);
            Startup.RefuseOtherStores(config, Postgres, Mongo);
        }

        [Theory]
        [InlineData("--smokee", "15432", "37017")]
        [InlineData("--smok", "15432", "37017")]
        [InlineData("smoke", "15432", "37017")]
        [InlineData("15432", "37017")]
        [InlineData("--parsepokeap")]
        [InlineData("--applicationName")]
        [InlineData("--applicationName", "ShinyBotHunter", "--smok")]
        [InlineData("-smoke", "15432", "37017")]
        [InlineData("--Smoke", "15432", "37017")]
        [InlineData("--smoke=15432", "37017")]
        [InlineData("--smoke", "15432")]
        [InlineData("--smoke")]
        [InlineData("--smoke", "pg", "37017")]
        [InlineData("--smoke", "15432", "-1")]
        [InlineData("--smoke", "0", "37017")]
        [InlineData("--smoke", "15432", "70000")]
        [InlineData("--smoke", "15432", "37017", "27017")]
        [InlineData("--smoke", "15432", "37017", "--applicationName")]
        [InlineData("--applicationName", "ShinyBotHunter", "--smoke", "15432", "37017")]
        public void SmokePorts_RefusesEveryUnknownArgument(params string[] args)
        {
            var ex = Assert.Throws<InvalidOperationException>(() => Startup.SmokePorts(args));

            Assert.Contains("--smoke <postgresPort> <mongoPort>", ex.Message);
        }

        [Theory]
        [InlineData]
        [InlineData("--applicationName", "ShinyBotHunter")]
        public void SmokePorts_LeavesTheBotsOwnStartAsToday(params string[] args)
        {
            Assert.Null(Startup.SmokePorts(args));
        }

        [Theory]
        [InlineData("--smoke", "15432", "37017")]
        [InlineData("--smoke", "15432", "37017", "--applicationName", "ShinyBotHunter")]
        public void SmokePorts_ReadsTheTwoPorts(params string[] args)
        {
            Assert.Equal<(int, int)?>((Postgres, Mongo), Startup.SmokePorts(args));
        }
    }
}
