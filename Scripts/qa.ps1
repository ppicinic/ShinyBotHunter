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
# scenario it waits out a League match, and refuses while qa-runs/qa-manifest.json exists (a stopped run, not
# cleaned) or while an EmuHawk, Dolphin or ShinyBotHunter runs. clean undoes a stopped run from the manifest.

param(
    [Parameter(Mandatory = $true, Position = 0)][ValidateSet('list', 'select')][string]$Verb,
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
$watched = @('EmuHawk', 'Dolphin', 'ShinyBotHunter')

# Variants, and notes on a spec's defaults (a key without ':').
$Scenarios = [ordered]@{
    'hgss-route33-train'                         = @{ note = 'Discord click: Do Not Learn' }
    'hgss-route33-evolve-learn'                  = @{ note = 'Discord click: Do Not Learn' }
    'hgss-nav-heals:slot2-fainted'               = @{ env = @{ QA_HGSS_VARIANT = 'slot2-fainted' } }
    'hgss-nav-heals:pokerus'                     = @{ env = @{ QA_HGSS_VARIANT = 'pokerus' } }
    'hgss-primo-egg-password'                    = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-primo-egg-hatch'                       = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-primo-egg-shiny'                       = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-primo-anchor-walk'                     = @{ note = 'needs hgss/qa-primo-outside.SaveRAM' }
    'hgss-wild-speed'                            = @{ note = 'about 55 minutes' }
    'hgss-wild-speed:route33'                    = @{ env = @{ QA_HGSS_SPEED_ROM = 'Pokemon HeartGold'; QA_HGSS_SPEED_PHASE = 'Route 33'; QA_HGSS_SPEED_STEP_DOWN = '2' } }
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
    'dppt-starter-cycle:dp'                      = @{ env = @{ QA_DPPT_VARIANT = 'dp' } }
    'dppt-starter-newsave:pt'                    = @{ env = @{ QA_DPPT_VARIANT = 'pt' } }
    'dppt-starter-newsave:p'                     = @{ env = @{ QA_DPPT_VARIANT = 'p' } }
    'dppt-starter-shiny:dp'                      = @{ env = @{ QA_DPPT_VARIANT = 'dp' } }
    'dppt-starter-shiny:pt-male'                 = @{ env = @{ QA_DPPT_VARIANT = 'pt-male' } }
    'dppt-starter-shiny:pt-cancel'               = @{ env = @{ QA_DPPT_VARIANT = 'pt-cancel' } }
}

# Each area: repo paths ('**' crosses folders, '*' does not) and the spec names it selects (-like patterns).
$Areas = [ordered]@{
    'persistence' = @{ paths = 'ShinyBotHunter/Persistence/**', 'ShinyBotHunter/Migrations/**'; specs = 'hgss-route33', 'rs-wild-sapphire', 'rs-wild-missed-count', '*-wild-catch-resume' }
    'bot-control' = @{ paths = 'ShinyBotHunter/BotControl/**', 'ShinyBotHunter/Controllers/**', 'ShinyBotHunter/Games/Bot.cs', 'ShinyBotHunter/Games/BotFactory.cs', 'ShinyBotHunter/Games/GameProfile*.cs', 'ShinyBotHunter/Emulators/*.cs', 'ApiHawk/**'; specs = 'hgss-route33', 'rs-wild-sapphire', '*-refusals' }
    'hgss-wild'   = @{ paths = 'ShinyBotHunter/BotEvents/WildEncounter/**', 'ShinyBotHunter/BotEvents/Target/**', 'ShinyBotHunter/Games/Gen4*.cs', 'ShinyBotHunter/Games/Hgss/HgssBattleOrchestratorEvent.cs', 'ShinyBotHunter/Games/Hgss/HgssFieldSystemStateReader.cs', 'ShinyBotHunter/Games/Hgss/HgssProfile.cs', 'ShinyBotHunter/Games/Hgss/HgssSession.cs', 'ShinyBotHunter/Macro/Configs/HGSS/**'; specs = 'hgss-route33', 'hgss-wild-*' }
    'hgss-train'  = @{ paths = 'ShinyBotHunter/Games/Hgss/LevelUpFlow.cs'; specs = 'hgss-route33-*' }
    'hgss-nav'    = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssNavigatorEvent.cs', 'ShinyBotHunter/Games/Hgss/HgssOverworldReader.cs', 'ShinyBotHunter/Pathfinding/**', 'ShinyBotHunter/Data/HGSS/**'; specs = 'hgss-nav-*' }
    'rs-wild'     = @{ paths = 'ShinyBotHunter/BotEvents/WildEncounter/**', 'ShinyBotHunter/BotEvents/Target/**', 'ShinyBotHunter/Games/Rs/RsBattleEvent.cs', 'ShinyBotHunter/Games/Rs/RsStateReader.cs', 'ShinyBotHunter/Games/Rs/RsProfile.cs', 'ShinyBotHunter/Games/Rs/RsSession.cs', 'ShinyBotHunter/Games/Rs/RsStartMenuService.cs', 'ShinyBotHunter/Games/Rs/Gen3PokemonParser.cs', 'ShinyBotHunter/Macro/Configs/RS/**'; specs = 'rs-wild-*' }
    'rs-train'    = @{ paths = 'ShinyBotHunter/Games/Rs/RsBattleEvent.cs', 'ShinyBotHunter/Games/Rs/Gen3SaveFile.cs'; specs = 'rs-train*' }
    'rs-nav'      = @{ paths = 'ShinyBotHunter/Games/Rs/RsNavigatorEvent.cs', 'ShinyBotHunter/Games/Rs/RsOverworldReader.cs', 'ShinyBotHunter/Pathfinding/**', 'ShinyBotHunter/Data/RS/**'; specs = 'rs-nav-*' }
    'starter'     = @{ paths = 'ShinyBotHunter/BotEvents/StarterHunt/**', 'ShinyBotHunter/Games/StarterHunt*.cs', 'ShinyBotHunter/Games/IStarterHuntSteps.cs', 'ShinyBotHunter/Games/Rs/RsStarterHuntSteps.cs', 'ShinyBotHunter/Games/Rs/Gen3SaveFile.cs', 'ShinyBotHunter/Games/Dppt/**', 'ShinyBotHunter/Games/Hgss/*Starter*.cs', 'ShinyBotHunter/Configs/Events/*StarterHunt.json', 'ShinyBotHunter/Macro/Configs/DP/**', 'ShinyBotHunter/Macro/Configs/Pt/**', 'ShinyBotHunter/Data/DP/**', 'ShinyBotHunter/Data/Pt/**', 'ShinyBotHunter/Phases/DP/**', 'ShinyBotHunter/Phases/Pt/**'; specs = 'dppt-starter-*', 'rs-starter', 'hgss-starter-*' }
    'egg'         = @{ paths = 'ShinyBotHunter/Games/Hgss/*Egg*.cs', 'ShinyBotHunter/Games/Hgss/HgssEasyChatInput.cs', 'ShinyBotHunter/Games/Hgss/PrimoPassword.cs', 'ShinyBotHunter/Configs/Events/*Egg.json'; specs = 'hgss-primo-*', 'hgss-togepi-*' }
    'static'      = @{ paths = 'ShinyBotHunter/Games/Hgss/*Static*.cs', 'ShinyBotHunter/Configs/Events/StaticEncounter.json', 'ShinyBotHunter/Data/HGSS/static-encounters.json'; specs = 'hgss-static-*' }
    'headbutt'    = @{ paths = 'ShinyBotHunter/Games/Hgss/HgssHeadbuttEncounterEvent.cs', 'ShinyBotHunter/Milestones/HeadbuttTrees.cs'; specs = 'hgss-headbutt*' }
    'pickup'      = @{ paths = 'ShinyBotHunter/Games/*/*Pickup*.cs', 'ShinyBotHunter/Configs/Events/Pickup.json', 'ShinyBotHunter/Dashboard/PickupTally.cs'; specs = 'hgss-pickup*', 'rs-pickup*', 'hgss-plan-pickup-switch' }
    'jirachi'     = @{ paths = 'ShinyBotHunter/Games/Rs/WishmakerJirachi*.cs', 'ShinyBotHunter/Configs/Events/WishmakerJirachi.json', 'ShinyBotHunter/Emulators/Dolphin/**'; specs = 'rs-jirachi-*' }
    'plan'        = @{ paths = 'ShinyBotHunter/BotEvents/Plans/**', 'ShinyBotHunter/Games/Hgss/HgssPlanEvent.cs'; specs = 'hgss-plan-*' }
    'milestones'  = @{ paths = 'ShinyBotHunter/Milestones/**', 'ShinyBotHunter/Generators/Milestones/**', 'ShinyBotHunter/Games/*/*Rates.cs'; specs = '*-milestone-*', '*-rates-*' }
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

switch ($Verb) {
    'list' { Invoke-List }
    'select' { Get-Selected | ForEach-Object { Write-Output $_.name } }
}
