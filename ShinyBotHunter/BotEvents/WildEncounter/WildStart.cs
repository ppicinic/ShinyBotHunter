using System.Diagnostics;
using ShinyBotHunter.BotEvents.Target;
using ShinyBotHunter.Dashboard;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Pathfinding;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;
using ShinyBotHunter.Pokemon;

namespace ShinyBotHunter.BotEvents.WildEncounter
{
    public sealed class WildStart(IServiceProvider provider, ILogger logger)
    {
        internal static async Task<(IBotEvent Event, GameState State, string Name)> StartWildEncounter(HuntStart start)
        {
            var (leg, anchor, lead) = await new WildStart(start.Provider, start.Logger).BuildWildLegAsync(start.Bot!, start.Args, planStep: false);
            var wildPokemonEvent = new OrchestratorEvent(start.Provider, leg.EncounterParams, anchor);
            GameState state = NewGameStateForLeg(start.Bot!, leg, start.Refresh);
            if (lead is not null)
            {
                IReadOnlyList<string> lines = SpeedLinesAtRun(lead);
                foreach (string line in lines)
                {
                    start.Logger.LogInformation("[BotService] {Line}", line);
                }
                state.SpeedLines = lines;
                state.LeadLevel = lead.Level;
            }
            state.State.Push(EventState.Init);
            return (wildPokemonEvent, state, leg.PhaseName);
        }

        internal async Task<(EventLeg Leg, MilestoneAnchor? Anchor, PokemonData? Lead)> BuildWildLegAsync(IBot bot, NewEventArguments args, bool planStep)
        {
            GameCapabilities caps = bot.Profile.Capabilities;
            var ruledOut = DisabledByCapabilities(bot.Profile.Flavor, caps, bot.Profile.IsPickupMember is not null);
            foreach (var (param, value) in new[] { ("EncounterType", args.EncounterType?.ToString()), ("Pickup", args.Pickup == true ? "true" : null), ("CatchShinies", args.CatchShinies == true ? "true" : null) })
            {
                if (value is not null && ruledOut.TryGetValue(param, out var reasons) && reasons.TryGetValue(value, out var reason))
                {
                    throw new ArgumentException(reason);
                }
            }
            Milestone? generated = RefuseMilestone(bot, args.PhaseName, args.EncounterType);
            if (args.PhaseName is { } phaseName && bot.Profile.Milestones is not null && provider.GetRequiredService<RomInfoService>().GetByHandle(bot.GameFileName)?.Version is not null
                && PhaseInfoService.OffFileRefusal(provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(bot.GameFlavor, phaseName), bot.GameFileName) is { } offFile)
            {
                throw new ArgumentException(offFile);
            }
            if ((args.TrainType ?? TrainType.None) != TrainType.None && bot.Profile.TrainingRefusal?.Invoke(bot.Addresses) is { } refusal)
            {
                throw new ArgumentException(refusal);
            }
            if (args.Pickup == true && (args.TrainType ?? TrainType.None) == TrainType.None)
            {
                throw new ArgumentException(PickupNeedsTrainMode);
            }
            PokemonData? lead = null;
            if (caps.HasWildRunChecks)
            {
                lead = await WildRefusalAsync(bot);
            }
            // Before the party check, so a headbutt location gets its Headbutt check.
            NewEventLegArguments asked = args.ToLeg();
            bool typeSent = asked.EncounterType is not null;
            MilestoneAnchor? SetOnTheMilestone() => args.PhaseName is { } name ? provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(bot.GameFlavor, name)?.Anchor : null;
            MilestoneAnchor? set = typeSent ? null : SetOnTheMilestone();
            if (!typeSent && (generated is not null || set is not null))
            {
                (asked.EncounterType, asked.xRange, asked.yRange) = LocationValues(generated, set);
            }
            PokemonState? party = await RefuseFromFreshPartyAsync(bot, asked.EncounterType == EncounterType.Headbutt, args.Pickup == true);
            await RefuseMissingRodAsync(bot, [asked.EncounterType]);
            EventLeg leg = ValidateAndBuildLeg(asked, bot.GameFileName, bot.GameFlavor);
            if (typeSent)
            {
                set = SetOnTheMilestone();
            }
            // After the anchor, so a chosen tree without a stand is refused before the trainer ID is read.
            TreeChoice? chosen = args.PhaseName is { } named
                ? provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(bot.GameFlavor, named)?.Trees?.FirstOrDefault(t => t.GameFile == bot.GameFileName)
                : null;
            (leg, MilestoneAnchor? anchor) = AnchoredLeg(bot, leg, generated, set, chosen);
            if (generated is not null && Milestone.IsRod(generated.Modality) && await FishingSpotRefusalAsync(bot, generated, anchor) is { } badSpot)
            {
                throw new InvalidOperationException(badSpot);
            }
            if (generated is { Modality: Modality.Headbutt })
            {
                SlotCondition? kind = await HuntedTreeKindAsync(bot, generated, chosen, party!, planStep, logger);
                leg = leg with { EncounterParams = leg.EncounterParams with { TreeKind = kind, TreeLocation = kind is null ? null : generated.Id } };
            }
            return (leg, anchor, lead);
        }

        private Milestone? RefuseMilestone(IBot bot, string? phaseName, EncounterType? type)
        {
            RefuseNoHuntYet(bot, phaseName);
            Milestone? generated = Located(bot, phaseName);
            if ((EncounterTypeRefusal(generated, type) ?? RodMilestoneRefusal(generated?.Name, generated?.Modality, type)) is { } wrongType)
            {
                throw new ArgumentException(wrongType);
            }
            return generated;
        }

        internal Milestone? Located(IBot bot, string? phaseName)
            => phaseName is not null && bot.Profile.Milestones is not null && provider.GetRequiredService<RomInfoService>().GetByHandle(bot.GameFileName)?.Version is { } version
                ? MilestoneRows.FindMilestone(bot.Profile.Milestones, version, provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(bot.GameFlavor, phaseName)?.Location)
                : null;

        private (EventLeg Leg, MilestoneAnchor? Anchor) AnchoredLeg(IBot bot, EventLeg leg, Milestone? generated, MilestoneAnchor? set,
            TreeChoice? chosen)
        {
            MilestoneAnchor? anchor = MilestoneAnchor.For(set, chosen, generated);
            if (anchor is not null && generated is { Modality: Modality.Land }
                && MilestoneFile.AnchorTileStop(generated, anchor.Anchor, bot.Profile.Maps!, bot.Profile.LandTileKind!(generated)) is { } notOfTheKind)
            {
                throw new InvalidOperationException(notOfTheKind);
            }
            if (anchor is not null)
            {
                logger.LogInformation("[BotService] {Milestone}: hunting from the anchor map {Map} ({X}, {Y}), {HowHunted} ({Source})", generated?.Name ?? leg.PhaseName, anchor.Anchor.Map, anchor.Anchor.X, anchor.Anchor.Y,
                    HowHunted(leg.EncounterParams), ReferenceEquals(anchor, set) ? "set on this milestone" : generated is { Modality: Modality.Headbutt } && chosen is not null ? "chosen for this file" : "generated");
            }
            return (leg, anchor);
        }

        internal static async Task<SlotCondition?> HuntedTreeKindAsync(IBot bot, Milestone generated, TreeChoice? chosen, PokemonState party, bool planStep, ILogger logger)
        {
            int tree;
            if (chosen is not null)
            {
                tree = chosen.Tree;
            }
            else
            {
                if (planStep) throw new InvalidOperationException(HeadbuttTrees.PlanStepNeedsTree(generated.Name, bot.GameFileName));
                int map = await bot.Overworld.GetMapIdAsync(CancellationToken.None);
                var (x, y) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
                tree = HeadbuttTrees.Faced(generated, map, x, y, await bot.Overworld.GetFacingAsync(CancellationToken.None))
                    ?? throw new InvalidOperationException(HeadbuttTrees.NoTreeFaced(generated.Name, bot.GameFileName));
                logger.LogInformation("[BotService] {Milestone}: no tree chosen for this file; headbutting tree {Tree}, which the bot faces from map {Map} ({X}, {Y})", generated.Name, tree + 1, map, x, y);
            }
            SlotCondition? kind = HeadbuttTrees.Kind(generated, tree, await HeadbuttTrainerIdAsync(bot, party, logger));
            logger.LogInformation("[BotService] {Milestone}: tree {Tree} {Kind} on this file", generated.Name, tree + 1, kind is { } k ? $"is a {k}" : "gives nothing");
            return kind;
        }

        private static async Task<uint> HeadbuttTrainerIdAsync(IBot bot, PokemonState party, ILogger logger)
        {
            uint trainerId = await bot.Profile.ReadTrainerId!(bot, CancellationToken.None)
                ?? throw new InvalidOperationException(HeadbuttTrees.TrainerIdUnreadable);
            var (compared, refusal) = HeadbuttTrees.CrossCheckTrainerId(trainerId, party);
            if (refusal is not null)
            {
                throw new InvalidOperationException(refusal);
            }
            logger.LogInformation("[BotService] Trainer ID {TrainerId} (visible {VisibleId}), {CrossCheck}", trainerId, (ushort)trainerId,
                compared ? "matching the party's own Pokémon" : "not cross-checked: no party Pokémon has the visible ID");
            return trainerId;
        }

        internal static async Task<(IBotEvent Event, GameState State, string Name)> StartChainedEncounter(HuntStart start)
        {
            NewEventArguments args = start.Args;
            IBot bot = start.Bot!;
            var wild = new WildStart(start.Provider, start.Logger);
            if (args.Legs is null || args.Legs.Count == 0)
            {
                throw new ArgumentException("At least one leg must be supplied for Chained Encounter.");
            }
            if (args.Legs.Any(l => l.Pickup == true && (l.TrainType ?? TrainType.None) == TrainType.None))
            {
                throw new ArgumentException(PickupNeedsTrainMode);
            }
            foreach (var leg in args.Legs)
            {
                wild.RefuseNoHuntYet(bot, leg.PhaseName);
                Milestone? located = wild.Located(bot, leg.PhaseName);
                string? contest = located?.Modality == Modality.BugContest ? EncounterTypeRefusal(located, leg.EncounterType) : null;
                if ((contest ?? RodMilestoneRefusal(located?.Name, located?.Modality, leg.EncounterType)) is { } wrongType)
                {
                    throw new ArgumentException(wrongType);
                }
            }
            await wild.RefuseFromFreshPartyAsync(bot, args.Legs.Any(l => l.EncounterType == EncounterType.Headbutt), args.Legs.Any(l => l.Pickup == true));
            await wild.RefuseMissingRodAsync(bot, args.Legs.Select(l => l.EncounterType));
            var legs = args.Legs.Select(x => wild.ValidateAndBuildLeg(x, bot.GameFileName, bot.GameFlavor)).ToList();

            var chainedEvent = new ChainedOrchestratorEvent(start.Provider, legs);
            GameState state = NewGameStateForLeg(bot, legs[0], start.Refresh);
            state.State.Push(EventState.Init);
            string name = $"Chain ({legs.Count}): {string.Join(" -> ", legs.Select(x => x.PhaseName))}";
            return (chainedEvent, state, name);
        }

        private EventLeg ValidateAndBuildLeg(NewEventLegArguments args, string gameFileName, GameFlavor flavor)
        {
            if (args.PhaseName is null || args.TargetType is null)
            {
                throw new ArgumentException($"PhaseName cannot be null for Wild Pokemon Encounter Event.");
            }
            if (args.EncounterType is null)
            {
                throw new ArgumentException($"EncounterType must be supplied for Wild Pokemon Encounter Event");
            }
            var targetType = Enum.Parse<TargetType>(args.TargetType);
            ITarget target = targetType switch
            {
                TargetType.PhaseTarget => new PhaseTarget(provider, flavor, args.PhaseName, gameFileName),
                TargetType.NoTarget => new NoTarget(),
                _ => new ShinyTarget(),
            };
            int xRange = args.xRange ?? 0;
            int yRange = args.yRange ?? 0;

            if (args.EncounterType == EncounterType.Run)
            {
                if (yRange < 0 || xRange < 0)
                {
                    throw new ArgumentException($"X and Y range must be non-negative values");
                }
                if (yRange == 0 && xRange == 0)
                {
                    throw new ArgumentException($"A x or y range must be supplied for Run Encounter Event");
                }
                if (yRange > 0 && xRange > 0)
                {
                    throw new ArgumentException($"Only x or y range must be supplied, not both.");
                }
            }
            TrainType trainType = args.TrainType ?? TrainType.None;
            if (trainType != TrainType.None && (args.TargetLevel is null || args.TargetLevel <= 0))
            {
                throw new ArgumentException("TargetLevel must be a positive value when a train mode is enabled.");
            }
            if (targetType == TargetType.NoTarget && trainType == TrainType.None)
            {
                throw new ArgumentException("A train mode must be supplied when TargetType is NoTarget, otherwise the event has no stopping condition.");
            }
            int? switchSlot = null;
            if (trainType == TrainType.Switch)
            {
                switchSlot = args.SwitchSlot ?? 2;
                if (switchSlot < 2 || switchSlot > 6)
                {
                    throw new ArgumentException("SwitchSlot must be between 2 and 6 for Switch train mode.");
                }
            }

            return new EventLeg(
                target,
                args.PhaseName,
                new EncounterParams(args.EncounterType.Value, yRange, xRange),
                trainType,
                trainType != TrainType.None ? args.TargetLevel : null,
                switchSlot,
                args.Pickup ?? false,
                args.CatchShinies ?? false);
        }

        private static GameState NewGameStateForLeg(IBot bot, EventLeg leg, Func<Task> refresh)
        {
            return new GameState()
            {
                OriginalBattleMode = leg.TrainType != TrainType.None ? BattleMode.Battle : BattleMode.Flee,
                Profile = bot.Profile,
                RefreshDashboard = refresh,
                Target = leg.Target,
                Milestone = leg.PhaseName,
                Bot = bot,
                TrainType = leg.TrainType,
                Pickup = leg.Pickup,
                CatchShinies = leg.CatchShinies,
                TargetLevel = leg.TargetLevel,
                SwitchSlot = leg.SwitchSlot,
            };
        }

        private const ushort MoveHeadbutt = 29;

        internal const string PartyUnreadable = "The party could not be read; try again once the game is in the field.";
        private const string NoPickupMember = "No Pokémon in your party has the Pickup ability.";
        private const string PickupNeedsTrainMode = "Pickup needs a train mode: the Pokémon must be knocked out, not fled from.";
        private const string NoFishing = "This game has no fishing hunt yet.";
        private const string KeyItemsUnreadable = "The Key Items could not be read; try again once the game is in the field.";

        internal static readonly EncounterType[] FishingTypes = [EncounterType.FishOldRod, EncounterType.FishGoodRod, EncounterType.FishSuperRod];

        internal static Dictionary<string, Dictionary<string, string>> DisabledByCapabilities(GameFlavor flavor, GameCapabilities c, bool hasPickup)
        {
            RomVersion[] versions = [.. Enum.GetValues<RomVersion>().Where(v => GoalPresets.Flavor(v) == flavor)];
            string games = string.Join(" and ", versions);
            string have = versions.Length == 1 ? "has" : "have";
            var disabled = new Dictionary<string, Dictionary<string, string>>();
            if (!c.HasHeadbuttTrees)
            {
                disabled["EncounterType"] = new() { [nameof(EncounterType.Headbutt)] = $"{games} {have} no Headbutt trees." };
            }
            if (!hasPickup)
            {
                disabled["Pickup"] = new() { ["true"] = $"{games} {have} no Pickup yet." };
            }
            if (!c.HasFishing)
            {
                disabled.TryAdd("EncounterType", new());
                foreach (EncounterType type in FishingTypes)
                {
                    disabled["EncounterType"][type.ToString()] = NoFishing;
                }
            }
            if (!c.HasAutoCatch)
            {
                disabled["CatchShinies"] = new() { ["true"] = $"{games} {have} no auto-catch." };
            }
            return disabled;
        }

        internal static async Task<string?> CenterWarningAsync(GameProfile profile, (int Map, int X, int Y) spot)
        {
            string? place;
            try
            {
                place = profile.Maps!.GetMapLookup(spot.Map).Place;
            }
            catch (KeyNotFoundException ex)
            {
                throw new ArgumentException($"{profile.Flavor} has no map {spot.Map}.", ex);
            }
            PathfindingService pathfinding = profile.Pathfinding!;
            if (await pathfinding.FindClosestPokemonCenter(spot.Map, spot.X, spot.Y, new Capability(), (byte)Direction.None) is { } toCenter)
            {
                Node center = toCenter.Last().Node;
                if (await pathfinding.FindNodePath(center.MapId, center.X, center.Y, spot.Map, spot.X, spot.Y, new Capability(), (byte)Direction.None, startInternalId: true) is not null)
                {
                    return null;
                }
            }
            return $"No way on foot to a Pokémon Center and back from {place} ({spot.X}, {spot.Y}). When a heal is due, the hunt stops and waits for you.";
        }

        internal async Task<PokemonState?> ReadPartyAsync(IBot bot)
        {
            PokemonState party;
            try
            {
                party = await provider.GetRequiredService<PokemonStateReader>().GetPartyState(bot);
            }
            catch (Exception ex) when (PokemonStateReader.IsPartyReadFailure(ex) || ex is ObjectDisposedException)
            {
                logger.LogWarning(ex, "[BotService] Could not read the party for the Run checks: ");
                return null;
            }
            return party.PartySize == 0 ? null : party;
        }

        internal async Task<Modality[]?> ReadRodsAsync(IBot bot)
        {
            try
            {
                return await bot.Profile.ReadRodsInBag!(bot, CancellationToken.None);
            }
            catch (Exception ex) when (PokemonStateReader.IsPartyReadFailure(ex) || ex is ObjectDisposedException)
            {
                logger.LogWarning(ex, "[BotService] Could not read the Key Items for the rods: ");
                return null;
            }
        }

        internal static string? RodRefusal(EncounterType type, Modality[]? rods)
        {
            if (EncounterParams.RodOf(type) is not { } rod)
            {
                return null;
            }
            if (rods is null)
            {
                return KeyItemsUnreadable;
            }
            return rods.Contains(rod) ? null : $"The {RodName(rod)} is not in your Key Items.";
        }

        private static string RodName(Modality rod) => rod switch
        {
            Modality.OldRod => "Old Rod",
            Modality.GoodRod => "Good Rod",
            _ => "Super Rod",
        };

        internal static string? HeadbuttRefusal(PokemonState? party)
        {
            if (party is null)
            {
                return PartyUnreadable;
            }
            for (int i = 0; i < party.PartySize; i++)
            {
                var pokemon = party.PartyPokemon[i]!;
                if (pokemon.Move1 == MoveHeadbutt || pokemon.Move2 == MoveHeadbutt || pokemon.Move3 == MoveHeadbutt || pokemon.Move4 == MoveHeadbutt)
                {
                    return null;
                }
            }
            return "No Pokémon in your party knows Headbutt.";
        }

        internal static string? PickupRefusal(PokemonState? party, Func<PokemonData, bool> isPickupMember)
        {
            if (party is null)
            {
                return PartyUnreadable;
            }
            for (int i = 0; i < party.PartySize; i++)
            {
                if (isPickupMember(party.PartyPokemon[i]!))
                {
                    return null;
                }
            }
            return NoPickupMember;
        }

        internal const string StandInTheField = "Close any menu or message and stand in the field.";
        internal const string LeadFainted = "The first Pokémon in the party has fainted.";
        internal const string ShinyLeadLine = "A shiny first Pokémon adds about 1.2 s to every battle.";

        internal static IReadOnlyList<string> SpeedLinesAtRun(PokemonData lead) => lead.IsShiny ? [ShinyLeadLine] : [];

        private async Task<PokemonData> WildRefusalAsync(IBot bot)
        {
            if ((await bot.State.ReadAsync(CancellationToken.None)).Screen != GameScreen.FieldFree)
            {
                throw new InvalidOperationException(StandInTheField);
            }
            if (bot.Profile.WildStartRefusal is { } wildStartRefusal && await wildStartRefusal(bot, CancellationToken.None) is { } refusal)
            {
                throw new InvalidOperationException(refusal);
            }
            PokemonState party;
            try
            {
                party = await provider.GetRequiredService<PokemonStateReader>().GetPartyState(bot);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "[BotService] Could not read the party for the Run checks: ");
                throw new InvalidOperationException(PartyUnreadable, ex);
            }
            if (party.PartySize == 0 || party.PartyPokemon[0]!.HP == 0)
            {
                throw new InvalidOperationException(LeadFainted);
            }
            return party.PartyPokemon[0]!;
        }

        private async Task<PokemonState?> RefuseFromFreshPartyAsync(IBot bot, bool headbutt, bool pickup)
        {
            if (!headbutt && !pickup)
            {
                return null;
            }
            PokemonState? party = await ReadPartyAsync(bot);
            if (headbutt && HeadbuttRefusal(party) is { } headbuttReason)
            {
                throw new ArgumentException(headbuttReason);
            }
            if (pickup && PickupRefusal(party, bot.Profile.IsPickupMember!) is { } pickupReason)
            {
                throw new ArgumentException(pickupReason);
            }
            return party;
        }

        private async Task RefuseMissingRodAsync(IBot bot, IEnumerable<EncounterType?> types)
        {
            List<EncounterType> fishing = types.OfType<EncounterType>().Where(FishingTypes.Contains).ToList();
            if (fishing.Count == 0)
            {
                return;
            }
            Modality[]? rods = await ReadRodsAsync(bot);
            if (fishing.Select(type => RodRefusal(type, rods)).FirstOrDefault(reason => reason is not null) is { } refusal)
            {
                throw new ArgumentException(refusal);
            }
        }

        private void RefuseNoHuntYet(IBot bot, string? phaseName)
        {
            if (Milestone.NoHuntYet(Located(bot, phaseName), bot.Profile.Capabilities.HasFishing) is { } refusal)
            {
                throw new ArgumentException(refusal);
            }
        }

        internal static string? EncounterTypeRefusal(Milestone? generated, EncounterType? type) => (generated?.Modality, type) switch
        {
            (Modality.Static, _) => $"{generated!.Name} is hunted with Static Encounter.",
            (Modality.BugContest, _) => $"{generated!.Name} is hunted with Bug-Catching Contest.",
            (Modality.Land, EncounterType.Headbutt) or (Modality.Headbutt, EncounterType.Run or EncounterType.Spin) => $"{generated!.Name} is not hunted with {type}.",
            _ => null,
        };

        internal static string? RodMilestoneRefusal(string? name, Modality? modality, EncounterType? type)
        {
            if (modality is null || type is not { } sent)
            {
                return null;
            }
            Modality? milestoneRod = Milestone.IsRod(modality) ? modality : null;
            return EncounterParams.RodOf(sent) == milestoneRod ? null : $"{name} is not hunted with {TypeName(sent)}.";
        }

        private static string TypeName(EncounterType type) => EncounterParams.RodOf(type) is { } rod ? $"Fishing ({RodName(rod)})" : type.ToString();

        internal async Task<string?> FishingSpotRefusalAsync(IBot bot, Milestone generated, MilestoneAnchor? anchor)
        {
            if (anchor is null)
            {
                return $"{generated.Name}: no fishing spot; stand facing its water and set the anchor in the Milestone Editor.";
            }
            var (map, x, y, _, _) = anchor.Anchor;
            if (!generated.Maps.Contains(map))
            {
                return $"{generated.Name}: the anchor ({x}, {y}) is on map {map}, which is not part of this location.";
            }
            Map tiles = bot.Profile.Maps!.GetMap(map);
            var (aheadX, aheadY) = anchor.Facing switch
            {
                Direction.Up => (x, y - 1),
                Direction.Down => (x, y + 1),
                Direction.Left => (x - 1, y),
                Direction.Right => (x + 1, y),
                _ => (x, y),
            };
            if (aheadX < 0 || aheadY < 0 || aheadX >= tiles.Width || aheadY >= tiles.Height || tiles[aheadY, aheadX] != Constant.MAP_Surf)
            {
                return $"{generated.Name}: the anchor ({x}, {y}) facing {anchor.Facing} does not face water.";
            }
            int botMap = await bot.Overworld.GetMapIdAsync(CancellationToken.None);
            var (botX, botY) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
            if (botMap == map && botX == x && botY == y)
            {
                return null;
            }
            if (bot.Profile.Graph!.HasNodes(botMap))
            {
                Direction facing = await bot.Overworld.GetFacingAsync(CancellationToken.None);
                Stopwatch sinceStart = Stopwatch.StartNew();
                PokemonState? party = await ReadPartyAsync(bot);
                Capability capability = await bot.Profile.ReadWalkCapability!(bot, party, sinceStart, logger, CancellationToken.None);
                if (await bot.Profile.Pathfinding!.FindNodePath(botMap, botX, botY, map, x, y, capability, (byte)facing) is not null)
                {
                    return null;
                }
            }
            return $"{generated.Name}: no path from where the bot stands to the anchor ({x}, {y}). The only HM the bot uses is Cut, with the move in the party and the Hive Badge. Standing on the anchor, the hunt can start.";
        }

        internal static (EncounterType Type, int XRange, int YRange) LocationValues(Milestone? generated, MilestoneAnchor? set)
        {
            if (generated is { Modality: Modality.Headbutt })
            {
                return (EncounterType.Headbutt, 0, 0);
            }
            if (generated is not null && Milestone.IsRod(generated.Modality))
            {
                return (FishingTypes.Single(type => EncounterParams.RodOf(type) == generated.Modality), 0, 0);
            }
            Anchor anchor = MilestoneAnchor.For(set, null, generated)?.Anchor
                ?? throw new ArgumentException($"{generated!.Name}: no hunting spot; choose Run or Spin.");
            return (anchor.XRange == 0 && anchor.YRange == 0 ? EncounterType.Spin : EncounterType.Run, anchor.XRange, anchor.YRange);
        }

        internal static string HowHunted(EncounterParams encounter) => encounter switch
        {
            { type: EncounterType.Run, xRange: > 0 } => $"run left-right ±{encounter.xRange}",
            { type: EncounterType.Run } => $"run up-down ±{encounter.yRange}",
            { type: EncounterType.Spin } => "spin",
            _ when EncounterParams.RodOf(encounter.type) is { } rod => $"fish with the {RodName(rod)}",
            _ => "headbutt",
        };

        internal async Task<MilestoneAnchor?> SetAnchorAsync(int pos, IBot bot, GameFlavor game, string name, EncounterType type, int xRange, int yRange)
        {
            var phaseInfos = provider.GetRequiredService<PhaseInfoService>();
            if (phaseInfos.GetPhaseInfo(game, name) is not { } phase)
            {
                return null;
            }
            Modality? modality = phase.Location is { } location && provider.GetRequiredService<GameProfiles>().Get(game).Milestones is { } milestones
                ? PhaseInfoService.At(milestones, location).Values.FirstOrDefault()?.Modality
                : null;
            if (AnchorRefusal(pos, bot.GameFlavor, bot.Profile.Capabilities, game, name, modality, type, xRange, yRange) is { } refusal)
            {
                throw new ArgumentException(refusal);
            }
            if ((await bot.State.ReadAsync(CancellationToken.None)).Screen != GameScreen.FieldFree)
            {
                throw new InvalidOperationException(StandInTheField);
            }
            int map = await bot.Overworld.GetMapIdAsync(CancellationToken.None);
            var (x, y) = await bot.Overworld.GetPositionAsync(CancellationToken.None);
            bool still = type == EncounterType.Spin || FishingTypes.Contains(type);
            var anchor = new MilestoneAnchor(new Anchor(map, x, y, still ? 0 : xRange, still ? 0 : yRange), await bot.Overworld.GetFacingAsync(CancellationToken.None));
            return await phaseInfos.SetAnchorAsync(game, name, anchor) ? anchor : null;
        }

        internal async Task<(string GameFileName, List<TreeOption> Trees)?> TreeOptionsAsync(int pos, IBot bot, GameFlavor game, string name)
        {
            if (provider.GetRequiredService<PhaseInfoService>().GetPhaseInfo(game, name) is not { } phase)
            {
                return null;
            }
            if (bot.GameFlavor != game)
            {
                throw new ArgumentException($"Bot #{pos} plays {bot.GameFlavor}; {name} is a {game} milestone.");
            }
            if (Located(bot, name) is not { Modality: Modality.Headbutt } generated)
            {
                throw new ArgumentException($"{name} is not at a headbutt location.");
            }
            PokemonState? party = await RefuseFromFreshPartyAsync(bot, headbutt: true, pickup: false);
            uint trainerId = await HeadbuttTrainerIdAsync(bot, party!, logger);
            var caught = await provider.GetRequiredService<PokemonPersistenceService>().GetCaughtPokemonAsync(bot.GameFlavor);
            var wanted = MilestoneRows.Wanted(phase, MilestoneRows.Counted(phase, bot.Profile.Milestones, provider.GetRequiredService<RomInfoService>().GetByHandle(bot.GameFileName)?.Version),
                caught.Where(c => c.GameFileName == bot.GameFileName), generated.Slots.Select(s => s.Species), provider.GetRequiredService<PokemonMetadataService>());
            return (bot.GameFileName, HeadbuttTrees.Options(generated, trainerId, wanted));
        }

        internal static string? AnchorRefusal(int pos, GameFlavor botGame, GameCapabilities caps, GameFlavor game, string name, Modality? modality,
            EncounterType type, int xRange, int yRange)
        {
            if (botGame != game)
            {
                return $"Bot #{pos} plays {botGame}; {name} is a {game} milestone.";
            }
            if (modality == Modality.Headbutt)
            {
                return $"{name} is at a headbutt location; pick a tree instead.";
            }
            if (modality == Modality.Static)
            {
                return $"{name} is at a static location; its anchor is the game data's.";
            }
            if (!caps.HasOverworldNavigation)
            {
                return $"{botGame} cannot walk to an anchor.";
            }
            if (caps.HasFishing && RodMilestoneRefusal(name, modality, type) is { } wrongType)
            {
                return wrongType;
            }
            if (type == EncounterType.Spin || (caps.HasFishing && FishingTypes.Contains(type)))
            {
                return null;
            }
            if (xRange < 0 || yRange < 0)
            {
                return "X and Y range must be non-negative values";
            }
            if (xRange == 0 && yRange == 0)
            {
                return "A x or y range must be supplied for Run Encounter Event";
            }
            return xRange > 0 && yRange > 0 ? "Only x or y range must be supplied, not both." : null;
        }
    }
}
