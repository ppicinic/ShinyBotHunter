using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using ShinyBotHunter.BotEvents.Factories;
using ShinyBotHunter.Games;
using ShinyBotHunter.Macro;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Persistence.MongoDb;
using ShinyBotHunter.Service;

namespace ShinyBotHunter.Controllers
{
    public class PhaseMetadataController : ApiControllerBase
    {
        private PhaseInfoService phaseInfoService;
        private PokemonPersistenceService pokemonPersistenceService;
        private IEncounterDao encounterDao;
        private PokemonMetadataService pokemonMetadataService;
        private readonly MongoHuntPlanDao huntPlanDao;
        private readonly GameProfiles gameProfiles;
        private readonly RomInfoService romInfoService;
        private readonly BotService botService;
        public PhaseMetadataController(PhaseInfoService phaseInfoService, PokemonPersistenceService pokemonPersistenceService, IEncounterDao encounterDao, PokemonMetadataService pokemonMetadataService,
            MongoHuntPlanDao huntPlanDao, GameProfiles gameProfiles, RomInfoService romInfoService, BotService botService)
        {
            this.phaseInfoService = phaseInfoService;
            this.pokemonPersistenceService = pokemonPersistenceService;
            this.encounterDao = encounterDao;
            this.pokemonMetadataService = pokemonMetadataService;
            this.huntPlanDao = huntPlanDao;
            this.gameProfiles = gameProfiles;
            this.romInfoService = romInfoService;
            this.botService = botService;
        }

        /// <summary>
        /// Fills in the derived HasFemaleForm flag so the dashboard can render a gender marker. Not
        /// stored on the phase, so it has to be applied on every read.
        /// </summary>
        private PhaseInfo WithFormMetadata(PhaseInfo phaseInfo)
        {
            foreach (var pokemon in phaseInfo.Pokemon)
            {
                pokemon.HasFemaleForm = pokemonMetadataService.GetPokemonMetadata(pokemon.SpeciesId).HasFemaleForm;
            }
            return phaseInfo;
        }

        // The count cache's key of a row.
        private static string Key(PhasePokemonInfo pokemon) => pokemon.RequireSpecificForm ? pokemon.FormCode : CacheLoadRequest.SpeciesKey(pokemon.SpeciesId);

        // The card's name of each row, by position: "Unown (A)" for a letter row; the stored name stays the plain species name.
        internal static List<string> RowNames(PhaseInfo phaseInfo, PokemonMetadataService metadata)
            => phaseInfo.Pokemon.Select(p => metadata.RowName(p.SpeciesId, p.RequireSpecificForm ? p.FormCode : null)).ToList();

        private bool IsLocation(GameFlavor flavor, string locationId)
            => gameProfiles.Get(flavor).Milestones is { } milestones && PhaseInfoService.At(milestones, locationId).Count > 0;

        // The editor without a game file, the card with one. Without a location, today's phaseInfo and data plus the new fields.
        [HttpGet("phaseinfo/{game}/{phase}/{gameFileName?}")]
        public async Task<ActionResult> GetPhaseInfo(string game, string phase, string? gameFileName)
        {
            var gameFlavor = Enum.Parse<GameFlavor>(game);
            var phaseInfo = phaseInfoService.GetPhaseInfo(gameFlavor, phase);
            if (phaseInfo is null)
            {
                return NotFound();
            }
            var rsp = await pokemonPersistenceService.DashboardLoadRequestAsync(new CacheLoadRequest(gameFlavor, phaseInfo.Pokemon.Select(Key).ToList(),
                [phase], gameFileName is null ? [] : [gameFileName]));
            var seen = gameFileName is null ? null : phaseInfoService.Seen(gameFileName);
            SlotCondition? timeOfDay = seen?.Inputs.Hour is int h ? Plan.TimeOfDay(h) : null;
            return Ok(new
            {
                PhaseInfo = WithFormMetadata(phaseInfo),
                RowNames = RowNames(phaseInfo, pokemonMetadataService),
                Data = rsp,
                Live = seen?.Live ?? false,
                TimeOfDay = timeOfDay,
                SuggestedLocation = phaseInfo.Location is null ? Backfill.Suggestion(phaseInfo.Name) : null,
                Location = phaseInfo.Location is { } locationId ? LocationRows(gameFlavor, phaseInfo, locationId, gameFileName, seen, timeOfDay) : null
            });
        }

        // Each row's version mark, times and share at the milestone's location; built per request, never written onto the cached
        // rows, which concurrent cards for other files read. On a card, times and shares are the file's version's; null when the
        // file's ROM version is not known.
        private object? LocationRows(GameFlavor flavor, PhaseInfo phaseInfo, string locationId, string? gameFileName,
            (RateInputs Inputs, bool Live)? seen, SlotCondition? timeOfDay)
        {
            var profile = gameProfiles.Get(flavor);
            var milestones = profile.Milestones!;
            var at = PhaseInfoService.At(milestones, locationId);
            Milestone? milestone = null;
            RomVersion? onFile = null;
            if (gameFileName is not null)
            {
                if (romInfoService.GetByHandle(gameFileName)?.Version is not { } version)
                {
                    return null;
                }
                milestone = at.GetValueOrDefault(version);
                onFile = milestone is null ? null : version;
            }
            IEnumerable<Milestone> scope = gameFileName is null ? at.Values : milestone is null ? [] : [milestone];
            var shares = milestone is null ? null : MilestoneRows.Shares(milestone, profile.Rates, seen);
            var rows = phaseInfo.Pokemon.Select(p => (Pokemon: p, Times: PhaseInfoService.Times(scope, p.SpeciesId))).ToList();
            var first = at.Values.First();
            return new
            {
                first.Id,
                first.Name,
                first.Modality,
                Survive = shares?.Survive,
                Rows = rows.Select(r =>
                {
                    (double Share, string? Reason)? share = shares is { } s && s.Species.TryGetValue(r.Pokemon.SpeciesId, out var found) ? found : null;
                    var only = PhaseInfoService.OnlyVersion(milestones, at, r.Pokemon.SpeciesId);
                    return new
                    {
                        Key = Key(r.Pokemon),
                        Version = only,
                        r.Times,
                        Share = share?.Share * MilestoneRows.GenderFraction(r.Pokemon, pokemonMetadataService),
                        Reason = share?.Reason,
                        HiddenNow = PhaseInfoService.HiddenNow(only, onFile, r.Times, timeOfDay)
                    };
                }).ToList()
            };
        }

        [HttpPost("updatePhaseInfo/{game}/{phase}")]
        public async Task<ActionResult<PhaseInfo>> UpdatePhaseInfoAsync([FromBody] PhaseInfo phaseInfo)
        {
            if (phaseInfo.Location is { } locationId && !IsLocation(phaseInfo.Game, locationId))
            {
                return BadRequest($"{locationId} is not a location of {phaseInfo.GameName}");
            }
            return Ok(await phaseInfoService.AddOrUpdatePhaseInfoAsync(phaseInfo));
        }

        // The editor's location dropdown: one entry per id across the game's versions. Anchor is the first version's generated
        // spot, which is identical across versions today; the Plan Editor fills a step from it (A-6).
        [HttpGet("milestones/{game}/locations")]
        public ActionResult GetLocations(string game)
        {
            var milestones = gameProfiles.Get(Enum.Parse<GameFlavor>(game)).Milestones;
            if (milestones is null)
            {
                return NotFound();
            }
            return Ok(milestones.Values.SelectMany(v => v).DistinctBy(m => m.Id).OrderBy(m => m.Sound).ThenBy(m => m.Modality).ThenBy(m => m.Static is null ? m.Name : "")
                .Select(m => new { m.Id, m.Name, m.Modality, m.Sound, m.Anchor, m.Static }));
        }

        // "New from game data": the location's rows at the preset's amounts, for the version filter (both when left out). Stores nothing.
        [HttpGet("milestones/{game}/locations/{locationId}/seed")]
        public ActionResult GetSeed(string game, string locationId, [FromQuery] GoalPreset preset = GoalPreset.None, [FromQuery] RomVersion? version = null)
        {
            var milestones = gameProfiles.Get(Enum.Parse<GameFlavor>(game)).Milestones;
            if (milestones is null || PhaseInfoService.At(milestones, locationId) is not { Count: > 0 } at)
            {
                return NotFound();
            }
            if (version is { } v && !milestones.ContainsKey(v))
            {
                return BadRequest($"{v} is not a version of {game}");
            }
            List<(GoalEntry Entry, bool Hidden, RomVersion? Version, SlotCondition[] Times)> rows;
            try
            {
                rows = PhaseInfoService.Seed(milestones, locationId, version is { } only ? [only] : milestones.Keys.ToList(), preset, pokemonMetadataService);
            }
            catch (ArgumentException e)
            {
                // No female forms preset on Ruby and Sapphire, no version exclusives on Platinum.
                return BadRequest(e.Message);
            }
            return Ok(new
            {
                at.Values.First().Name,
                Location = locationId,
                Rows = rows.Select(r =>
                {
                    var metadata = pokemonMetadataService.GetPokemonMetadata(r.Entry.Species);
                    return new
                    {
                        SpeciesId = r.Entry.Species,
                        Name = metadata.PokemonName,
                        FormCode = r.Entry.FormCode ?? metadata.PokeApiName,
                        RequireSpecificForm = r.Entry.FormCode is not null,
                        metadata.HasFemaleForm,
                        r.Entry.Amount,
                        r.Hidden,
                        r.Version,
                        r.Times
                    };
                })
            });
        }

        // Attach and detach write only the milestone's location, never a row or an amount; seeded read-only milestones too.
        [HttpPut("milestones/{game}/{name}/location/{locationId}")]
        public async Task<ActionResult> AttachLocationAsync(string game, string name, string locationId)
        {
            var flavor = Enum.Parse<GameFlavor>(game);
            if (!IsLocation(flavor, locationId))
            {
                return NotFound();
            }
            return await phaseInfoService.SetLocationAsync(flavor, name, locationId) ? NoContent() : NotFound();
        }

        [HttpDelete("milestones/{game}/{name}/location")]
        public async Task<ActionResult> DetachLocationAsync(string game, string name)
            => await phaseInfoService.SetLocationAsync(Enum.Parse<GameFlavor>(game), name, null) ? NoContent() : NotFound();

        // E-3: the milestone's anchor from where the bot at pos stands, saved at once; a refusal is its sentence alone, with the
        // same mapping as BotController.StartAction.
        [HttpPut("milestones/{game}/{name}/anchor")]
        public async Task<ActionResult<MilestoneAnchor>> SetAnchorAsync(string game, string name, [FromQuery] int pos, [FromQuery] EncounterType encounterType,
            [FromQuery] int xRange, [FromQuery] int yRange)
        {
            try
            {
                return await botService.SetAnchorAsync(pos, Enum.Parse<GameFlavor>(game), name, encounterType, xRange, yRange) is { } anchor ? Ok(anchor) : NotFound();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = ex.Message, ContentType = "text/plain" };
            }
        }

        // E-4: needs no bot.
        [HttpDelete("milestones/{game}/{name}/anchor")]
        public async Task<ActionResult> ClearAnchorAsync(string game, string name)
            => await phaseInfoService.SetAnchorAsync(Enum.Parse<GameFlavor>(game), name, null) ? NoContent() : NotFound();

        // E-9: the headbutt milestone's trees for the game file of the bot at pos, each tree's kind from the trainer ID read from the bot (nothing else reads it since H12); species by name.
        [HttpGet("milestones/{game}/{name}/trees")]
        public async Task<ActionResult> GetTreesAsync(string game, string name, [FromQuery] int pos)
        {
            try
            {
                if (await botService.TreeOptionsAsync(pos, Enum.Parse<GameFlavor>(game), name) is not { } options)
                {
                    return NotFound();
                }
                return Ok(new
                {
                    options.GameFileName,
                    Trees = options.Trees.Select(t => new
                    {
                        t.Tree,
                        t.Kind,
                        Species = t.Species.Select(s => pokemonMetadataService.GetPokemonMetadata(s).PokemonName),
                        t.Stand,
                        t.Facing,
                        t.Useful
                    })
                });
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = ex.Message, ContentType = "text/plain" };
            }
        }

        // E-10: the tree, by its index in the location's list, saved for the game file at once; needs no bot. The location is read
        // on the game's first version, as SetAnchorAsync reads its modality.
        [HttpPut("milestones/{game}/{name}/tree")]
        public async Task<ActionResult> PickTreeAsync(string game, string name, [FromQuery] string gameFile, [FromQuery] int tree)
        {
            var flavor = Enum.Parse<GameFlavor>(game);
            if (phaseInfoService.GetPhaseInfo(flavor, name) is not { } phase)
            {
                return NotFound();
            }
            if (phase.Location is not { } location || gameProfiles.Get(flavor).Milestones is not { } milestones
                || PhaseInfoService.At(milestones, location).Values.FirstOrDefault() is not { Modality: Modality.Headbutt } generated)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = $"{name} is not at a headbutt location.", ContentType = "text/plain" };
            }
            if (!HeadbuttTrees.HasStand(generated, tree))
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = $"{generated.Name}: tree {tree + 1} has no stand.", ContentType = "text/plain" };
            }
            return await phaseInfoService.SetTreeAsync(flavor, name, gameFile, tree) ? NoContent() : NotFound();
        }

        // E-10: needs no bot, so a file's choice can be cleared while its bot is not running.
        [HttpDelete("milestones/{game}/{name}/tree")]
        public async Task<ActionResult> ClearTreeAsync(string game, string name, [FromQuery] string gameFile)
            => await phaseInfoService.SetTreeAsync(Enum.Parse<GameFlavor>(game), name, gameFile, null) ? NoContent() : NotFound();

        [HttpGet("phaseinfo/encounterRate/{game}/{phase}/{gameFileName?}")]
        public async Task<ActionResult<double>> GetEncounterRate(string game, string phase, string? gameFileName)
        {
            double result = await encounterDao.GetEncountersPerHour(Enum.Parse<GameFlavor>(game), phase, gameFileName);
            return Ok(result);
        }

        // The game's saved plans, sorted by name (FR-37a).
        [HttpGet("plans/{game}")]
        public async Task<ActionResult<List<Plan>>> GetPlansAsync(string game) => Ok(await huntPlanDao.ListAsync(Enum.Parse<GameFlavor>(game)));

        // The schema of each action a plan step may be, for the editor, which has no running bot to ask. A literal segment, so it
        // is routed ahead of plans/{game}.
        [HttpGet("plans/steps")]
        public ActionResult<EventArgumentOptions[]> GetPlanSteps() => Ok(Plan.StepActions.Select(StepSchema).ToArray());

        [HttpGet("plans/{game}/{name}")]
        public async Task<ActionResult<Plan>> GetPlanAsync(string game, string name)
            => await huntPlanDao.LoadAsync(Enum.Parse<GameFlavor>(game), name) is { } plan ? Ok(plan) : NotFound();

        // Saves the plan under the game and name of the route, whatever the body says. A step is checked against its action's
        // schema only; whether its milestone and party can run it is checked when the step starts.
        [HttpPut("plans/{game}/{name}")]
        public async Task<ActionResult> PutPlanAsync(string game, string name, [FromBody] Plan plan)
        {
            GameFlavor flavor = Enum.Parse<GameFlavor>(game);
            plan = plan with { Game = flavor, Name = name };
            var located = phaseInfoService.GetAllPhases([flavor])[flavor].Where(p => p.Location is not null || p.Anchor is not null).Select(p => p.Name).ToHashSet();
            if (PlanError(plan, gameProfiles.Get(flavor).Capabilities, located, [.. BotService.StaticLocations(gameProfiles.Get(flavor))]) is { } error)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = error, ContentType = "text/plain" };
            }
            try
            {
                await botService.SavePlanAsync(plan);
                return NoContent();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = ex.Message, ContentType = "text/plain" };
            }
        }

        // FR-37b: refused while a hunt uses the plan, with the same mapping as BotController.StartAction.
        [HttpDelete("plans/{game}/{name}")]
        public async Task<ActionResult> DeletePlanAsync(string game, string name)
        {
            try
            {
                await botService.DeletePlanAsync(Enum.Parse<GameFlavor>(game), name);
                return NoContent();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = ex.Message, ContentType = "text/plain" };
            }
        }

        [HttpPost("plans/{game}/{name}/rename")]
        public async Task<ActionResult> RenamePlanAsync(string game, string name, [FromQuery] string? to)
        {
            try
            {
                await botService.RenamePlanAsync(Enum.Parse<GameFlavor>(game), name, to);
                return NoContent();
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
            {
                return new ContentResult { StatusCode = StatusCodes.Status400BadRequest, Content = ex.Message, ContentType = "text/plain" };
            }
        }

        // Wait has no registry entry, so its schema is empty.
        private static EventArgumentOptions StepSchema(string action)
            => action == Plan.Wait ? new EventArgumentOptions { Name = Plan.Wait } : EventRegistry.Get(action).Options;

        // Read from the body as the dashboard posts it: the property names are the schema's, enums their names.
        private static readonly JsonSerializerOptions StepJson = new() { Converters = { new JsonStringEnumConverter() } };

        // PUT plans is the boundary for a plan: every step is a step action, with only its action's parameters, each where its
        // condition holds, and every required one. The rules are checked first, then the default; the first refusal is returned.
        // A step on a milestone in located, the game's milestones with a location or an anchor set, may leave out EncounterType:
        // Start then hunts it with the location's values (A-4, E-5).
        internal static string? PlanError(Plan plan, GameCapabilities caps, IReadOnlySet<string> located, IReadOnlyList<StaticLocation> statics)
        {
            if (!caps.HasHuntPlans)
            {
                return $"{plan.Game} has no in-game clock, so it has no plans.";
            }
            if (plan.Rules is null || plan.Rules.Any(r => r?.Times is null || r.Weekdays is null))
            {
                return "The plan's rules are malformed: each rule needs its times and weekdays lists.";
            }
            for (int i = 0; i < plan.Rules.Count; i++)
            {
                if (StepError(plan.Rules[i].Arguments, $"Rule {i + 1}", located, statics) is { } error)
                {
                    return error;
                }
            }
            return StepError(plan.Default, "The default", located, statics);
        }

        private static string? StepError(NewEventArguments? body, string step, IReadOnlySet<string> located, IReadOnlyList<StaticLocation> statics)
        {
            if (string.IsNullOrWhiteSpace(body?.EventName))
            {
                return $"{step} has no action.";
            }
            string action = body.EventName;
            if (action != Plan.Wait && EventRegistry.All.All(e => e.Name != action))
            {
                return $"{step}: {action} is not an action.";
            }
            if (!Plan.StepActions.Contains(action))
            {
                return $"{step}: {action} cannot be a plan step yet; a step is {string.Join(" or ", Plan.StepActions)}.";
            }
            EventArgumentOptions schema = StepSchema(action);
            var set = new Dictionary<string, string>();
            foreach (JsonProperty p in JsonSerializer.SerializeToElement(body, StepJson).EnumerateObject())
            {
                if (p.Name == nameof(NewEventArguments.EventName) || p.Value.ValueKind == JsonValueKind.Null || p.Value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(p.Value.GetString()))
                {
                    continue;
                }
                set[p.Name] = p.Value.ValueKind switch
                {
                    JsonValueKind.String => p.Value.GetString()!,
                    JsonValueKind.True => "true",
                    JsonValueKind.False => "false",
                    _ => p.Value.GetRawText()
                };
            }
            string[] declared = [.. schema.RequiredParameters ?? [], .. schema.OptionalParameters ?? [], .. schema.ConditionalParameters.Select(c => c.Name)];
            if (set.Keys.FirstOrDefault(name => !declared.Contains(name)) is { } undeclared)
            {
                return $"{step}: {undeclared} is not a parameter of {action}.";
            }
            foreach (ConditionalParameters cp in schema.ConditionalParameters.Where(c => set.ContainsKey(c.Name)))
            {
                bool equal = set.TryGetValue(cp.Condition.Name, out string? value) && value == cp.Condition.Value;
                if (cp.Condition.ConditionType == ConditionType.Eq && !equal)
                {
                    return $"{step}: {cp.Name} applies only when {cp.Condition.Name} is {cp.Condition.Value}.";
                }
                if (cp.Condition.ConditionType == ConditionType.Neq && equal)
                {
                    return $"{step}: {cp.Name} applies only when {cp.Condition.Name} is not {cp.Condition.Value}.";
                }
            }
            bool atALocation = body.PhaseName is { } phase && located.Contains(phase);
            if ((schema.RequiredParameters ?? []).FirstOrDefault(name => !set.ContainsKey(name) && !(atALocation && name == nameof(NewEventArguments.EncounterType))) is { } missing)
            {
                return $"{step}: {action} needs {missing}.";
            }
            // FR-25: a plan walks between its steps, so only a location that can be walked to can be one.
            if (action == "Static Encounter" && statics.FirstOrDefault(l => l.Choice == body.StaticEncounter) is { Walkable: false } stage)
            {
                return $"{step}: {stage.Choice} cannot be a plan step: the Mystri Stage cannot be walked to.";
            }
            return null;
        }
    }
}
