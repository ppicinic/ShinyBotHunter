using ShinyBotHunter.BotEvents.WildEncounter;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;
using System.Diagnostics;

namespace ShinyBotHunter.Games.Hgss
{
    internal static class HgssBugContestEvent
    {
        private static readonly (int Map, int X, int Y) Guard = (102, 25, 3);
        private static readonly DayOfWeek[] ContestDays = [DayOfWeek.Tuesday, DayOfWeek.Thursday, DayOfWeek.Saturday];

        internal static string? HealReason(PokemonData lead)
        {
            if (lead.HP * 2 < lead.MaxHP)
            {
                return $"the lead has {lead.HP} of {lead.MaxHP} HP";
            }
            byte[] copyThatPk4Decrypts = lead.RawBytes!.ToArray();
            var pk = new PKHeX.Core.PK4(copyThatPk4Decrypts);
            int[] ups = [pk.Move1_PPUps, pk.Move2_PPUps, pk.Move3_PPUps, pk.Move4_PPUps];
            foreach (var (move, moveUps) in lead.Moves.Zip(ups))
            {
                string? kind = MoveEffects.IsFalseSwipe(move.Id) ? "False Swipe"
                    : MoveEffects.PutsToSleep(move.Id) ? "the sleep move"
                    : MoveEffects.Paralyzes(move.Id) ? "the paralysis move"
                    : null;
                int max = pk.GetMovePP((ushort)move.Id, moveUps);
                if (kind is not null && move.PP * 2 < max)
                {
                    return $"{kind} has {move.PP} of {max} PP";
                }
            }
            return null;
        }

        internal static string MilestoneFor(DayOfWeek day, IReadOnlyList<Milestone> generated, IEnumerable<PhaseInfo> saved, string gameFile)
        {
            Milestone contest = generated.Single(m => m.Day == day);
            List<PhaseInfo> made = saved.Where(p => p.Location == contest.Id).ToList();
            List<PhaseInfo> usable = made.Where(p => PhaseInfoService.OffFileRefusal(p, gameFile) is null).ToList();
            return usable switch
            {
                [var one] => one.Name,
                [var first, var second, ..] => throw new InvalidOperationException($"{first.Name} and {second.Name} are both made for {contest.Name}: archive one of them."),
                _ => throw new InvalidOperationException(PhaseInfoService.OffFileRefusal(made.FirstOrDefault(), gameFile)
                    ?? $"No milestone is made for {contest.Name}: make it in the Milestone Editor, New from game data."),
            };
        }

        internal static async Task<IReadOnlyDictionary<DayOfWeek, string>> RefuseStartAsync(IBot bot, PokemonStateReader reader,
            IReadOnlyList<Milestone> generated, IEnumerable<PhaseInfo> saved, IReadOnlyList<DayOfWeek> days, bool planStep, ILogger logger, CancellationToken ct)
        {
            if ((await bot.State.ReadAsync(ct)).Screen != GameScreen.FieldFree)
            {
                throw new InvalidOperationException(WildStart.StandInTheField);
            }
            if (await HgssSession.ReadNationalDexAsync(bot, ct) ?? throw Unread("The National Dex flag"))
            {
                throw new InvalidOperationException("Bug-Catching Contest does not run on a save with the National Dex yet: its tables are not built.");
            }
            var (read, contest) = await HgssSession.ReadBugContestAsync(bot, ct);
            if (!read)
            {
                throw Unread("The Bug-Catching Contest");
            }
            if (contest is not null)
            {
                throw new InvalidOperationException("A Bug-Catching Contest is already running: finish it or reset the game, then start again.");
            }
            if (!planStep)
            {
                if (days.Except(ContestDays).ToList() is [var day, ..])
                {
                    throw new InvalidOperationException($"The Bug-Catching Contest runs only on Tuesday, Thursday and Saturday; the game's clock says {day}.");
                }
                if (await HgssSession.ReadEventFlagAsync(bot, HgssSession.Table.BugContestDoneTodayFlag, ct) ?? throw Unread("Today's Bug-Catching Contest flag"))
                {
                    throw new InvalidOperationException("Today's Bug-Catching Contest is already done on this save and the game allows one a day: start on the next contest day, or from a save made before it.");
                }
            }
            Dictionary<DayOfWeek, string> milestones = days.ToDictionary(day => day, day => MilestoneFor(day, generated, saved, bot.GameFileName));
            PokemonState party = await ReadPartyAsync(bot, reader, ct);
            if (party.BoxesLoaded && party.BoxPokemon.All(box => box.All(slot => slot is not null)))
            {
                throw new InvalidOperationException("The party has six Pokémon and the PC is full, so the guard refuses: free a place first.");
            }
            if (!planStep && !await ReachesTheGuardAsync(bot, party, logger, ct))
            {
                throw new InvalidOperationException("No path from where the bot stands to the guard in the Route 35 gatehouse. The only HM the bot uses is Cut, with the move in the party and the Hive Badge.");
            }
            return milestones;
        }

        private static InvalidOperationException Unread(string what) => new($"{what} could not be read; try again once the game is in the field.");

        private static async Task<PokemonState> ReadPartyAsync(IBot bot, PokemonStateReader reader, CancellationToken ct)
        {
            string unread = WildStart.PartyUnreadable;
            try
            {
                PokemonState party = await reader.GetPartyState(bot);
                if (party.PartySize < PokemonStateReader.MaxPartySize)
                {
                    return party;
                }
                unread = Unread("The PC boxes").Message;
                return await reader.GetPokemonState(bot, ct);
            }
            catch (Exception ex) when (PokemonStateReader.IsPartyReadFailure(ex))
            {
                throw new InvalidOperationException(unread, ex);
            }
        }

        private static async Task<bool> ReachesTheGuardAsync(IBot bot, PokemonState party, ILogger logger, CancellationToken ct)
        {
            Stopwatch sinceStart = Stopwatch.StartNew();
            int map = await bot.Overworld.GetMapIdAsync(ct);
            var (x, y) = await bot.Overworld.GetPositionAsync(ct);
            if (!bot.Profile.Graph!.HasNodes(map))
            {
                return false;
            }
            Direction facing = await bot.Overworld.GetFacingAsync(ct);
            Capability capability = await HgssFieldMove.ReadCapabilityAsync(party, new HgssSession(bot), sinceStart, logger, ct);
            return await bot.Profile.Pathfinding!.FindNodePath(map, x, y, Guard.Map, Guard.X, Guard.Y, capability, (byte)facing) is not null;
        }
    }
}
