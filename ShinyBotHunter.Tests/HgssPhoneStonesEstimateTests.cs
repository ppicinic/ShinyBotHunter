using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.Emulators;
using ShinyBotHunter.Games;
using ShinyBotHunter.Games.Hgss;
using ShinyBotHunter.Games.Rs;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Tests
{
    // "About" is within 10 % of the table in docs/research/phone-stones.md. The ids are written out: 49 Gina, 50 Alan, 13 Wade.
    public class HgssPhoneStonesEstimateTests
    {
        private const byte Gina = 49, Alan = 50, Wade = 13;

        private static PhoneStonesEstimate Compute(byte[] registered, int leaf, int fire, int leafInBag = 0, int fireInBag = 0)
            => HgssPhoneStonesEstimate.Compute(registered, (leaf, fire), (leafInBag, fireInBag));

        private static void AssertAbout(int expected, int hours) => Assert.InRange(hours, expected * 0.9, expected * 1.1);

        [Fact]
        public void OneLeafWithGinaAlone_IsAbout15Hours()
        {
            PhoneStonesEstimate estimate = Compute([Gina], leaf: 1, fire: 0);

            AssertAbout(15, estimate.Hours);
            Assert.Null(estimate.First);
            Assert.Empty(estimate.NotRegistered);
        }

        [Fact]
        public void ThreeOfEachWithBoth_IsAbout116Hours_WithNoAdvice()
        {
            PhoneStonesEstimate estimate = Compute([Gina, Alan], leaf: 3, fire: 3);

            AssertAbout(116, estimate.Hours);
            Assert.Null(estimate.First);
        }

        [Fact]
        public void ThreeLeafOneFire_AdvisesGinaAloneWhileAlanIsNotRegistered()
        {
            PhoneStonesEstimate estimate = Compute([Gina], leaf: 3, fire: 1);

            AssertAbout(91, estimate.Hours);
            Assert.NotNull(estimate.First);
            Assert.Equal(new PhoneStonesFirst("Gina", "Leaf", 2, "Alan", estimate.First.Hours), estimate.First);
            AssertAbout(74, estimate.First.Hours);
            Assert.Equal(["Alan"], estimate.NotRegistered);
        }

        [Fact]
        public void OneOtherGroupTwoCaller_MakesItAbout122Hours()
        {
            PhoneStonesEstimate estimate = Compute([Gina, Wade], leaf: 3, fire: 1);

            Assert.True(estimate.First is not null, $"No advice with Wade registered; {estimate.Hours} hours with both from the start.");
            AssertAbout(122, estimate.First.Hours);
        }

        [Fact]
        public void BothRegistered_GivesNoAdvice()
        {
            PhoneStonesEstimate estimate = Compute([Gina, Alan], leaf: 3, fire: 1);

            AssertAbout(91, estimate.Hours);
            Assert.Null(estimate.First);
            Assert.Empty(estimate.NotRegistered);
        }

        [Fact]
        public void MoreFireThanLeaf_AdvisesAlanAlone()
        {
            PhoneStonesEstimate estimate = Compute([Alan], leaf: 2, fire: 5);

            Assert.NotNull(estimate.First);
            Assert.Equal(new PhoneStonesFirst("Alan", "Fire", 3, "Gina", estimate.First.Hours), estimate.First);
            Assert.Equal(["Gina"], estimate.NotRegistered);
            Assert.Null(Compute([Gina], leaf: 2, fire: 5).First);
        }

        [Fact]
        public void WhatTheBagHoldsIsSubtracted()
        {
            Assert.Equivalent(Compute([Gina], leaf: 3, fire: 1), Compute([Gina], leaf: 5, fire: 2, leafInBag: 2, fireInBag: 1), strict: true);
        }

        [Fact]
        public void BothMetByTheBag_IsZeroHours()
        {
            foreach (byte[] registered in new byte[][] { [Gina, Alan], [] })
            {
                PhoneStonesEstimate estimate = Compute(registered, leaf: 3, fire: 1, leafInBag: 3, fireInBag: 4);

                Assert.Equal(0, estimate.Hours);
                Assert.Null(estimate.First);
                Assert.Empty(estimate.NotRegistered);
            }
        }

        [Fact]
        public void AMetKindNamesNobody()
        {
            PhoneStonesEstimate estimate = Compute([Gina], leaf: 3, fire: 1, fireInBag: 1);

            AssertAbout(45, estimate.Hours);
            Assert.Null(estimate.First);
            Assert.Empty(estimate.NotRegistered);
        }

        [Fact]
        public void OnlyGroupTwoContactsThatCallShare()
        {
            int alone = Compute([Gina], leaf: 1, fire: 0).Hours;

            Assert.Equal(alone, Compute([Gina, 0, 1, 2, 4, 6, 7, 9], leaf: 1, fire: 0).Hours);
            Assert.All(new byte[] { 25, 40, 46, 56, 57, 60, 61, 68, 70, 74 }, id => Assert.Equal(alone, Compute([Gina, id], leaf: 1, fire: 0).Hours));
            Assert.All(new byte[] { 13, 26, 39, 47, 55, 73 }, id => Assert.True(Compute([Gina, id], leaf: 1, fire: 0).Hours > alone));
        }

        private sealed class OneBotFactory(IOptions<ApplicationSettings> settings, FakeBot bot) : FakeBotFactory(settings, Task.CompletedTask, null)
        {
            public override IBot CreateBot(GameContext context) => bot;
        }

        private static async Task<BotService> ServiceWithAsync(FakeBot bot)
        {
            var settings = Options.Create(new ApplicationSettings { MaxEmulators = new() { ["DS"] = 1 } });
            var service = new BotService(settings, new OneBotFactory(settings, bot), null!, null!, null!, null!, NullLogger<BotService>.Instance, NullLogger<BotEventRunner>.Instance);
            await service.ExecuteNewBotOrSpecialEvent(new() { EventName = "Launch Bot", GameName = "fake.nds" });
            return service;
        }

        private static FakeBot HgssBot(FakeMemoryClient memory)
            => new(Task.CompletedTask) { ChainBlocks = blocks => memory.ReadChainBlocksAsync(blocks).GetAwaiter().GetResult() };

        [Fact]
        public async Task TheServiceReadsTheBotsContactsAndBag()
        {
            const uint fieldSystem = 0x02300000, saveData = 0x02320000;
            FakeMemoryClient memory = new();
            memory.Place(0x021D4158, BitConverter.GetBytes(fieldSystem));
            memory.Place(fieldSystem + 0x0C, BitConverter.GetBytes(saveData));
            memory.Place(saveData + 0xBAF0 + 0x60C, [Gina, Wade, .. Enumerable.Repeat((byte)0xFF, 73)]);
            memory.Place(saveData + 0x654, [85, 0, 2, 0, 82, 0, 1, 0]);
            BotService service = await ServiceWithAsync(HgssBot(memory));

            PhoneStonesEstimate estimate = await service.EstimatePhoneStonesAsync(0, leaf: 3, fire: 1);

            Assert.Equivalent(Compute([Gina, Wade], leaf: 1, fire: 0), estimate, strict: true);
        }

        [Fact]
        public async Task TheServiceRefuses()
        {
            BotService titleScreen = await ServiceWithAsync(HgssBot(new FakeMemoryClient()));
            BotService ruby = await ServiceWithAsync(new FakeBot(Task.CompletedTask, RsProfile.Create(new PokemonMetadataService(null!), new MapService(new Dictionary<int, Map>()))));

            foreach (int amount in new[] { -1, 100 })
            {
                await Assert.ThrowsAsync<ArgumentException>(() => titleScreen.EstimatePhoneStonesAsync(0, amount, 1));
                await Assert.ThrowsAsync<ArgumentException>(() => titleScreen.EstimatePhoneStonesAsync(0, 1, amount));
            }
            await Assert.ThrowsAsync<ArgumentException>(() => titleScreen.EstimatePhoneStonesAsync(1, 1, 1));
            await Assert.ThrowsAsync<ArgumentException>(() => ruby.EstimatePhoneStonesAsync(0, 1, 1));
            await Assert.ThrowsAsync<InvalidOperationException>(() => titleScreen.EstimatePhoneStonesAsync(0, 1, 1));
        }
    }
}
