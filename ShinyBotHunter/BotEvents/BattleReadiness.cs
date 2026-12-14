namespace ShinyBotHunter.BotEvents
{
    // The battle loop and the overworld loop must agree exactly: if the overworld starts an encounter the battle loop
    // flees, the bot encounters and flees forever instead of walking to a Pokemon Center.
    public static class BattleReadiness
    {
        private const int FleeHpDivisor = 4;

        public static bool IsTooHurtToFight(int hp, int maxHp) => hp <= maxHp / FleeHpDivisor;
    }
}
