﻿using ShinyBotHunter.Bot;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Pokemon;
using ShinyBotHunter.Service;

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
