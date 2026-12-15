namespace ShinyBotHunter.Milestones
{
    public class LiveRates
    {
        private readonly object ratesLock = new();
        // Each game file's last rate inputs and whether its loop still runs: written by the bot loops, read by Seen on
        // requests, only under ratesLock. Memory only: empty after a restart.
        private readonly Dictionary<string, (RateInputs Inputs, bool Live)> rates = new();

        public void RecordLive(string gameFileName, RateInputs inputs)
        {
            lock (ratesLock)
            {
                rates[gameFileName] = (inputs, true);
            }
        }

        public void EndLive(string gameFileName)
        {
            lock (ratesLock)
            {
                if (rates.TryGetValue(gameFileName, out var seen))
                {
                    rates[gameFileName] = (seen.Inputs, false);
                }
            }
        }

        public (RateInputs Inputs, bool Live)? Seen(string gameFileName)
        {
            lock (ratesLock)
            {
                return rates.TryGetValue(gameFileName, out var seen) ? seen : null;
            }
        }
    }
}
