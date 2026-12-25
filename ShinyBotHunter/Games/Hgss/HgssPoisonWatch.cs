using ShinyBotHunter.Emulators;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.Games.Hgss
{
    internal sealed class HgssPoisonWatch(PokemonStateReader reader, ILogger logger)
    {
        // Each poll is a party read plus decrypt, so this is far slower than the battle poll.
        private const int FaintPollIntervalMs = 1000;

        // Gap between a candidate poison event and the read that confirms it; the walk macro keeps running through it.
        private const int PoisonConfirmDelayMs = 250;

        private static readonly TimeSpan PartyReadWindow = TimeSpan.FromMilliseconds(750);

        // Gen 4's highest HP is 714 (Blissey at level 100), so a max HP above 999 means the read landed mid-rewrite.
        private const int MaxPossibleHp = 999;

        // Seeing std_survive_poisoning first means the party diff saw the real message, not a garbage read.
        internal static async Task ClearPoisonScriptAsync(GameState state, HgssSession session, ILogger logger, CancellationToken cancellationToken)
        {
            var addresses = session.Addresses;
            await GameStateWait.UntilAsync(state.Bot.State, "the survive-poisoning script",
                s => s.Screen == GameScreen.FieldTask && s.Script == addresses.SurvivePoisoningScript, HgssFieldScript.ScriptStale, logger, cancellationToken);
            await HgssFieldScript.PressThroughScriptAsync(state.Bot, addresses, "the survive-poisoning script",
                HgssFieldScript.ScriptStale, logger, cancellationToken);
        }

        // Keyed by PID rather than slot, so a party reorder is not read as a state change.
        internal record PartySnapshot(HashSet<uint> Alive, HashSet<uint> Poisoned);

        internal record PoisonEvent(uint Pid, string Name, int Hp, int MaxHp, byte Status, string Reason)
        {
            public override string ToString() => $"{Name} pid={Pid:X8} hp={Hp}/{MaxHp} status=0x{Status:X2} ({Reason})";
        }

        // The battle stats block sits past the range the parser checksums, so a read during the game's rewrite comes
        // back "valid" with garbage: HP above max, or a status byte with a sleep counter and poison set at once.
        private static bool IsPlausible(PokemonData pokemon)
        {
            if (pokemon.Level < 1 || pokemon.Level > 100)
                return false;
            if (pokemon.MaxHP < 1 || pokemon.MaxHP > MaxPossibleHp)
                return false;
            if (pokemon.HP > pokemon.MaxHP)
                return false;
            return IsValidStatus(pokemon.Status);
        }

        // Only one major status at a time, so the byte is clear, a sleep counter, or exactly one single-status bit.
        private static bool IsValidStatus(byte status)
        {
            if (status == 0)
                return true;
            if ((status & 0x07) != 0)
                return (status & 0xF8) == 0;
            return status == 0x08 || status == 0x10 || status == 0x20 || status == 0x40 || status == 0x80;
        }

        private async Task<PokemonState?> ReadValidatedPartyAsync(IBot bot)
        {
            PokemonState party;
            try
            {
                party = await reader.GetPartyState(bot);
            }
            catch (PartyReadUnavailableException ex)
            {
                // The emulator already retried per frame and gave up; retrying here adds nothing.
                logger.LogWarning(ex, "[Navigator] Party read unavailable: ");
                return null;
            }
            for (int i = 0; i < party.PartySize; i++)
            {
                var pokemon = party.PartyPokemon[i];
                if (pokemon is not null && !IsPlausible(pokemon))
                {
                    logger.LogInformation("[Navigator] Discarded implausible party read: slot {Slot} {Name} lv={Level} hp={Hp}/{MaxHp} status=0x{Status:X2}",
                        i + 1, pokemon.Name, pokemon.Level, pokemon.HP, pokemon.MaxHP, pokemon.Status);
                    return null;
                }
            }
            return party;
        }

        internal async Task<PokemonState?> ReadValidatedPartyWithRetriesAsync(IBot bot, CancellationToken cancellationToken)
        {
            var (_, party) = await GameStateWait.TryUntilAsync(() => ReadValidatedPartyAsync(bot), p => p is not null, null, null, cancellationToken, PartyReadWindow);
            return party;
        }

        // Every later poll is compared with this, so two reads must agree before a member counts as alive or poisoned;
        // a disagreement is left out, costing at most a missed event rather than a route aborted on garbage.
        internal async Task<PartySnapshot> ReadPartySnapshotAsync(IBot bot, CancellationToken cancellationToken)
        {
            var first = await ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            await Task.Delay(PoisonConfirmDelayMs, cancellationToken);
            var second = await ReadValidatedPartyWithRetriesAsync(bot, cancellationToken);
            if (first is null || second is null)
            {
                logger.LogInformation("[Navigator] Party snapshot unavailable (reads kept coming back implausible); poison watch disabled for this leg");
                return new PartySnapshot([], []);
            }

            var alive = new HashSet<uint>();
            var poisoned = new HashSet<uint>();
            var poisonedNames = new List<string>();
            var secondById = new Dictionary<uint, PokemonData>();
            for (int i = 0; i < second.PartySize; i++)
            {
                var pokemon = second.PartyPokemon[i];
                if (pokemon is not null)
                    secondById[pokemon.PID] = pokemon;
            }
            for (int i = 0; i < first.PartySize; i++)
            {
                var pokemon = first.PartyPokemon[i];
                if (pokemon is null || !secondById.TryGetValue(pokemon.PID, out var confirm))
                    continue;
                if (pokemon.HP > 0 && confirm.HP > 0)
                    alive.Add(pokemon.PID);
                if (pokemon.IsPoisoned && confirm.IsPoisoned)
                {
                    poisoned.Add(pokemon.PID);
                    poisonedNames.Add($"{pokemon.Name} (0x{pokemon.Status:X2})");
                }
                else if (pokemon.IsPoisoned != confirm.IsPoisoned)
                {
                    logger.LogInformation("[Navigator] Snapshot reads disagree on {Name} poison (0x{Status:X2} vs 0x{ConfirmStatus:X2}); not watching it",
                        pokemon.Name, pokemon.Status, confirm.Status);
                }
            }
            logger.LogInformation("[Navigator] Party snapshot: {Alive} alive, poisoned: {Poisoned}", alive.Count,
                poisonedNames.Count == 0 ? "none" : string.Join(", ", poisonedNames));
            return new PartySnapshot(alive, poisoned);
        }

        // A poison tick resolved: a poisoned member is cured (the game cures it at 1 HP), which puts dialogue up. Only
        // poisoned members are watched, as nothing else clears poison mid-walk.
        internal static PoisonEvent? FindPoisonEvent(PokemonState party, PartySnapshot partyAtStart)
        {
            for (int i = 0; i < party.PartySize; i++)
            {
                var pokemon = party.PartyPokemon[i];
                if (pokemon is null)
                    continue;
                if (pokemon.HP == 0 && partyAtStart.Alive.Contains(pokemon.PID))
                    return new PoisonEvent(pokemon.PID, pokemon.Name, pokemon.HP, pokemon.MaxHP, pokemon.Status, "fainted");
                if (!pokemon.IsPoisoned && partyAtStart.Poisoned.Contains(pokemon.PID))
                    return new PoisonEvent(pokemon.PID, pokemon.Name, pokemon.HP, pokemon.MaxHP, pokemon.Status, "poison cleared");
            }
            return null;
        }

        // Two reads must agree; the macro runs on across the gap, so an unconfirmed candidate costs only a log line.
        internal async Task WaitForPoisonEventAsync(IBot bot, PartySnapshot partyAtStart, CancellationToken cancellationToken)
        {
            bool waitedOneInterval = false;
            // No stale: the segment's stall racer bounds the race; a losing poll is cancelled, not read as an event.
            await GameStateWait.TryUntilAsync(async () =>
            {
                if (!waitedOneInterval)
                {
                    waitedOneInterval = true;
                    return false;
                }
                var candidateParty = await ReadValidatedPartyAsync(bot);
                if (candidateParty is null)
                    return false;
                var candidate = FindPoisonEvent(candidateParty, partyAtStart);
                if (candidate is null)
                    return false;

                await Task.Delay(PoisonConfirmDelayMs, cancellationToken);
                var confirmParty = await ReadValidatedPartyAsync(bot);
                if (confirmParty is null)
                {
                    logger.LogInformation("[Navigator] Discarded unconfirmed poison event: saw {Candidate}, re-read was implausible", candidate);
                    return false;
                }
                var confirm = FindPoisonEvent(confirmParty, partyAtStart);
                if (confirm is not null && confirm.Pid == candidate.Pid && confirm.Reason == candidate.Reason)
                {
                    logger.LogInformation("[Navigator] Poison event confirmed: {Confirm}", confirm);
                    return true;
                }

                logger.LogInformation("[Navigator] Discarded unconfirmed poison event: saw {Candidate}, re-read gave {Confirm}", candidate,
                    confirm is null ? "nothing" : confirm.ToString());
                return false;
            }, confirmed => confirmed, null, null, cancellationToken, interval: TimeSpan.FromMilliseconds(FaintPollIntervalMs));
        }
    }
}
