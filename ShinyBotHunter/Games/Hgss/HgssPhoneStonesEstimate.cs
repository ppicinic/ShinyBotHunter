namespace ShinyBotHunter.Games.Hgss
{
    public record PhoneStonesEstimate(int Hours, PhoneStonesFirst? First, string[] NotRegistered);

    public record PhoneStonesFirst(string Giver, string Stone, int Stones, string Then, int Hours);

    public static class HgssPhoneStonesEstimate
    {
        internal const byte Gina = 49, Alan = 50;
        internal const ushort LeafStone = 85, FireStone = 82;

        // One try per 10 minutes: 51 in 100 call, 20 in 100 of those from group 2; 11 in 100 of a giver's calls give a stone.
        private const double HoursPerCall = 10 / 60.0 / (0.51 * 0.20), StoneChance = 0.11;
        private const int Runs = 4000, Seed = 1, CallersRemembered = 2;

        // unkF 2 in pokeheartgold files/tel/pmtel_book.json, less Bill (9), whose type overlay_2_gear_phone.c:185 leaves out.
        internal static bool CallsInGroupTwo(byte contact)
            => contact is 13 or 17 or 18 or (>= 26 and <= 39) or (>= 47 and <= 55) or 58 or 59 or (>= 62 and <= 67) or (>= 71 and <= 73);

        public static PhoneStonesEstimate Compute(byte[] registered, (int Leaf, int Fire) wanted, (int Leaf, int Fire) inBag)
        {
            int leaf = Math.Max(0, wanted.Leaf - inBag.Leaf);
            int fire = Math.Max(0, wanted.Fire - inBag.Fire);
            bool gina = registered.Contains(Gina);
            bool alan = registered.Contains(Alan);

            byte[] others = registered.Where(c => CallsInGroupTwo(c) && c is not (Gina or Alan)).ToArray();
            byte[] callers = [.. others, .. gina || leaf > 0 ? [Gina] : Array.Empty<byte>(), .. alan || fire > 0 ? [Alan] : Array.Empty<byte>()];
            int hours = (int)Math.Round(MeanHours(callers, leaf, fire));

            PhoneStonesFirst? first = null;
            int both = Math.Min(leaf, fire);
            if (both > 0 && leaf != fire && !(leaf > fire ? alan : gina))
            {
                int surplus = Math.Abs(leaf - fire);
                double alone = leaf > fire ? MeanHours([.. others, Gina], surplus, 0) : MeanHours([.. others, Alan], 0, surplus);
                int firstHours = (int)Math.Round(alone + MeanHours(callers, both, both));
                if (firstHours < hours)
                {
                    first = leaf > fire
                        ? new(nameof(Gina), "Leaf", surplus, nameof(Alan), firstHours)
                        : new(nameof(Alan), "Fire", surplus, nameof(Gina), firstHours);
                }
            }

            List<string> notRegistered = [];
            if (leaf > 0 && !gina) notRegistered.Add(nameof(Gina));
            if (fire > 0 && !alan) notRegistered.Add(nameof(Alan));
            return new(hours, first, [.. notRegistered]);
        }

        private static double MeanHours(byte[] callers, int leaf, int fire)
        {
            Random random = new(Seed);
            Queue<byte> remembered = new();
            long calls = 0;
            for (int run = 0; run < Runs; run++)
            {
                remembered.Clear();
                (int leafLeft, int fireLeft) = (leaf, fire);
                while (leafLeft + fireLeft > 0)
                {
                    calls++;
                    if (remembered.Count == callers.Length) remembered.Clear();
                    byte caller;
                    do
                    {
                        caller = callers[random.Next(callers.Length)];
                    }
                    while (remembered.Contains(caller));
                    if (remembered.Count == CallersRemembered) remembered.Dequeue();
                    remembered.Enqueue(caller);

                    bool gives = caller == Gina ? leafLeft > 0 : caller == Alan && fireLeft > 0;
                    if (!gives || random.NextDouble() >= StoneChance) continue;
                    if (caller == Gina) leafLeft--;
                    else fireLeft--;
                }
            }
            return HoursPerCall * calls / Runs;
        }
    }
}
