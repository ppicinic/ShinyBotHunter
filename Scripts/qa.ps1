# The QA entry point. Run it from any cwd:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 list
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 select [-Base main]
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 run <name>[,<name>...] | run -Changed [-Base main]
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\qa.ps1 clean
# A scenario is a spec on its defaults (hgss-headbutt) or a variant in $Scenarios (rs-train-learn:slot1).
# list and select start nothing but git and read no secret. list fails on a spec with no area, a $Scenarios
# entry naming a missing spec, or an area path matching no tracked file; ci-local runs it.
#
# run opens emulators and the backend: use it only when the owner has said so in that session. Before each
# scenario that runs several emulators it waits out a League match. Before each one it refuses while qa-runs/qa-manifest.json exists (a stopped run, not
# cleaned) or while an EmuHawk, Dolphin or ShinyBotHunter runs. clean undoes a stopped run from the manifest, then qa-staged.txt.

param(
    [Parameter(Mandatory = $true, Position = 0)][ValidateSet('list', 'select', 'run', 'clean')][string]$Verb,
    [Parameter(Position = 1)][string[]]$Name,
    [switch]$Changed,
    [string]$Base = 'main'
)

$ErrorActionPreference = 'Stop'

$repoDir = Split-Path $PSScriptRoot -Parent
$qaDir = Join-Path $repoDir 'ShinyBotHunter.Qa\dashboard'
$runsDir = Join-Path $qaDir 'qa-runs'
$manifestPath = Join-Path $runsDir 'qa-manifest.json'
$logPath = Join-Path $runsDir 'qa.log'
$stagedPath = Join-Path $runsDir 'qa-staged.txt'
$watched = @('EmuHawk', 'Dolphin', 'ShinyBotHunter')
# Specs that run several emulators at once: only these wait for a League match to end (the owner, 2026-12-16).
$SeveralEmulators = @('hgss-starter-*', 'dppt-starter-queue', 'rs-jirachi-*')

# Variants, and notes on a spec's defaults (a key without ':').
$Scenarios = [ordered]@{
    'hgss-route33-train'                         = @{ note = 'Discord click: Do Not Learn' }
    'hgss-route33-evolve-learn'                  = @{ note = 'Discord click: Do Not Learn' }
    'hgss-nav-heals:slot2-fainted'               = @{ env = @{ QA_HGSS_VARIANT = 'slot2-fainted' } }
    'hgss-nav-heals:pokerus'                     = @{ env = @{ QA_HGSS_VARIANT = 'pokerus' } }
    'hgss-nav-cut'                               = @{ note = 'needs hgss/qa-cut.SaveRAM' }
    'hgss-phone-stones-call'                     = @{ note = 'needs hgss/qa-phone-stones.SaveRAM' }
    'hgss-phone-stones-gina'                     = @{ note = 'needs hgss/qa-phone-stones.SaveRAM' }
    'hgss-phone-stones-alan'                     = @{ note = 'needs hgss/qa-phone-stones.SaveRAM' }
    'hgss-phone-stones-soulsilver'               = @{ note = 'needs hgss/qa-ss-phone-stones.SaveRAM' }
    'hgss-phone-stones-refused'                  = @{ note = 'needs hgss/qa-cut.SaveRAM' }
    'hgss-fishing'                               = @{ note = 'needs hgss/qa-fishing-old.SaveRAM' }
    'hgss-fishing:ss'                            = @{ env = @{ QA_HGSS_VARIANT = 'ss' }; note = 'needs hgss/qa-fishing-old.SaveRAM' }
    'hgss-fishing-rods'                          = @{ note = 'needs hgss/qa-fishing-rods.SaveRAM; the lead must follow, so every Good and Super Rod cast bites' }
    'hgss-fishing-heal'                          = @{ note = 'needs hgss/qa-fishing-rods.SaveRAM' }
    'hgss-fishing-walk'                          = @{ note = 'needs hgss/qa-fishing-old.SaveRAM' }
    'hgss-fishing-shiny'                         = @{ note = 'needs hgss/qa-fishing-rods.SaveRAM; Discord logged in; the only fishing scenario that sends a real key (the cheat hotkey, to EmuHawk in the foreground)' }
    'hgss-fishing-refusals'                      = @{ note = 'needs hgss/qa-fishing-old.SaveRAM; two launches, one after the other' }
    'hgss-primo-egg-password'                    = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-primo-egg-hatch'                       = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-primo-egg-shiny'                       = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-primo-anchor-walk'                     = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-wild-speed'                            = @{ note = 'about 55 minutes' }
    'hgss-wild-speed:route33'                    = @{ env = @{ QA_HGSS_SPEED_ROM = 'Pokemon HeartGold'; QA_HGSS_SPEED_PHASE = 'Route 33'; QA_HGSS_SPEED_STEP_DOWN = '2' } }
    'hgss-start-frozen'                          = @{ note = 'needs hgss/qa-route29.SaveRAM' }
    'hgss-wild-trainer'                          = @{ note = 'needs hgss/qa-ss-route30.SaveRAM' }
    'hgss-auto-catch'                            = @{ note = 'needs hgss/qa-auto-catch.SaveRAM; run it before the other auto-catch scenarios: it also proves the species cheat' }
    'hgss-auto-catch:ss'                         = @{ env = @{ QA_HGSS_VARIANT = 'ss' }; note = 'needs hgss/qa-ss-auto-catch.SaveRAM; Discord logged in' }
    'hgss-auto-catch-faint'                      = @{ note = 'needs hgss/qa-auto-catch-faint.SaveRAM; Discord logged in' }
    'hgss-auto-catch-faint:last'                 = @{ env = @{ QA_HGSS_VARIANT = 'last' }; note = 'needs hgss/qa-auto-catch-last.SaveRAM; Discord logged in' }
    'hgss-auto-catch-parks'                      = @{ note = 'needs hgss/qa-route32-catch.SaveRAM and rs/qa-route101.SaveRAM; Discord logged in; HeartGold, then Ruby' }
    'hgss-wild-catch-resume:ss'                  = @{ env = @{ QA_HGSS_VARIANT = 'ss' }; note = 'needs hgss/qa-ss-route30-catch.SaveRAM' }
    'hgss-wild-catch-resume:menu-open'           = @{ env = @{ QA_START_MENU = 'open' } }
    'hgss-rates-repel:spin'                      = @{ env = @{ QA_HGSS_VARIANT = 'spin' } }
    'hgss-rates-clock:4'                         = @{ env = @{ QA_HGSS_VARIANT = '4' } }
    'hgss-rates-clock:10'                        = @{ env = @{ QA_HGSS_VARIANT = '10' } }
    'hgss-plan-ending:runs-on'                   = @{ env = @{ QA_HGSS_VARIANT = 'runs-on' } }
    'hgss-plan-night:start-on-rule'              = @{ env = @{ QA_HGSS_VARIANT = 'start-on-rule' } }
    'hgss-plan-weekday:ss'                       = @{ env = @{ QA_HGSS_VARIANT = 'ss' }; note = 'needs hgss/qa-ss-route30.SaveRAM' }
    'hgss-plan-primo:dawn'                       = @{ env = @{ QA_HGSS_VARIANT = 'dawn' } }
    'hgss-plan-pickup-switch'                    = @{ note = 'needs hgss/qa-pickup-held.SaveRAM; Discord logged in' }
    'hgss-milestone-complete:plan'               = @{ env = @{ QA_HGSS_VARIANT = 'plan' } }
    'rs-wild-run:x'                              = @{ env = @{ QA_RS_RUN_AXIS = 'x' } }
    'rs-wild-catch-resume:menu-open'             = @{ env = @{ QA_START_MENU = 'open' } }
    'rs-wild-missed-count:flee'                  = @{ env = @{ QA_RS_VARIANT = 'flee' } }
    'rs-wild-shiny:found'                        = @{ env = @{ QA_RS_ARM_AT = 'found' } }
    'rs-wild-speed'                              = @{ note = 'about 45 minutes' }
    'rs-train-codec'                             = @{ note = 'no emulator' }
    'rs-train-learn:slot1'                       = @{ env = @{ QA_RS_VARIANT = 'slot1' } }
    'rs-train-learn:slot2'                       = @{ env = @{ QA_RS_VARIANT = 'slot2' } }
    'rs-train-learn:slot4'                       = @{ env = @{ QA_RS_VARIANT = 'slot4' } }
    'rs-train-learn:refuse'                      = @{ env = @{ QA_RS_VARIANT = 'refuse' } }
    'rs-train-learn:ruby-slot1'                  = @{ env = @{ QA_RS_ROM = 'RU-Wild'; QA_RS_VARIANT = 'slot1' } }
    'rs-train-learn:ruby-refuse'                 = @{ env = @{ QA_RS_ROM = 'RU-Wild'; QA_RS_VARIANT = 'refuse' } }
    'rs-train-double-levelup:learn'              = @{ env = @{ QA_RS_VARIANT = 'learn' } }
    'rs-train-evolve:free'                       = @{ env = @{ QA_RS_VARIANT = 'free' } }
    'rs-train-evolve:learn'                      = @{ env = @{ QA_RS_VARIANT = 'learn' } }
    'rs-train-switch:ruby'                       = @{ env = @{ QA_RS_ROM = 'RU-Wild' } }
    'rs-train-switch-levelup:two'                = @{ env = @{ QA_RS_VARIANT = 'two' } }
    'rs-train-switch-learn:refuse'               = @{ env = @{ QA_RS_VARIANT = 'refuse' } }
    'rs-train-two-levelup:learn-free'            = @{ env = @{ QA_RS_VARIANT = 'learn-free' } }
    'rs-train-two-levelup:learn-both'            = @{ env = @{ QA_RS_VARIANT = 'learn-both' } }
    'rs-train-switch-battler-spent:pp'           = @{ env = @{ QA_RS_VARIANT = 'pp' } }
    'rs-train-switch-battler-spent:fainted'      = @{ env = @{ QA_RS_VARIANT = 'fainted' } }
    'rs-train-switch-battler-spent:fainted-run'  = @{ env = @{ QA_RS_VARIANT = 'fainted-run' } }
    'rs-train-switch-battler-spent:fainted-stop' = @{ env = @{ QA_RS_VARIANT = 'fainted-stop' }; note = 'Discord logged in; about 1 in 8 runs again' }
    'rs-train-heal:ruby'                         = @{ env = @{ QA_RS_ROM = 'RU-Wild' } }
    'rs-train-heal:battles-first'                = @{ env = @{ QA_RS_VARIANT = 'battles-first' } }
    'rs-nav-heal-return:house'                   = @{ env = @{ QA_RS_VARIANT = 'house' } }
    'rs-nav-trainer:walk'                        = @{ env = @{ QA_RS_VARIANT = 'walk' } }
    'rs-milestone-anchor:no-route'               = @{ env = @{ QA_RS_VARIANT = 'no-route' } }
    'caught-resync:pt'                           = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-boxes.SaveRAM' }
    'dppt-starter-cycle:dp'                      = @{ env = @{ QA_DPPT_VARIANT = 'dp' } }
    'dppt-starter-newsave:pt'                    = @{ env = @{ QA_DPPT_VARIANT = 'pt' } }
    'dppt-starter-newsave:p'                     = @{ env = @{ QA_DPPT_VARIANT = 'p' } }
    'dppt-starter-shiny:dp'                      = @{ env = @{ QA_DPPT_VARIANT = 'dp' } }
    'dppt-starter-shiny:pt-male'                 = @{ env = @{ QA_DPPT_VARIANT = 'pt-male' } }
    'dppt-starter-shiny:pt-cancel'               = @{ env = @{ QA_DPPT_VARIANT = 'pt-cancel' } }
    'dp-wild-spin'                               = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-spin:p'                             = @{ env = @{ QA_DPPT_VARIANT = 'p' }; note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-spin:pt'                            = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-wild-run'                                = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-run:pt'                             = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-wild-shiny'                              = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in' }
    'dp-wild-shiny:pt'                           = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in' }
    'dp-save-ordinary'                           = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in' }
    'dp-save-ordinary:pt'                        = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in' }
    'dp-save-big'                                = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-save-big:pt'                             = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-walk'                                    = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in' }
    'dp-walk:gate'                               = @{ env = @{ QA_DPPT_VARIANT = 'gate' }; note = 'needs dppt/d-route201.SaveRAM' }
    'dp-walk:pt'                                 = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in' }
    'dp-wild-milestone'                          = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in' }
    'dp-wild-milestone:pt'                       = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in' }
    'dp-wild-rates'                              = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-rates:repel'                        = @{ env = @{ QA_DPPT_VARIANT = 'repel' }; note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-rates:ability'                      = @{ env = @{ QA_DPPT_VARIANT = 'ability' }; note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-rates:p'                            = @{ env = @{ QA_DPPT_VARIANT = 'p' }; note = 'needs dppt/d-route201.SaveRAM' }
    'dp-wild-rates:pt'                           = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-wild-rates:pt-repel'                     = @{ env = @{ QA_DPPT_VARIANT = 'pt-repel' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-train'                                   = @{ note = 'needs dppt/d-oreburgh-gate.SaveRAM' }
    'dp-train:p'                                 = @{ env = @{ QA_DPPT_VARIANT = 'p' }; note = 'needs dppt/d-oreburgh-gate.SaveRAM' }
    'dp-train:pt'                                = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-oreburgh-gate.SaveRAM' }
    'dp-train-switch'                            = @{ note = 'needs dppt/d-oreburgh-gate.SaveRAM' }
    'dp-train-switch:p'                          = @{ env = @{ QA_DPPT_VARIANT = 'p' }; note = 'needs dppt/d-oreburgh-gate.SaveRAM' }
    'dp-train-switch:pt'                         = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-oreburgh-gate.SaveRAM' }
    'dp-train-poison'                            = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-train-poison:pt'                         = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-train-nurse'                             = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-train-nurse:pt'                          = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-train-faint'                             = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in' }
    'dp-train-faint:lost'                        = @{ env = @{ QA_DPPT_VARIANT = 'lost' }; note = 'needs dppt/d-route201.SaveRAM; Discord logged in' }
    'dp-train-faint:pt'                          = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in' }
    'dp-train-trainer'                           = @{ note = 'needs dppt/d-oreburgh-gate.SaveRAM; Discord logged in' }
    'dp-train-trainer:pt'                        = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-oreburgh-gate.SaveRAM; Discord logged in' }
    'dp-train-form'                              = @{ note = 'needs dppt/d-route201.SaveRAM' }
    'dp-train-form:pt'                           = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM' }
    'dp-train-learn'                             = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in; two prompts to answer in Discord' }
    'dp-train-learn:pt'                          = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in; two prompts to answer in Discord' }
    'dp-train-evolve'                            = @{ note = 'needs dppt/d-route201.SaveRAM; Discord logged in; two prompts to answer in Discord' }
    'dp-train-evolve:pt'                         = @{ env = @{ QA_DPPT_VARIANT = 'pt' }; note = 'needs dppt/pt-route201.SaveRAM; Discord logged in; two prompts to answer in Discord' }
}

# Each area: repo paths ('**' crosses folders, '*' does not) and the spec names it selects (-like patterns).
$Areas = [ordered]@{
    'persistence' = @{ paths = 'ShinyBotHunter/Persistence/**', 'ShinyBotHunter/Migrations/**'; specs = 'hgss-route33', 'rs-wild-sapphire', 'rs-wild-missed-count', '*-wild-catch-resume' }
    'bot-control' = @{ paths = 'ShinyBotHunter/BotControl/**', 'ShinyBotHunter/Controllers/**', 'ShinyBotHunter/Games/Bot.cs', 'ShinyBotHunter/Games/BotFactory.cs', 'ShinyBotHunter/Games/GameProfile*.cs', 'ShinyBotHunter/Emulators/*.cs', 'ApiHawk/**'; specs = 'hgss-route33', 'rs-wild-sapphire', '*-refusals', 'hgss-start-frozen' }
    'hgss-wild'   = @{ paths = 'ShinyBotHunter/BotEvents/WildEncounter/**', 'ShinyBotHunter/BotEvents/Target/**', 'ShinyBotHunter/Games/Gen4*.cs', 'ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs', 'ShinyBotHunter/Games/Hgss/HgssFieldSystemStateReader.cs', 'ShinyBotHunter/Games/Hgss/HgssProfile.cs', 'ShinyBotHunter/Games/Hgss/HgssSession.cs', 'ShinyBotHunter/Macro/Configs/HGSS/**'; specs = 'hgss-route33', 'hgss-wild-*' }
    'auto-catch'  = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssAutoCatch.cs', 'ShinyBotHunter/Games/Hgss/HgssCatchTurn.cs', 'ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs', 'ShinyBotHunter/Pokedex/CatchValue.cs', 'ShinyBotHunter/Pokedex/MoveEffects.cs', 'ShinyBotHunter/Pokedex/SmogonDamageService.cs'; specs = 'hgss-auto-catch*', 'hgss-wild-catch-resume' }
    'hgss-train'  = @{ paths = 'ShinyBotHunter/Games/Hgss/LevelUpFlow.cs'; specs = 'hgss-route33-*' }
    'hgss-nav'    = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssNavigatorEvent.cs', 'ShinyBotHunter/Games/Hgss/HgssFieldScript.cs', 'ShinyBotHunter/Games/Hgss/HgssFieldMove.cs', 'ShinyBotHunter/Games/Hgss/HgssPoisonWatch.cs', 'ShinyBotHunter/Games/Hgss/HgssPokemonCenter.cs', 'ShinyBotHunter/Games/Hgss/HgssSegmentWalk.cs', 'ShinyBotHunter/Games/Hgss/HgssOverworldReader.cs', 'ShinyBotHunter/Pathfinding/**', 'ShinyBotHunter/Data/HGSS/**'; specs = 'hgss-nav-*' }
    'phone-stones' = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssPhone*.cs', 'ShinyBotHunter/Games/Hgss/HgssSession.cs'; specs = 'hgss-phone-stones-*' }
    'rs-wild'     = @{ paths = 'ShinyBotHunter/BotEvents/WildEncounter/**', 'ShinyBotHunter/BotEvents/Target/**', 'ShinyBotHunter/Games/Rs/RsBattleEvent.cs', 'ShinyBotHunter/Games/Rs/RsStateReader.cs', 'ShinyBotHunter/Games/Rs/RsProfile.cs', 'ShinyBotHunter/Games/Rs/RsSession.cs', 'ShinyBotHunter/Games/Rs/RsStartMenuService.cs', 'ShinyBotHunter/Games/Rs/Gen3PokemonParser.cs', 'ShinyBotHunter/Macro/Configs/RS/**'; specs = 'rs-wild-*' }
    'rs-train'    = @{ paths = 'ShinyBotHunter/Games/Rs/RsBattleEvent.cs', 'ShinyBotHunter/Games/Rs/Gen3SaveFile.cs'; specs = 'rs-train*' }
    'rs-nav'      = @{ paths = 'ShinyBotHunter/Games/Rs/RsNavigatorEvent.cs', 'ShinyBotHunter/Games/Rs/RsOverworldReader.cs', 'ShinyBotHunter/Pathfinding/**', 'ShinyBotHunter/Data/RS/**'; specs = 'rs-nav-*' }
    'starter'     = @{ paths = 'ShinyBotHunter/BotEvents/StarterHunt/**', 'ShinyBotHunter/Games/StarterHunt*.cs', 'ShinyBotHunter/Games/IStarterHuntSteps.cs', 'ShinyBotHunter/Games/Rs/RsStarterHuntSteps.cs', 'ShinyBotHunter/Games/Rs/Gen3SaveFile.cs', 'ShinyBotHunter/Games/Dppt/**', 'ShinyBotHunter/Games/Hgss/*Starter*.cs', 'ShinyBotHunter/Configs/Events/*StarterHunt.json', 'ShinyBotHunter/Macro/Configs/DP/**', 'ShinyBotHunter/Macro/Configs/Pt/**', 'ShinyBotHunter/Data/DP/**', 'ShinyBotHunter/Data/Pt/**', 'ShinyBotHunter/Phases/DP/**', 'ShinyBotHunter/Phases/Pt/**'; specs = 'dppt-starter-*', 'rs-starter', 'hgss-starter-*' }
    'dppt-wild'   = @{ paths = 'ShinyBotHunter/BotEvents/WildEncounter/**', 'ShinyBotHunter/BotEvents/Target/**', 'ShinyBotHunter/Games/Gen4*.cs', 'ShinyBotHunter/Games/Dppt/**', 'ShinyBotHunter/Macro/Configs/DP/**', 'ShinyBotHunter/Macro/Configs/Pt/**'; specs = 'dp-wild-*', 'dp-save-*' }
    'dppt-nav'    = @{ paths = 'ShinyBotHunter/Games/Dppt/DpptNavigatorEvent.cs', 'ShinyBotHunter/Games/Dppt/DpptOverworldReader.cs', 'ShinyBotHunter/Pathfinding/**', 'ShinyBotHunter/Data/DP/**', 'ShinyBotHunter/Data/Pt/**', 'ShinyBotHunter/Macro/Configs/DP/**', 'ShinyBotHunter/Macro/Configs/Pt/**'; specs = 'dp-walk', 'dp-wild-milestone' }
    'dppt-train'  = @{ paths = 'ShinyBotHunter/Games/Dppt/DpptBattleEvent.cs', 'ShinyBotHunter/Games/Dppt/DpptBattleReader.cs', 'ShinyBotHunter/Games/Dppt/DpptLevelUp.cs', 'ShinyBotHunter/Games/Dppt/DpptFieldScript.cs', 'ShinyBotHunter/Games/Dppt/DpptNavigatorEvent.cs', 'ShinyBotHunter/Games/Dppt/DpptStateReader.cs', 'ShinyBotHunter/BotEvents/WildEncounter/RunEncounterEvent.cs', 'ShinyBotHunter/BotEvents/WildEncounter/OrchestratorEvent.cs', 'ShinyBotHunter/Macro/Configs/DP/**', 'ShinyBotHunter/Macro/Configs/Pt/**'; specs = 'dp-train*' }
    'egg'         = @{ paths = 'ShinyBotHunter/Games/Hgss/*Egg*.cs', 'ShinyBotHunter/Games/Hgss/HgssEasyChatInput.cs', 'ShinyBotHunter/Games/Hgss/PrimoPassword.cs', 'ShinyBotHunter/Configs/Events/*Egg.json'; specs = 'hgss-primo-*', 'hgss-togepi-*' }
    'static'      = @{ paths = 'ShinyBotHunter/Games/Hgss/*Static*.cs', 'ShinyBotHunter/Configs/Events/StaticEncounter.json', 'ShinyBotHunter/Data/HGSS/static-encounters.json'; specs = 'hgss-static-*' }
    'headbutt'    = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssHeadbuttEncounterEvent.cs', 'ShinyBotHunter/Milestones/HeadbuttTrees.cs'; specs = 'hgss-headbutt*' }
    'fishing'     = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssFishingEncounterEvent.cs', 'ShinyBotHunter/BotEvents/WildEncounter/WildStart.cs'; specs = 'hgss-fishing*' }
    'pickup'      = @{ paths = 'ShinyBotHunter/Games/*/*Pickup*.cs', 'ShinyBotHunter/Configs/Events/Pickup.json', 'ShinyBotHunter/Dashboard/PickupTally.cs'; specs = 'hgss-pickup*', 'rs-pickup*', 'hgss-plan-pickup-switch' }
    'jirachi'     = @{ paths = 'ShinyBotHunter/Games/Rs/WishmakerJirachi*.cs', 'ShinyBotHunter/Configs/Events/WishmakerJirachi.json', 'ShinyBotHunter/Emulators/Dolphin/**'; specs = 'rs-jirachi-*' }
    'plan'        = @{ paths = 'ShinyBotHunter/BotEvents/Plans/**', 'ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs'; specs = 'hgss-plan-*' }
    'milestones'  = @{ paths = 'ShinyBotHunter/Milestones/**', 'ShinyBotHunter/Generators/Milestones/**', 'ShinyBotHunter/Games/*/*Rates.cs', 'ShinyBotHunter/Games/Gen4Rates.cs'; specs = '*-milestone-*', '*-rates-*', 'dp-wild-milestone', 'dp-wild-rates' }
    'resync'      = @{ paths = 'ShinyBotHunter/Milestones/CaughtResync.cs', 'ShinyBotHunter/Persistence/MongoDb/MongoCaughtPokemonDao.cs', 'ShinyBotHunter/Games/PokemonStateReader.cs', 'PokemonDashboard/src/renderer/src/components/admin/ResyncTab.tsx'; specs = 'caught-resync' }
    'dashboard'   = @{ paths = 'PokemonDashboard/src/**', 'ShinyBotHunter/Dashboard/**'; specs = 'dashboard-*' }
}

function Test-Glob([string]$path, [string]$glob) {
    $path -match ('^' + ([regex]::Escape($glob) -replace '\\\*\\\*', '.*' -replace '\\\*', '[^/]*') + '$')
}

function Get-Specs {
    Get-ChildItem -Path $qaDir -Filter '*.spec.ts' -File | ForEach-Object { $_.Name -replace '\.spec\.ts$', '' } | Sort-Object
}

function Get-SpecAreas([string]$spec) {
    @($Areas.Keys | Where-Object { $a = $Areas[$_]; @($a.specs | Where-Object { $spec -like $_ }).Count -gt 0 })
}

# Every spec on its defaults, then each variant after its spec, as objects with name, spec, env and note.
function Get-ScenarioList {
    foreach ($spec in Get-Specs) {
        $own = $Scenarios[$spec]
        [pscustomobject]@{ name = $spec; spec = $spec; env = @{}; note = $(if ($own) { $own.note }) }
        foreach ($key in $Scenarios.Keys) {
            if ($key -like "${spec}:*") {
                [pscustomobject]@{ name = $key; spec = $spec; env = $Scenarios[$key].env; note = $Scenarios[$key].note }
            }
        }
    }
}

function Invoke-List {
    $specs = @(Get-Specs)
    $problems = @()
    foreach ($spec in $specs) {
        if ((Get-SpecAreas $spec).Count -eq 0) { $problems += "$spec.spec.ts has no area: add its name to a spec pattern in `$Areas." }
    }
    foreach ($key in $Scenarios.Keys) {
        if ($specs -notcontains ($key -split ':')[0]) { $problems += "`$Scenarios names $key, but there is no $(($key -split ':')[0]).spec.ts." }
    }
    $tracked = @(git -C $repoDir ls-files)
    if ($LASTEXITCODE -ne 0) { throw 'qa: git ls-files failed' }
    foreach ($area in $Areas.Keys) {
        foreach ($glob in $Areas[$area].paths) {
            if (-not ($tracked | Where-Object { Test-Glob $_ $glob } | Select-Object -First 1)) { $problems += "area $area's path $glob matches no tracked file: correct it to today's tree." }
        }
    }
    foreach ($s in Get-ScenarioList) {
        $line = '{0,-46} {1}' -f $s.name, ((Get-SpecAreas $s.spec) -join ', ')
        if ($s.note) { $line += "  ($($s.note))" }
        Write-Output $line
    }
    foreach ($p in $problems) { Write-Host "qa list: $p" -ForegroundColor Red }
    if ($problems.Count -gt 0) { exit 1 }
}

function Get-Selected {
    $files = @(git -C $repoDir diff --name-only "$Base...HEAD")
    if ($LASTEXITCODE -ne 0) { throw "qa: git diff against $Base failed" }
    $files += @(git -C $repoDir diff --name-only HEAD)
    $files += @(git -C $repoDir ls-files --others --exclude-standard)
    $hit = @($Areas.Keys | Where-Object { $globs = $Areas[$_].paths; @($files | Where-Object { $f = $_; @($globs | Where-Object { Test-Glob $f $_ }).Count -gt 0 }).Count -gt 0 })
    Get-ScenarioList | Where-Object { $spec = $_.spec; @($hit | Where-Object { @($Areas[$_].specs | Where-Object { $spec -like $_ }).Count -gt 0 }).Count -gt 0 }
}

function Get-Watched {
    @(Get-Process -Name $watched -ErrorAction SilentlyContinue)
}

# ROMBaseDirectory and BizHawkBaseDirectory as milestones.ts config() reads them: the user secrets, then appsettings.json.
# The secrets stay in this function and are never printed.
function Get-MachinePaths {
    $secrets = @(dotnet user-secrets list --project (Join-Path $repoDir 'ShinyBotHunter'))
    $appsettings = Get-Content (Join-Path $repoDir 'ShinyBotHunter\appsettings.json') -Raw
    $value = {
        param($key)
        $line = $secrets | Where-Object { $_.StartsWith("ApplicationSettings:$key = ") } | Select-Object -First 1
        if ($line) { return $line.Substring("ApplicationSettings:$key = ".Length).Trim() }
        if ($appsettings -match ('"' + $key + '"\s*:\s*"([^"]+)"')) { return $Matches[1] }
        throw "qa: no $key in the backend user secrets or appsettings.json"
    }
    $romDir = & $value 'ROMBaseDirectory'
    $bizHawkDir = & $value 'BizHawkBaseDirectory'
    $saveRamDirs = @(Get-ChildItem -Path $bizHawkDir -Directory | ForEach-Object { Join-Path $_.FullName 'SaveRAM' } | Where-Object { Test-Path $_ })
    @{ romDir = $romDir; saveRamDirs = $saveRamDirs }
}

function Get-FileList([string[]]$dirs) {
    @(foreach ($dir in $dirs) { Get-ChildItem -LiteralPath $dir -File | ForEach-Object { [pscustomobject]@{ path = $_.FullName; length = $_.Length } } })
}

function Get-RunFolders {
    @(Get-ChildItem -Path $runsDir -Directory | Where-Object { $_.Name -ne 'playwright-output' } | ForEach-Object { $_.Name })
}

function Save-Manifest($manifest) {
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -Path $manifestPath -Encoding UTF8
}

# The QA games live in the ROM folder's qa subfolder, which the backend does not scan, and stay out of its lists between
# sets. Each path is written to qa-staged.txt before its copy starts; a file already in the ROM folder is left alone.
function Add-QaRoms([string]$romDir) {
    foreach ($rom in @(Get-ChildItem -Path (Join-Path $romDir 'qa') -File -ErrorAction SilentlyContinue)) {
        $copy = Join-Path $romDir $rom.Name
        if (Test-Path -LiteralPath $copy) { continue }
        Add-Content -Path $stagedPath -Value $copy -Encoding UTF8
        Copy-Item -LiteralPath $rom.FullName -Destination $copy
    }
}

# True when nothing is left. A line names a QA ROM copy, a file the run created, a file it replaced (moved to an aside), or
# a store entry to remove by hand. A file goes only while it has the bytes it was staged with.
function Remove-Staged {
    if (-not (Test-Path $stagedPath)) { return $true }
    $kept = @(foreach ($line in @(Get-Content $stagedPath -Encoding UTF8)) {
            $f = $line -split "`t"
            if ($f[0] -eq 'file') {
                if (Test-Path -LiteralPath $f[1]) {
                    if ((Get-FileHash -LiteralPath $f[1]).Hash -eq $f[2]) { Remove-Item -LiteralPath $f[1]; Write-Host "qa: deleted $($f[1])" }
                    else { Write-Host "qa: left alone, not the file the run staged any more: $($f[1])" -ForegroundColor Red; $line }
                }
            }
            elseif ($f[0] -eq 'replaced') {
                if (Test-Path -LiteralPath $f[3]) {
                    $asideSame = (Get-FileHash -LiteralPath $f[3]).Hash -eq $f[4]
                    $pathSame = -not (Test-Path -LiteralPath $f[1]) -or (Get-FileHash -LiteralPath $f[1]).Hash -eq $f[2]
                    if ($asideSame -and $pathSame) {
                        if (Test-Path -LiteralPath $f[1]) { Remove-Item -LiteralPath $f[1] }
                        Move-Item -LiteralPath $f[3] -Destination $f[1]
                        Write-Host "qa: put back $($f[1]) from $($f[3])"
                    }
                    else { Write-Host "qa: left alone, not the files the run staged any more: $($f[1]) and its backup $($f[3])" -ForegroundColor Red; $line }
                }
            }
            elseif ($f[0] -eq 'named') { Write-Host "qa: left, remove by hand: $($f[1]) $($f[2])" -ForegroundColor Red; $line }
            elseif (Test-Path -LiteralPath $line) {
                $source = Join-Path (Join-Path (Split-Path $line -Parent) 'qa') (Split-Path $line -Leaf)
                if ((Test-Path -LiteralPath $source) -and (Get-FileHash -LiteralPath $line).Hash -eq (Get-FileHash -LiteralPath $source).Hash) { Remove-Item -LiteralPath $line }
                else { Write-Host "qa: left alone, not the same file as in qa any more: $line" -ForegroundColor Red; $line }
            }
        })
    if ($kept.Count -eq 0) { Remove-Item $stagedPath } else { Set-Content -Path $stagedPath -Value $kept -Encoding UTF8 }
    return $kept.Count -eq 0
}

function Invoke-Run {
    $all = @(Get-ScenarioList)
    if ($Changed) {
        $set = @(Get-Selected)
        if ($set.Count -eq 0) { Write-Output 'qa run: the changes select no scenario.'; return }
    }
    else {
        $names = @($Name | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
        if ($names.Count -eq 0) { throw 'qa run: name a scenario (qa.ps1 list), or pass -Changed.' }
        $set = foreach ($n in $names) {
            $s = $all | Where-Object { $_.name -eq $n }
            if (-not $s) { throw "qa run: no scenario $n (qa.ps1 list)." }
            $s
        }
    }
    New-Item -ItemType Directory -Path $runsDir -Force | Out-Null

    try { Invoke-Set $set }
    finally { if (-not (Test-Path $manifestPath)) { $null = Remove-Staged } }
}

function Invoke-Set($set) {
    $paths = $null
    foreach ($s in $set) {
        $waiting = $false
        while (@($SeveralEmulators | Where-Object { $s.spec -like $_ }).Count -gt 0 -and (Get-Process -Name 'League of Legends' -ErrorAction SilentlyContinue)) {
            if (-not $waiting) { Write-Host "qa run: $($s.name) runs several emulators and a League match is on; checking again every 60 s."; $waiting = $true }
            Start-Sleep -Seconds 60
        }
        if (Test-Path $manifestPath) { Write-Host "qa run: $manifestPath exists: a stopped run was not cleaned. Run qa.ps1 clean first." -ForegroundColor Red; exit 1 }
        $running = Get-Watched
        if ($running.Count -gt 0) { Write-Host "qa run: close these first: $(($running | ForEach-Object { "$($_.Name) $($_.Id)" }) -join ', ')" -ForegroundColor Red; exit 1 }
        if (-not $paths) { $paths = Get-MachinePaths; Add-QaRoms $paths.romDir }

        $manifest = [ordered]@{
            scenario = $s.name; env = $s.env; started = (Get-Date).ToString('o')
            romDir = $paths.romDir; saveRamDirs = $paths.saveRamDirs
            romFiles = Get-FileList @($paths.romDir); saveFiles = Get-FileList $paths.saveRamDirs; runFolders = Get-RunFolders
            pid = $null; pidStarted = $null
        }
        Save-Manifest $manifest
        Write-Host "qa run: $($s.name)" -ForegroundColor Cyan
        $clock = [Diagnostics.Stopwatch]::StartNew()
        try {
            foreach ($k in $s.env.Keys) { Set-Item -Path "Env:$k" -Value $s.env[$k] }
            $p = Start-Process -FilePath 'npx.cmd' -ArgumentList 'playwright', 'test', "$($s.spec).spec.ts" -WorkingDirectory $qaDir -NoNewWindow -PassThru
            $null = $p.Handle  # keeps the exit code readable after the wait in Windows PowerShell
            $manifest.pid = $p.Id
            $manifest.pidStarted = $p.StartTime.Ticks
            Save-Manifest $manifest
            $p.WaitForExit()
            $code = $p.ExitCode
        }
        finally {
            foreach ($k in $s.env.Keys) { Remove-Item -Path "Env:$k" -ErrorAction SilentlyContinue }
        }

        $before = @($manifest.romFiles | ForEach-Object { $_.path })
        $leftovers = @(Get-Watched | ForEach-Object { "$($_.Name) $($_.Id)" })
        $leftovers += @(Get-FileList @($paths.romDir) | Where-Object { $before -notcontains $_.path } | ForEach-Object { $_.path })
        $newRuns = @(Get-RunFolders | Where-Object { $manifest.runFolders -notcontains $_ })
        $line = '{0:yyyy-MM-dd HH:mm:ss} {1} exit {2} {3:N1} min run {4} leftovers {5}' -f (Get-Date), $s.name, $code, $clock.Elapsed.TotalMinutes, ($newRuns -join ','), ($leftovers -join ', ')
        Add-Content -Path $logPath -Value $line
        Write-Host $line
        if ($leftovers.Count -gt 0) { Write-Host 'qa run: stopped the set on the leftovers above; the manifest stays for qa.ps1 clean.' -ForegroundColor Red; exit 1 }
        Remove-Item $manifestPath
    }
}

function Invoke-Clean {
    if (-not (Test-Path $manifestPath)) {
        if (-not (Remove-Staged)) { exit 1 }
        Write-Output 'qa clean: no manifest, nothing more to clean.'
        return
    }
    $m = Get-Content $manifestPath -Raw | ConvertFrom-Json
    $left = $false

    if ($m.pid) {
        $p = Get-Process -Id $m.pid -ErrorAction SilentlyContinue
        if ($p -and $p.StartTime.Ticks -eq $m.pidStarted) { taskkill /T /F /PID $m.pid }
        elseif ($p) { Write-Output "qa clean: id $($m.pid) is now $($p.Name), not the run's; left running."; $left = $true }
    }
    foreach ($p in Get-Watched) { Write-Output "qa clean: still running, left alone: $($p.Name) $($p.Id)"; $left = $true }

    $romBefore = @($m.romFiles)
    $saveBefore = @($m.saveFiles | ForEach-Object { $_.path })
    $newRoms = @(Get-FileList @($m.romDir) | Where-Object { @($romBefore | ForEach-Object { $_.path }) -notcontains $_.path })
    $newSaves = @(Get-FileList @($m.saveRamDirs) | Where-Object { $saveBefore -notcontains $_.path })
    $newRuns = @(Get-RunFolders | Where-Object { @($m.runFolders) -notcontains $_ } | Sort-Object)
    $runFolder = if ($newRuns.Count -gt 0) { Join-Path $runsDir $newRuns[-1] } else { Join-Path $runsDir ((Get-Date).ToString('yyyyMMdd-HHmmss') + '-clean') }
    $handled = @()

    # A new ROM-folder file is deleted only when it is byte for byte a file that was there before the run: a copy.
    foreach ($f in $newRoms) {
        $sameLength = @($romBefore | Where-Object { $_.length -eq $f.length })
        if ($sameLength.Count -eq 0) { continue }
        $hash = (Get-FileHash -LiteralPath $f.path -Algorithm SHA256).Hash
        $original = $sameLength | Where-Object { (Get-FileHash -LiteralPath $_.path -Algorithm SHA256).Hash -eq $hash } | Select-Object -First 1
        if (-not $original) { continue }
        Write-Output "qa clean: deleting $($f.path), a copy of $($original.path)"
        Remove-Item -LiteralPath $f.path
        $handled += $f.path
        $handle = [IO.Path]::GetFileNameWithoutExtension($f.path)
        foreach ($save in @($newSaves | Where-Object { $n = Split-Path $_.path -Leaf; $n -eq "$handle.SaveRAM" -or $n -eq "$handle.SaveRAM.bak" })) {
            New-Item -ItemType Directory -Path $runFolder -Force | Out-Null
            Write-Output "qa clean: moving $($save.path) to $runFolder"
            Move-Item -LiteralPath $save.path -Destination $runFolder
            $handled += $save.path
        }
    }
    foreach ($f in @($newRoms + $newSaves | Where-Object { $handled -notcontains $_.path })) { Write-Output "qa clean: new since the run started, left alone: $($f.path)"; $left = $true }

    if ($left) { Write-Output "qa clean: the manifest stays: decide on the lines above, then run qa.ps1 clean again."; exit 1 }
    Remove-Item $manifestPath
    if (-not (Remove-Staged)) { exit 1 }
    Write-Output 'qa clean: done.'
}

switch ($Verb) {
    'list' { Invoke-List }
    'select' { Get-Selected | ForEach-Object { Write-Output $_.name } }
    'run' { Invoke-Run }
    'clean' { Invoke-Clean }
}
