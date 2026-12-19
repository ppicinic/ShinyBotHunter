# The single definition of "CI passes". Run it from any cwd before asking for a merge:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\ci-local.ps1
# It restores, builds and tests ShinyBotHunter.Tests, then runs npm ci, the TypeScript typecheck,
# eslint, the vitest tests and the production build in PokemonDashboard, then npm ci, the typecheck
# and eslint in ShinyBotHunter.Qa/dashboard, and Scripts/qa.ps1 list, which checks the QA scenario map. The last step is the warning ratchet: the analyzer and
# ESLint warning counts must equal Scripts/warning-baseline.json. -UpdateBaseline rewrites that file
# instead, and refuses if any count would rise. It refuses to run with UPDATE_BASELINES set. It stops at the first failure, exits 1, and
# ends with one summary line. .github/workflows/build-and-test.yml calls this same script.
#
# -Smoke runs only the smoke run, none of the steps above: Postgres and Mongo in Docker containers on 127.0.0.1,
# the schema from dotnet ef, the backend with --smoke and APPDATA set to an empty folder, so it reads no user
# secrets, then the read endpoints with no emulator, then "end". It removes its containers and folder however it ends.
#
# ApiHawk is excluded deliberately: it targets net48 and builds against BizHawk assemblies that
# live in a private fork and are not committed, so it cannot build on a clean machine.
# Scripts/deploy-apihawk.ps1 is the manual path for it.

param([switch]$UpdateBaseline, [switch]$Smoke)

$ErrorActionPreference = "Stop"

if ($env:UPDATE_BASELINES) {
    Write-Host "ci-local: UPDATE_BASELINES is set, so the baseline tests would rewrite removed lines and lowered counts instead of checking them. Unset it and run again." -ForegroundColor Red
    exit 1
}

$repoDir = Split-Path $PSScriptRoot -Parent
$testsProject = Join-Path $repoDir "ShinyBotHunter.Tests\ShinyBotHunter.Tests.csproj"
$dashboardDir = Join-Path $repoDir "PokemonDashboard"
$qaDashboardDir = Join-Path $repoDir "ShinyBotHunter.Qa\dashboard"
$baselinePath = Join-Path $PSScriptRoot "warning-baseline.json"
$runDir = Join-Path $env:TEMP ("ci-local-" + [guid]::NewGuid().ToString("N"))
$buildLog = Join-Path $runDir "build-warnings.log"
$r3Message = "Catching everything hides the bug. Catch the type you can handle, or log the exception object (not ex.Message) and rethrow."

$totalSteps = 13
$stepsDone = 0
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

# Warning count per baseline key and the first message per "<project> <rule>", filled by the lint
# steps and the ratchet step.
$counts = @{ "backend CA1031" = 0; "backend IDE0005" = 0; "backend IDE0130" = 0; "backend R6" = 0 }
$messages = @{}

function Format-Elapsed {
    $stopwatch.Elapsed.ToString("mm\:ss")
}

# PowerShell 5.1 does not stop on a native command's non-zero exit even with
# ErrorActionPreference = Stop, so every step checks $LASTEXITCODE itself here.
function Invoke-Step([string]$name, [scriptblock]$command) {
    Write-Host ""
    Write-Host "=== ci-local: $name ===" -ForegroundColor Cyan
    & $command
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "ci-local: FAIL at $name ($script:stepsDone/$totalSteps, $(Format-Elapsed))" -ForegroundColor Red
        Remove-Item $runDir -Recurse -Force
        exit 1
    }
    $script:stepsDone++
}

function Get-RuleKey([string]$key) {
    ($key -split ' ')[0..1] -join ' '
}

function Add-Warning([string]$key, [string]$message) {
    $counts[$key] = [int]$counts[$key] + 1
    $rule = Get-RuleKey $key
    if (-not $messages.ContainsKey($rule)) { $messages[$rule] = $message }
}

function Read-BuildWarnings {
    $seen = @{}
    $repoPrefix = '^' + [regex]::Escape("$repoDir\")
    foreach ($line in Get-Content $buildLog) {
        if ($line -notmatch '^\s*(?:\d+(?::\d+)?>)?(.+?)\((\d+),(\d+)\): warning (\w+): (.*) \[[^\]]*\]$') { continue }
        $file = ($Matches[1] -replace $repoPrefix, '').Replace('\', '/')
        $id = $Matches[4]
        $text = $Matches[5]
        $site = "$file|$($Matches[2])|$($Matches[3])|$id"
        if ($seen[$site]) { continue }
        $seen[$site] = $true
        if ($id -eq "CA1031" -or $id -eq "IDE0005" -or $id -eq "IDE0130") { Add-Warning "backend $id" $text }
        elseif ($id -eq "RS0030") {
            if ($text -notmatch 'banned in this project: (R\d+): (.*?)( \(https://\S+\))?$') { throw "ci-local: RS0030 without a rule ID: $line" }
            $key = if ($Matches[1] -eq "R1" -or $Matches[1] -eq "R2" -or $Matches[1] -eq "R5") { "backend $($Matches[1]) $file" } else { "backend $($Matches[1])" }
            Add-Warning $key $Matches[2]
        }
    }
}

# One ESLint run: errors are printed, warnings are counted, and ESLint's exit code is the step's.
function Invoke-Lint([string]$project) {
    $json = Join-Path $runDir "eslint-$project.json"
    npm run lint -- --format json --output-file $json
    $code = $LASTEXITCODE
    if (Test-Path $json) {
        foreach ($file in (Get-Content $json -Raw | ConvertFrom-Json)) {
            foreach ($m in $file.messages) {
                if ($m.severity -eq 2) { Write-Host "$($file.filePath)($($m.line),$($m.column)): error $($m.ruleId): $($m.message)" -ForegroundColor Red }
                else { Add-Warning "$project $($m.ruleId)" $m.message }
            }
        }
    }
    $global:LASTEXITCODE = $code
}

function Invoke-Ratchet {
    Read-BuildWarnings
    $baseline = Get-Content $baselinePath -Raw | ConvertFrom-Json
    $limits = @{}
    foreach ($p in $baseline.counts.psobject.Properties) { $limits[$p.Name] = [int]$p.Value }

    $keys = [string[]]@(@($counts.Keys) + @($limits.Keys) | Select-Object -Unique)
    [Array]::Sort($keys, [StringComparer]::Ordinal)

    $rows = [ordered]@{}
    foreach ($key in $keys) {
        $rule = Get-RuleKey $key
        if (-not $rows.Contains($rule)) { $rows[$rule] = @(0, 0) }
        $rows[$rule][0] += [int]$counts[$key]
        $rows[$rule][1] += [int]$limits[$key]
    }
    $labels = @{ "backend CA1031" = "(R3)"; "dashboard no-restricted-syntax" = "(R8)"; "qa no-restricted-syntax" = "(R15)" }
    Write-Host ("{0,-64} {1,7} {2,9}" -f "rule", "count", "baseline")
    foreach ($rule in $rows.Keys) {
        Write-Host ("{0,-64} {1,7} {2,9}" -f "$rule $($labels[$rule])".TrimEnd(), $rows[$rule][0], $rows[$rule][1])
    }

    if ($UpdateBaseline) {
        $raised = @($keys | Where-Object { [int]$counts[$_] -gt [int]$limits[$_] })
        foreach ($key in $raised) {
            Write-Host "ci-local: -UpdateBaseline would raise $key from $([int]$limits[$key]) to $($counts[$key]). Baselines only shrink: fix the warning, or edit Scripts/warning-baseline.json by hand in a PR whose plan names the raise." -ForegroundColor Red
        }
        if ($raised.Count -gt 0) {
            $global:LASTEXITCODE = 1
            return
        }
        $written = [string[]]@($counts.Keys)
        [Array]::Sort($written, [StringComparer]::Ordinal)
        $notes = @($baseline.notes | ForEach-Object { '    "' + $_ + '"' }) -join ",`n"
        $lines = @($written | ForEach-Object { '    "' + $_ + '": ' + $counts[$_] }) -join ",`n"
        $text = "{`n  `"notes`": [`n$notes`n  ],`n  `"counts`": {`n$lines`n  }`n}`n"
        [IO.File]::WriteAllText($baselinePath, $text, (New-Object System.Text.UTF8Encoding $false))
        Write-Host "ci-local: wrote Scripts/warning-baseline.json" -ForegroundColor Green
        $global:LASTEXITCODE = 0
        return
    }

    $failed = $false
    foreach ($key in $keys) {
        $now = [int]$counts[$key]
        $limit = [int]$limits[$key]
        if ($now -gt $limit) {
            $rule = Get-RuleKey $key
            $message = if ($rule -eq "backend CA1031") { $r3Message } else { $messages[$rule] }
            Write-Host "ci-local: $key is $now, baseline $limit. $message" -ForegroundColor Red
            $failed = $true
        }
        elseif ($now -lt $limit) {
            Write-Host "ci-local: $key is $now, baseline $limit. Lower the baseline in this PR: run Scripts\ci-local.ps1 -UpdateBaseline and commit Scripts/warning-baseline.json." -ForegroundColor Red
            $failed = $true
        }
    }
    $global:LASTEXITCODE = [int]$failed
}

function Invoke-Docker([string]$what, [string[]]$arguments) {
    $ErrorActionPreference = "Continue"
    $out = (& docker @arguments 2>&1 | ForEach-Object { "$_" }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "$what failed (docker exit $LASTEXITCODE): $out" }
    $out
}

# Runs $probe once a second until it returns $true; anything else it returns is what the timeout names.
function Wait-Until([string]$what, [int]$seconds, [scriptblock]$probe) {
    $deadline = (Get-Date).AddSeconds($seconds)
    while ($true) {
        $seen = & $probe
        if ($seen -eq $true) { return }
        if ((Get-Date) -gt $deadline) { throw "$what not ready after $seconds s; last saw: $seen" }
        Start-Sleep -Seconds 1
    }
}

function Test-Api([string]$path, [string]$expect, [scriptblock]$check) {
    $content = (Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:5000/api/$path").Content
    $json = ConvertFrom-Json $content
    if (-not (& $check $json $content.Trim())) { throw "GET /api/$path answered 200 but not $expect`: $content" }
    Write-Host "GET /api/$path`: $expect"
    $json
}

if ($Smoke) {
    $runId = [guid]::NewGuid().ToString("N").Substring(0, 8)
    $label = "shinybothunter.smoke"
    $pgName = "sbh-smoke-pg-$runId"
    $mongoName = "sbh-smoke-mongo-$runId"
    $backendDir = Join-Path $repoDir "ShinyBotHunter"
    $appData = Join-Path $runDir "appdata"
    $sql = Join-Path $runDir "migrate.sql"
    $oldAppData = $env:APPDATA
    $containers = @()
    $backend = $null
    $failure = $null
    New-Item $runDir -ItemType Directory | Out-Null
    try {
        Write-Host "=== ci-local smoke: docker ===" -ForegroundColor Cyan
        $ErrorActionPreference = "Continue"
        & docker version --format "{{.Server.Version}}" 2>&1 | Out-Null
        $dockerCode = $LASTEXITCODE
        $ErrorActionPreference = "Stop"
        if ($dockerCode -ne 0) { throw "Docker is not running" }
        $left = Invoke-Docker "listing containers left by a killed run" @("ps", "-aq", "--filter", "label=$label")
        if ($left) { Invoke-Docker "removing containers left by a killed run" (@("rm", "-f", "-v") + ($left -split "`n")) | Out-Null }

        $busy = @(Get-NetTCPConnection -State Listen -LocalPort 5000, 5001 -ErrorAction SilentlyContinue)
        if ($busy.Count -gt 0) { throw "port $($busy[0].LocalPort) is taken by pid $($busy[0].OwningProcess): the bot or an orphaned smoke backend" }

        Write-Host "=== ci-local smoke: containers ===" -ForegroundColor Cyan
        $containers += $pgName
        Invoke-Docker "starting Postgres" @("run", "-d", "--name", $pgName, "--label", "$label=$runId", "-e", "POSTGRES_DB=smoke", "-e", "POSTGRES_PASSWORD=smoke", "-p", "127.0.0.1::5432", "timescale/timescaledb:2.30.2-pg17") | Out-Null
        $containers += $mongoName
        Invoke-Docker "starting Mongo" @("run", "-d", "--name", $mongoName, "--label", "$label=$runId", "-p", "127.0.0.1::27017", "mongo:9.0") | Out-Null
        $pgPort = ((Invoke-Docker "reading the Postgres port" @("port", $pgName, "5432/tcp")) -split ":")[-1]
        $mongoPort = ((Invoke-Docker "reading the Mongo port" @("port", $mongoName, "27017/tcp")) -split ":")[-1]
        Wait-Until "Postgres" 120 {
            $ErrorActionPreference = "Continue"
            $out = (& docker exec $pgName pg_isready -h 127.0.0.1 -U postgres -d smoke 2>&1 | ForEach-Object { "$_" }) -join " "
            if ($LASTEXITCODE -eq 0) { $true } else { $out }
        }
        Wait-Until "Mongo" 60 {
            $ErrorActionPreference = "Continue"
            $out = (& docker exec $mongoName mongosh --quiet --eval "db.runCommand({ping:1}).ok" 2>&1 | ForEach-Object { "$_" }) -join " "
            if ($LASTEXITCODE -eq 0 -and $out.Trim() -eq "1") { $true } else { $out }
        }

        Write-Host "=== ci-local smoke: schema ===" -ForegroundColor Cyan
        dotnet build (Join-Path $backendDir "ShinyBotHunter.csproj") -c Release
        if ($LASTEXITCODE -ne 0) { throw "the backend build failed ($LASTEXITCODE), so no backend runs" }
        New-Item $appData -ItemType Directory | Out-Null
        $env:APPDATA = $appData
        dotnet ef migrations script --idempotent --no-build --configuration Release --project (Join-Path $backendDir "ShinyBotHunter.csproj") --output $sql '--' --smoke $pgPort $mongoPort
        if ($LASTEXITCODE -ne 0) { throw "dotnet ef migrations script failed ($LASTEXITCODE); is the dotnet-ef tool installed?" }
        Invoke-Docker "creating the timescaledb extension" @("exec", $pgName, "psql", "-U", "postgres", "-d", "smoke", "-v", "ON_ERROR_STOP=1", "-c", "CREATE EXTENSION IF NOT EXISTS timescaledb") | Out-Null
        Invoke-Docker "copying migrate.sql" @("cp", $sql, "${pgName}:/tmp/migrate.sql") | Out-Null
        Invoke-Docker "running migrate.sql" @("exec", $pgName, "psql", "-U", "postgres", "-d", "smoke", "-v", "ON_ERROR_STOP=1", "-q", "-f", "/tmp/migrate.sql") | Out-Null
        $applied = ('SELECT count(*) FROM "__EFMigrationsHistory";' | & docker exec -i $pgName psql -U postgres -d smoke -At -v ON_ERROR_STOP=1)
        if ($LASTEXITCODE -ne 0) { throw "reading __EFMigrationsHistory failed ($LASTEXITCODE)" }
        $expected = @(Select-String -Path (Join-Path $backendDir "Migrations\*.cs") -Pattern '\[Migration\("').Count
        if ([int]$applied -ne $expected) { throw "__EFMigrationsHistory has $applied rows; Migrations/ has $expected migrations" }
        Write-Host "$applied migrations applied"

        # A start needs a Pokedex, which --parsepokeapi scrapes from the network on an install. Stand-ins are enough here:
        # ids 1 to 493 for the milestone data, and the names the Phases files use, under ids of their own.
        $names = @(Get-ChildItem (Join-Path $backendDir "Phases") -Recurse -File | ForEach-Object { (Get-Content $_.FullName -Raw -Encoding UTF8 | ConvertFrom-Json).Pokemon } |
            ForEach-Object { $_.Name } | Where-Object { $_ } | Sort-Object -Unique)
        $seed = "const doc = (id, name) => ({ _id: id, PokemonName: name, PokeApiName: name, PokeApiSpeciesName: name, Forms: [], LevelUpMoves: [], EvolutionDetails: [], HasFemaleForm: false });" +
            "db.PokemonMetadata.insertMany([...Array(493).keys()].map(i => doc(i + 1, 'Species ' + (i + 1))).concat($(ConvertTo-Json $names -Compress).map((n, i) => doc(1001 + i, n))));" +
            "print(db.PokemonMetadata.countDocuments({}));"
        $seedFile = Join-Path $runDir "seed.js"
        [IO.File]::WriteAllText($seedFile, $seed)
        Invoke-Docker "copying seed.js" @("cp", $seedFile, "${mongoName}:/tmp/seed.js") | Out-Null
        $seeded = Invoke-Docker "seeding the Pokedex stand-ins" @("exec", $mongoName, "mongosh", "--quiet", "smoke", "/tmp/seed.js")
        Write-Host "$seeded Pokedex stand-ins seeded"

        Write-Host "=== ci-local smoke: backend ===" -ForegroundColor Cyan
        $psi = New-Object System.Diagnostics.ProcessStartInfo (Join-Path $backendDir "bin\Release\net10.0\ShinyBotHunter.exe"), "--smoke $pgPort $mongoPort"
        $psi.WorkingDirectory = $backendDir
        $psi.UseShellExecute = $false
        # Kept open: a closed stdin makes Console.ReadLine return null, and the backend's wait for "end" spins forever.
        $psi.RedirectStandardInput = $true
        # Windows PowerShell's stdin writer takes the console input encoding and writes its byte-order mark at once, so "end" would arrive as "\uFEFFend".
        if ([Console]::InputEncoding.GetPreamble().Length -gt 0) {
            $oldInputEncoding = [Console]::InputEncoding
            [Console]::InputEncoding = New-Object System.Text.UTF8Encoding $false
            try { $backend = [System.Diagnostics.Process]::Start($psi) } finally { [Console]::InputEncoding = $oldInputEncoding }
        }
        else { $backend = [System.Diagnostics.Process]::Start($psi) }
        Wait-Until "the backend on port 5000" 180 {
            if ($backend.HasExited) { throw "the backend exited with $($backend.ExitCode) before it listened on 5000" }
            if (Get-NetTCPConnection -State Listen -LocalPort 5000 -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -eq $backend.Id }) { $true }
            else { "no listener on 5000 owned by pid $($backend.Id)" }
        }

        Write-Host "=== ci-local smoke: read endpoints ===" -ForegroundColor Cyan
        Test-Api "getTopLevelActions" "a non-empty array" { param($j, $c) $c.StartsWith("[") -and $j.Count -gt 0 } | Out-Null
        Test-Api "bot/getDashboardState" "an empty object" { param($j, $c) $c -eq "{}" } | Out-Null
        $metadata = Test-Api "metadata" "every flavor and an HGSS phase" { param($j, $c)
            $flavors = @($j.games.PSObject.Properties.Name)
            @("HGSS", "RS", "DP", "Pt" | Where-Object { $flavors -notcontains $_ }).Count -eq 0 -and @($j.games.HGSS.phases).Count -gt 0 }
        Test-Api "getAllGames" "an array" { param($j, $c) $c.StartsWith("[") } | Out-Null
        Test-Api "plans/HGSS" "an empty array" { param($j, $c) $c -eq "[]" } | Out-Null
        Test-Api "plans/steps" "a non-empty array" { param($j, $c) $c.StartsWith("[") -and $j.Count -gt 0 } | Out-Null
        Test-Api "milestones/HGSS/locations" "a non-empty array" { param($j, $c) $c.StartsWith("[") -and $j.Count -gt 0 } | Out-Null
        Test-Api "bot/getPickupItems" "an array" { param($j, $c) $c.StartsWith("[") } | Out-Null
        $phase = @($metadata.games.HGSS.phases)[0].name
        $escaped = [Uri]::EscapeDataString($phase)
        Test-Api "phaseinfo/HGSS/$escaped" "the phase $phase" { param($j, $c) $j.phaseInfo.name -eq $phase } | Out-Null
        Test-Api "phaseinfo/encounterRate/HGSS/$escaped" "0" { param($j, $c) $c -eq "0" } | Out-Null

        Write-Host "=== ci-local smoke: shutdown ===" -ForegroundColor Cyan
        $backend.StandardInput.WriteLine("end")
        if (-not $backend.WaitForExit(30000)) { throw "the backend did not exit within 30 s of 'end'" }
        if ($backend.ExitCode -ne 0) { throw "the backend exited with $($backend.ExitCode) after 'end'" }
    }
    catch {
        $failure = $_.Exception.Message
    }
    finally {
        $env:APPDATA = $oldAppData
        if ($backend -and -not $backend.HasExited) {
            $backend.Kill()
            $backend.WaitForExit()
        }
        if ($containers.Count -gt 0) {
            $ErrorActionPreference = "Continue"
            $removed = (& docker rm -f -v @containers 2>&1 | ForEach-Object { "$_" }) -join " "
            if ($LASTEXITCODE -ne 0) { Write-Host "ci-local: removing $($containers -join ', ') failed: $removed" -ForegroundColor Red }
            $ErrorActionPreference = "Stop"
        }
        Remove-Item $runDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host ""
    if ($failure) {
        Write-Host "ci-local: smoke FAIL: $failure ($(Format-Elapsed))" -ForegroundColor Red
        exit 1
    }
    Write-Host "ci-local: smoke PASS ($(Format-Elapsed))" -ForegroundColor Green
    exit 0
}

New-Item $runDir -ItemType Directory | Out-Null
Invoke-Step "dotnet restore" { dotnet restore $testsProject }
Invoke-Step "dotnet build"   { dotnet build $testsProject --no-restore --no-incremental -c Release "-flp:warningsonly;logfile=$buildLog" }
Invoke-Step "dotnet test"    { dotnet test $testsProject --no-build -c Release }

Push-Location $dashboardDir
try {
    Invoke-Step "npm ci"            { npm ci }
    Invoke-Step "npm run typecheck" { npm run typecheck }
    Invoke-Step "npm run lint"      { Invoke-Lint "dashboard" }
    Invoke-Step "npm run test"      { npm run test }
    Invoke-Step "npm run build"     { npm run build }
}
finally {
    Pop-Location
}

Push-Location $qaDashboardDir
try {
    Invoke-Step "qa npm ci"            { npm ci }
    Invoke-Step "qa npm run typecheck" { npm run typecheck }
    Invoke-Step "qa npm run lint"      { Invoke-Lint "qa" }
}
finally {
    Pop-Location
}

Invoke-Step "qa list" { powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot "qa.ps1") list }
Invoke-Step "warning ratchet" { Invoke-Ratchet }
Remove-Item $runDir -Recurse -Force

Write-Host ""
Write-Host "ci-local: PASS ($stepsDone/$totalSteps steps, $(Format-Elapsed))" -ForegroundColor Green
exit 0
