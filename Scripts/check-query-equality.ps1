# Checks that a rewritten count query returns the same rows as the one at -OldRef, on a restored dump:
#   powershell -NoProfile -ExecutionPolicy Bypass -File Scripts\check-query-equality.ps1 -Dump <path> -Method GetPhaseProgressAsync -OldRef <commit>
# Both queries are read from PostgreSQLEncounterDao.cs (the old one at -OldRef, the new one from the working tree), so it
# compares what ships. The dump is restored into a timescale/timescaledb:2.26.3-pg18 container on 127.0.0.1, production's
# version. The update is two-stage: first to the newest migration at -OldRef, where the old query is timed on today's
# schema, then to the latest, which times the new migrations alone. Every game's rows must be equal; it exits 1 otherwise.
# It never prints the dump's path, and removes its container and folder however it ends.

param(
    [Parameter(Mandatory = $true)][string]$Dump,
    [Parameter(Mandatory = $true)][string]$Method,
    [Parameter(Mandatory = $true)][string]$OldRef
)

$ErrorActionPreference = "Stop"

$repoDir = Split-Path $PSScriptRoot -Parent
$project = Join-Path $repoDir "ShinyBotHunter\ShinyBotHunter.csproj"
$daoPath = "ShinyBotHunter/Persistence/PostgreSQL/PostgreSQLEncounterDao.cs"
$label = "shinybothunter.equality"
$runId = [guid]::NewGuid().ToString("N").Substring(0, 8)
$pgName = "sbh-equality-pg-$runId"
$runDir = Join-Path $env:TEMP ("check-query-equality-" + [guid]::NewGuid().ToString("N"))
$started = $false
$failure = $null
$different = $false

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

function Get-Query([string]$source, [string]$where) {
    $at = $source.IndexOf("$Method(")
    if ($at -lt 0) { throw "$Method( is not in $where" }
    $match = [regex]::new('SqlQuery<\w+>\(\$@"((?:[^"]|"")*)"').Match($source, $at)
    if (-not $match.Success) { throw "no SqlQuery<...>(`$@`"...`") literal after $Method( in $where" }
    $sql = $match.Groups[1].Value.Replace('""', '"').Replace('{(int)game}', ':game')
    if ($sql.Contains('{')) { throw "$Method's query in $where has an interpolation other than {(int)game}" }
    $sql
}

# On stdin: Windows PowerShell drops the double quotes from a native command's arguments.
function Invoke-Sql([string]$sql) {
    $ErrorActionPreference = "Continue"
    $out = ($sql | & docker exec -i $pgName psql -U postgres -d smoke -At -v ON_ERROR_STOP=1 2>&1 | ForEach-Object { "$_" }) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "psql failed (docker exit $LASTEXITCODE): $out" }
    $out
}

# Runs a query file for one game; returns its rows and its time in ms.
function Invoke-Query([string]$file, [int]$game) {
    $out = Invoke-Docker "running $file for game $game" @("exec", $pgName, "psql", "-U", "postgres", "-d", "smoke", "-q", "-At", "-P", "null=<NULL>", "-v", "ON_ERROR_STOP=1", "-v", "game=$game", "-f", "/tmp/$file")
    $rows = New-Object System.Collections.Generic.List[string]
    $ms = $null
    foreach ($line in ($out -split "`n")) {
        if ($line -match '^Time: ([\d.]+) ms') { $ms = [double]$Matches[1] }
        else { $rows.Add($line) }
    }
    if ($null -eq $ms) { throw "running $file for game $game printed no time" }
    $sorted = $rows.ToArray()
    [Array]::Sort($sorted, [StringComparer]::Ordinal)
    @{ Rows = $sorted; Ms = $ms }
}

function Write-QueryFile([string]$name, [string]$sql) {
    $path = Join-Path $runDir $name
    [IO.File]::WriteAllText($path, "\timing on`n$sql;`n", (New-Object System.Text.UTF8Encoding $false))
    Invoke-Docker "copying $name" @("cp", $path, "${pgName}:/tmp/$name") | Out-Null
}

function Update-Database([string[]]$target) {
    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    dotnet ef database update @target --no-build --configuration Release --project $project '--' --smoke $pgPort $mongoPort | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "dotnet ef database update $target failed ($LASTEXITCODE)" }
    $watch.Elapsed.TotalSeconds
}

try {
    $oldSource = (& git -C $repoDir show "${OldRef}:$daoPath") -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "git show ${OldRef}:$daoPath failed" }
    $oldSql = Get-Query $oldSource "$daoPath at $OldRef"
    $newSql = Get-Query (Get-Content (Join-Path $repoDir $daoPath) -Raw -Encoding UTF8) "the working tree's $daoPath"
    $oldMigration = @(& git -C $repoDir ls-tree --name-only $OldRef "ShinyBotHunter/Migrations/" | ForEach-Object { Split-Path $_ -Leaf } |
        Where-Object { $_ -match '^\d{14}_\w+\.cs$' } | Sort-Object) | Select-Object -Last 1
    if (-not $oldMigration) { throw "no migration at $OldRef" }
    $oldMigration = $oldMigration -replace '\.cs$', ''
    if (-not (Test-Path $Dump -PathType Leaf)) { throw "-Dump is not a file" }

    $ErrorActionPreference = "Continue"
    & docker version --format "{{.Server.Version}}" 2>&1 | Out-Null
    $dockerCode = $LASTEXITCODE
    $ErrorActionPreference = "Stop"
    if ($dockerCode -ne 0) { throw "Docker is not running" }
    $left = Invoke-Docker "listing containers left by a killed run" @("ps", "-aq", "--filter", "label=$label")
    if ($left) { Invoke-Docker "removing containers left by a killed run" (@("rm", "-f", "-v") + ($left -split "`n")) | Out-Null }

    $listener = New-Object System.Net.Sockets.TcpListener ([System.Net.IPAddress]::Loopback, 0)
    $listener.Start()
    $mongoPort = $listener.LocalEndpoint.Port
    $listener.Stop()
    if (Get-NetTCPConnection -State Listen -LocalPort $mongoPort -ErrorAction SilentlyContinue) { throw "port $mongoPort is taken" }

    New-Item $runDir -ItemType Directory | Out-Null
    $started = $true
    Invoke-Docker "starting Postgres" @("run", "-d", "--name", $pgName, "--label", "$label=$runId", "-e", "POSTGRES_DB=smoke", "-e", "POSTGRES_PASSWORD=smoke", "-p", "127.0.0.1::5432", "timescale/timescaledb:2.26.3-pg18") | Out-Null
    $pgPort = ((Invoke-Docker "reading the Postgres port" @("port", $pgName, "5432/tcp")) -split ":")[-1]
    Wait-Until "Postgres" 120 {
        $ErrorActionPreference = "Continue"
        $out = (& docker exec $pgName pg_isready -h 127.0.0.1 -U postgres -d smoke 2>&1 | ForEach-Object { "$_" }) -join " "
        if ($LASTEXITCODE -eq 0) { $true } else { $out }
    }

    Write-Host "=== restore ===" -ForegroundColor Cyan
    Invoke-Sql "CREATE EXTENSION IF NOT EXISTS timescaledb" | Out-Null
    Invoke-Sql "SELECT timescaledb_pre_restore()" | Out-Null
    $ErrorActionPreference = "Continue"
    & docker cp $Dump "${pgName}:/tmp/restore.dump" 2>&1 | Out-Null
    $copyCode = $LASTEXITCODE
    $ErrorActionPreference = "Stop"
    if ($copyCode -ne 0) { throw "copying the dump into the container failed (docker exit $copyCode)" }
    Invoke-Docker "pg_restore" @("exec", $pgName, "pg_restore", "-U", "postgres", "--no-owner", "--no-privileges", "-d", "smoke", "/tmp/restore.dump") | Out-Null
    Invoke-Sql "SELECT timescaledb_post_restore()" | Out-Null
    Write-Host "TimescaleDB $(Invoke-Sql "SELECT extversion FROM pg_extension WHERE extname = 'timescaledb'")"

    Write-Host "=== build ===" -ForegroundColor Cyan
    dotnet build $project -c Release -nologo -clp:ErrorsOnly
    if ($LASTEXITCODE -ne 0) { throw "the backend build failed ($LASTEXITCODE)" }
    $info = (dotnet ef dbcontext info --no-build --configuration Release --project $project '--' --smoke $pgPort $mongoPort) -join "`n"
    if ($LASTEXITCODE -ne 0) { throw "dotnet ef dbcontext info failed ($LASTEXITCODE)" }
    $dataSource = "Data source: tcp://127.0.0.1:$pgPort"
    if (-not $info.Contains($dataSource)) { throw "dotnet ef dbcontext info does not name $dataSource`: $info" }
    Write-Host $dataSource

    Write-Host "=== before: $oldMigration ===" -ForegroundColor Cyan
    $oldMigrationSeconds = Update-Database @($oldMigration)
    $games = @((Invoke-Sql 'SELECT DISTINCT "Game" FROM encounters ORDER BY 1') -split "`n" | ForEach-Object { [int]$_ })
    $largest = [int](Invoke-Sql 'SELECT "Game" FROM encounters GROUP BY 1 ORDER BY count(*) DESC LIMIT 1')
    Write-QueryFile "old.sql" $oldSql
    Write-QueryFile "new.sql" $newSql
    Write-QueryFile "old-explain.sql" "EXPLAIN (ANALYZE, BUFFERS) $oldSql"
    Write-QueryFile "new-explain.sql" "EXPLAIN (ANALYZE, BUFFERS) $newSql"
    $results = @{}
    foreach ($game in $games) {
        $results[$game] = @{ OldBefore = @((Invoke-Query "old.sql" $game).Ms, (Invoke-Query "old.sql" $game).Ms) }
    }
    Write-Host "EXPLAIN (ANALYZE, BUFFERS) of the old query, game $largest, before:"
    Invoke-Docker "explaining the old query" @("exec", $pgName, "psql", "-U", "postgres", "-d", "smoke", "-q", "-At", "-v", "ON_ERROR_STOP=1", "-v", "game=$largest", "-f", "/tmp/old-explain.sql") | Write-Host

    Write-Host "=== after: latest ===" -ForegroundColor Cyan
    $newMigrationSeconds = Update-Database @()
    foreach ($game in $games) {
        $old = Invoke-Query "old.sql" $game
        $new1 = Invoke-Query "new.sql" $game
        $new2 = Invoke-Query "new.sql" $game
        $results[$game].Old = $old.Rows
        $results[$game].New = $new1.Rows
        $results[$game].NewMs = @($new1.Ms, $new2.Ms)
    }
    Write-Host "EXPLAIN (ANALYZE, BUFFERS) of the new query, game $largest, after:"
    Invoke-Docker "explaining the new query" @("exec", $pgName, "psql", "-U", "postgres", "-d", "smoke", "-q", "-At", "-v", "ON_ERROR_STOP=1", "-v", "game=$largest", "-f", "/tmp/new-explain.sql") | Write-Host

    Write-Host "=== $Method ===" -ForegroundColor Cyan
    Write-Host ("{0,5} {1,9} {2,9} {3,-9} {4,22} {5,22}" -f "game", "old rows", "new rows", "result", "old ms (1, 2)", "new ms (1, 2)")
    foreach ($game in $games) {
        $r = $results[$game]
        $missingNew = @($r.Old | Where-Object { [Array]::BinarySearch($r.New, $_, [StringComparer]::Ordinal) -lt 0 })
        $missingOld = @($r.New | Where-Object { [Array]::BinarySearch($r.Old, $_, [StringComparer]::Ordinal) -lt 0 })
        $equal = $r.Old.Count -eq $r.New.Count
        for ($i = 0; $equal -and $i -lt $r.Old.Count; $i++) { $equal = [string]::Equals($r.Old[$i], $r.New[$i], [StringComparison]::Ordinal) }
        $verdict = if ($equal) { "equal" } else { "DIFFERENT" }
        Write-Host ("{0,5} {1,9} {2,9} {3,-9} {4,22} {5,22}" -f $game, $r.Old.Count, $r.New.Count, $verdict,
            ("{0:N1}, {1:N1}" -f $r.OldBefore[0], $r.OldBefore[1]), ("{0:N1}, {1:N1}" -f $r.NewMs[0], $r.NewMs[1]))
        if (-not $equal) {
            $different = $true
            $missingNew | Select-Object -First 20 | ForEach-Object { Write-Host "  only old: $_" -ForegroundColor Red }
            $missingOld | Select-Object -First 20 | ForEach-Object { Write-Host "  only new: $_" -ForegroundColor Red }
        }
    }
    Write-Host ("database update to {0}: {1:N1} s; to the latest: {2:N1} s" -f $oldMigration, $oldMigrationSeconds, $newMigrationSeconds)
}
catch {
    $failure = $_.Exception.Message
}
finally {
    if ($started) {
        $ErrorActionPreference = "Continue"
        $removed = (& docker rm -f -v $pgName 2>&1 | ForEach-Object { "$_" }) -join " "
        if ($LASTEXITCODE -ne 0) { Write-Host "check-query-equality: removing $pgName failed: $removed" -ForegroundColor Red }
        $ErrorActionPreference = "Stop"
        Remove-Item $runDir -Recurse -Force -ErrorAction SilentlyContinue
    }
}

Write-Host ""
if ($failure) {
    Write-Host "check-query-equality: FAIL: $failure" -ForegroundColor Red
    exit 1
}
if ($different) {
    Write-Host "check-query-equality: DIFFERENT" -ForegroundColor Red
    exit 1
}
Write-Host "check-query-equality: every game's $Method rows are equal" -ForegroundColor Green
exit 0
