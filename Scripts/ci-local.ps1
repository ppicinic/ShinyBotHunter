# The single definition of "CI passes". Run it from any cwd before asking for a merge:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\ci-local.ps1
# It restores, builds and tests ShinyBotHunter.Tests, then runs npm ci, the TypeScript typecheck,
# eslint, the vitest tests and the production build in PokemonDashboard, then npm ci, the typecheck
# and eslint in ShinyBotHunter.Qa/dashboard, and Scripts/qa.ps1 list, which checks the QA scenario map. The last step is the warning ratchet: the analyzer and
# ESLint warning counts must equal Scripts/warning-baseline.json. -UpdateBaseline rewrites that file
# instead, and refuses if any count would rise. It refuses to run with UPDATE_BASELINES set. It stops at the first failure, exits 1, and
# ends with one summary line. .github/workflows/build-and-test.yml calls this same script.
#
# ApiHawk is excluded deliberately: it targets net48 and builds against BizHawk assemblies that
# live in a private fork and are not committed, so it cannot build on a clean machine.
# Scripts/deploy-apihawk.ps1 is the manual path for it.

param([switch]$UpdateBaseline)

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
