using Microsoft.AspNetCore.Mvc;
using ShinyBotHunter.BotControl;
using ShinyBotHunter.BotEvents;
using ShinyBotHunter.BotEvents.Plans;
using ShinyBotHunter.GameIdentity;
using ShinyBotHunter.Games;
using ShinyBotHunter.Milestones;
using ShinyBotHunter.Persistence;
using ShinyBotHunter.Pokedex;

namespace ShinyBotHunter.Controllers
{
    [ApiController]
    [Route("api")]
    public class PhaseMetadataController : ControllerBase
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

        private PhaseInfo WithFormMetadata(PhaseInfo phaseInfo)
        {
            foreach (var pokemon in phaseInfo.Pokemon)
            {
                pokemon.HasFemaleForm = pokemonMetadataService.GetPokemonMetadata(pokemon.SpeciesId).HasFemaleForm;
            }
            return phaseInfo;
        }

        private static string Key(PhasePokemonInfo pokemon) => pokemon.RequireSpecificForm ? pokemon.FormCode : CacheLoadRequest.SpeciesKey(pokemon.SpeciesId);

        internal static List<string> RowNames(PhaseInfo phaseInfo, PokemonMetadataService metadata)
            => phaseInfo.Pokemon.Select(p => metadata.RowName(p.SpeciesId, p.RequireSpecificForm ? p.FormCode : null)).ToList();

        private bool IsLocation(GameFlavor flavor, string locationId)
            => gameProfiles.Get(flavor).Milestones is { } milestones && PhaseInfoService.At(milestones, locationId).Count > 0;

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
            SlotCondition? timeOfDay = seen?.Inputs.Hour is int h ? MilestoneRows.TimeOfDay(h) : null;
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

        // Built per request, never written onto the cached rows, which concurrent cards for other files read.
        // Null when the file's ROM version is not known.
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

        // One entry per id across the game's versions; Anchor is the first version's, identical across versions today.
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
            var rows = PhaseInfoService.Seed(milestones, locationId, version is { } only ? [only] : milestones.Keys.ToList(), preset, pokemonMetadataService);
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

        [HttpPut("milestones/{game}/{name}/anchor")]
        public async Task<ActionResult<MilestoneAnchor>> SetAnchorAsync(string game, string name, [FromQuery] int pos, [FromQuery] EncounterType encounterType,
            [FromQuery] int xRange, [FromQuery] int yRange)
        {
            return await botService.SetAnchorAsync(pos, Enum.Parse<GameFlavor>(game), name, encounterType, xRange, yRange) is { } anchor ? Ok(anchor) : NotFound();
        }

        [HttpDelete("milestones/{game}/{name}/anchor")]
        public async Task<ActionResult> ClearAnchorAsync(string game, string name)
            => await phaseInfoService.SetAnchorAsync(Enum.Parse<GameFlavor>(game), name, null) ? NoContent() : NotFound();

        [HttpGet("milestones/{game}/{name}/trees")]
        public async Task<ActionResult> GetTreesAsync(string game, string name, [FromQuery] int pos)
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

        // The location is read on the game's first version, as SetAnchorAsync reads its modality.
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
                return BadRequest($"{name} is not at a headbutt location.");
            }
            if (!HeadbuttTrees.HasStand(generated, tree))
            {
                return BadRequest($"{generated.Name}: tree {tree + 1} has no stand.");
            }
            return await phaseInfoService.SetTreeAsync(flavor, name, gameFile, tree) ? NoContent() : NotFound();
        }

        [HttpDelete("milestones/{game}/{name}/tree")]
        public async Task<ActionResult> ClearTreeAsync(string game, string name, [FromQuery] string gameFile)
            => await phaseInfoService.SetTreeAsync(Enum.Parse<GameFlavor>(game), name, gameFile, null) ? NoContent() : NotFound();

        [HttpGet("phaseinfo/encounterRate/{game}/{phase}/{gameFileName?}")]
        public async Task<ActionResult<double>> GetEncounterRate(string game, string phase, string? gameFileName)
        {
            double result = await encounterDao.GetEncountersPerHour(Enum.Parse<GameFlavor>(game), phase, gameFileName);
            return Ok(result);
        }

        [HttpGet("plans/{game}")]
        public async Task<ActionResult<List<Plan>>> GetPlansAsync(string game) => Ok(await huntPlanDao.ListAsync(Enum.Parse<GameFlavor>(game)));

        [HttpGet("plans/steps")]
        public ActionResult<EventArgumentOptions[]> GetPlanSteps() => Ok(Plan.StepActions.Select(EventRegistry.StepSchema).ToArray());

        [HttpGet("plans/{game}/{name}")]
        public async Task<ActionResult<Plan>> GetPlanAsync(string game, string name)
            => await huntPlanDao.LoadAsync(Enum.Parse<GameFlavor>(game), name) is { } plan ? Ok(plan) : NotFound();

        // Saves under the route's game and name, whatever the body says. A step is checked against its schema only;
        // whether its milestone and party can run it is checked when the step starts.
        [HttpPut("plans/{game}/{name}")]
        public async Task<ActionResult> PutPlanAsync(string game, string name, [FromBody] Plan plan)
        {
            GameFlavor flavor = Enum.Parse<GameFlavor>(game);
            plan = plan with { Game = flavor, Name = name };
            var located = phaseInfoService.GetAllPhases([flavor])[flavor].Where(p => p.Location is not null || p.Anchor is not null).Select(p => p.Name).ToHashSet();
            if (EventRegistry.PlanError(plan, gameProfiles.Get(flavor).Capabilities, located, [.. BotService.StaticLocations(gameProfiles.Get(flavor))]) is { } error)
            {
                return BadRequest(error);
            }
            await botService.SavePlanAsync(plan);
            return NoContent();
        }

        // Refused while a hunt uses the plan.
        [HttpDelete("plans/{game}/{name}")]
        public async Task<ActionResult> DeletePlanAsync(string game, string name)
        {
            await botService.DeletePlanAsync(Enum.Parse<GameFlavor>(game), name);
            return NoContent();
        }

        [HttpPost("plans/{game}/{name}/rename")]
        public async Task<ActionResult> RenamePlanAsync(string game, string name, [FromQuery] string? to)
        {
            await botService.RenamePlanAsync(Enum.Parse<GameFlavor>(game), name, to);
            return NoContent();
        }
    }
}
