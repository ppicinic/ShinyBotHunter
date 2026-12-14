﻿using ShinyBotHunter.Games;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Persistence;

namespace ShinyBotHunter.BotEvents.Factories
{
    public class HgssShinyStarterEventFactory
    {
        private PokemonPersistenceService encounterDao;
        private ILogger<HgssShinyStarterEvent> logger;

        public HgssShinyStarterEventFactory(PokemonPersistenceService encounterDao, ILogger<HgssShinyStarterEvent> logger)
        {
            this.encounterDao = encounterDao;
            this.logger = logger;
        }

        public HgssShinyStarterEvent CreateEvent(IBot bot, GameFlavor flavor)
        {
            return new HgssShinyStarterEvent(bot.Profile.Parser, encounterDao, bot, flavor, logger);
        }
    }
}
