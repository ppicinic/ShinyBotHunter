# Puts a run's emulator recordings, its Admin window video and its counts windows' videos side by side in
# <RunDir>\combined.mp4, on one wall-clock time line, at 900 px high. Run it after the scenario, from any cwd:
#   powershell -ExecutionPolicy Bypass -File compose-run-video.ps1 -RunDir <run folder> [-Card <videos\page@....webm>]
# The Admin's video is the file in a videos* folder with admin.webm's size (shutdown() saves a copy of it); a dashboard
# restart adds admin-2.webm, found the same way, and the launches are joined on one column by time. -Card is the counts
# windows' videos, card.webm by default (milestones.ts cardWindow saves it), else found by looking at a frame of each:
# columns separated by commas, and a column's segments (one window before and after a restart) by "+", joined by time:
#   -Card "card.webm+recent-default-2.webm,recent-hgss-1.webm+recent-hgss-2.webm"
# Times: Playwright closes every window video when the window or the dashboard closes, so a window video starts at its
# file's last write minus its last frame's time. Every <prefix>emulator*.mp4 (one per launch: emulator.mp4,
# emulator-2.mp4, ...) runs from the first to the last frame times its own .log holds (record-window.ps1), and is stretched
# to that span (a no-op at gfxcapture's constant rate; PrintWindow videos in older run folders hold fewer than 15 fps).
# Recordings with the same prefix before "emulator" are one emulator's launches on one row; two prefixes
# (emulator.mp4 and hgss-emulator.mp4, two emulators at once) are two rows stacked in the first column. Before a view
# starts, between two launches and after it ends, its place is black.
param(
    [Parameter(Mandatory)] [string] $RunDir,
    [string[]] $Card = "card.webm"
)
$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture

function Get-LastPts([string] $file) {
    $pts = & ffprobe -v error -select_streams v -show_entries packet=pts_time -of csv=p=0 $file | Where-Object { $_ -ne "" } | Select-Object -Last 1
    [double]::Parse($pts.Trim().TrimEnd(','), $inv)
}

# A window video: [path, start, length] on the wall clock (UTC).
function Get-WindowVideo([string] $file) {
    $length = Get-LastPts $file
    $end = (Get-Item $file).LastWriteTimeUtc
    [pscustomobject]@{ Path = $file; Start = $end.AddSeconds(-$length); Length = $length; Stretch = 1.0 }
}

# The width, kept even, of a video scaled to $height.
function Get-ScaledWidth([string] $file, [double] $height) {
    $size = (& ffprobe -v error -select_streams v -show_entries stream=width,height -of csv=p=0 $file).Trim().Split(',')
    2 * [Math]::Round($height * [double]$size[0] / [double]$size[1] / 2)
}

# Each Admin launch's video, by time.
$videoFiles = @(Get-ChildItem $RunDir -Directory -Filter "videos*" | ForEach-Object { Get-ChildItem $_.FullName -Filter *.webm })
$admins = @(Get-ChildItem $RunDir -Filter "admin*.webm" | ForEach-Object {
    $size = $_.Length
    $adminFile = $videoFiles | Where-Object { $_.Length -eq $size } | Select-Object -First 1
    if (-not $adminFile) { throw "no video in videos*\ has $($_.Name)'s size" }
    Get-WindowVideo $adminFile.FullName
} | Sort-Object Start)
if ($admins.Count -eq 0) { throw "no admin.webm in $RunDir" }
# Under -File a list arrives as one string, so the commas are split here.
$columns = @(foreach ($column in ($Card -join ",").Split(",")) {
    $segments = @(foreach ($name in $column.Split("+")) {
        $cardFile = Join-Path $RunDir $name
        if (-not (Test-Path $cardFile)) { throw "no $name in $RunDir; pass -Card videos\page@<id>.webm" }
        Get-WindowVideo $cardFile
    })
    [pscustomobject]@{ Segments = @($segments | Sort-Object Start) }
})

# Each launch's recording, by its own log's first and last frame times, in order, one row per emulator.
$emus = @(Get-ChildItem $RunDir -Filter "*emulator*.mp4" | ForEach-Object {
    $log = Get-Content "$($_.FullName).log" -Raw
    $times = [regex]::Match($log, "first=(\S+) last=(\S+)")
    if (-not $times.Success) { throw "$($_.FullName).log has no first and last frame times (recorded before they were logged)" }
    $first = [DateTime]::Parse($times.Groups[1].Value, $inv, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
    $last = [DateTime]::Parse($times.Groups[2].Value, $inv, [Globalization.DateTimeStyles]::RoundtripKind).ToUniversalTime()
    $wall = ($last - $first).TotalSeconds
    [pscustomobject]@{ Path = $_.FullName; Start = $first; Length = $wall; Stretch = $wall / (Get-LastPts $_.FullName)
        Prefix = $_.Name.Substring(0, $_.Name.IndexOf("emulator")) }
} | Sort-Object Start)
if ($emus.Count -eq 0) { throw "no emulator*.mp4 in $RunDir" }
$rows = @($emus | Group-Object Prefix | ForEach-Object { [pscustomobject]@{ Segments = @($_.Group | Sort-Object Start) } } |
    Sort-Object { $_.Segments[0].Start })
# A row is scaled to its first recording's shape, so its segments join; rows of other widths are padded to the widest.
$rowHeight = 2 * [Math]::Round(900 / $rows.Count / 2)
$rowWidths = @($rows | ForEach-Object { Get-ScaledWidth $_.Segments[0].Path $rowHeight })
$emuWidth = ($rowWidths | Measure-Object -Maximum).Maximum

$windows = @([pscustomobject]@{ Segments = $admins }) + $columns
$views = @($emus) + @($windows | ForEach-Object { $_.Segments })
$t0 = ($views | ForEach-Object { $_.Start } | Sort-Object | Select-Object -First 1)
$t1 = ($views | ForEach-Object { $_.Start.AddSeconds($_.Length) } | Sort-Object | Select-Object -Last 1)
$total = ($t1 - $t0).TotalSeconds
$inputs = @()
$chains = @()

# One view's segments in order on the time line, joined into [$label]: black before the first, between two and after the last.
function Add-Line([object[]] $segments, [string] $scale, [string] $label) {
    $at = $t0
    $names = ""
    for ($s = 0; $s -lt $segments.Count; $s++) {
        $v = $segments[$s]
        $i = $script:inputs.Count / 2
        $gap = [Math]::Max(0, ($v.Start - $at).TotalSeconds)
        $at = $v.Start.AddSeconds($v.Length)
        # The black after the last segment is padded onto it: concat drops a pad placed after it.
        $after = if ($s -eq $segments.Count - 1) { [Math]::Max(0, ($t1 - $at).TotalSeconds) } else { 0 }
        $script:inputs += @("-i", $v.Path)
        $script:chains += "[${i}:v]setpts=(PTS-STARTPTS)*$($v.Stretch.ToString($inv)),fps=15,$scale,setsar=1," +
            "tpad=start_duration=$($gap.ToString('0.###', $inv)):stop_duration=$($after.ToString('0.###', $inv)):color=black[e$i]"
        $names += "[e$i]"
        "{0}: starts {1:o}, {2:0.0} s, stretched x{3:0.000}" -f (Split-Path $v.Path -Leaf), $v.Start, $v.Length, $v.Stretch
    }
    $script:chains += "${names}concat=n=$($segments.Count):v=1:a=0[$label]"
}

for ($r = 0; $r -lt $rows.Count; $r++) {
    if ($rows.Count -eq 1) { Add-Line $rows[$r].Segments "scale=$($rowWidths[$r]):$rowHeight" "v0" }
    else { Add-Line $rows[$r].Segments "scale=$($rowWidths[$r]):${rowHeight},pad=${emuWidth}:${rowHeight}:(ow-iw)/2:0" "r$r" }
}
if ($rows.Count -gt 1) { $chains += ((0..($rows.Count - 1) | ForEach-Object { "[r$_]" }) -join "") + "vstack=inputs=$($rows.Count)[v0]" }
for ($j = 0; $j -lt $windows.Count; $j++) {
    $segments = $windows[$j].Segments
    if ($segments.Count -gt 1) {
        Add-Line $segments "scale=$(Get-ScaledWidth $segments[0].Path 900):900" "v$($j + 1)"
        continue
    }
    $v = $segments[0]
    $i = $inputs.Count / 2
    $before = ($v.Start - $t0).TotalSeconds
    $after = $total - $before - $v.Length
    $inputs += @("-i", $v.Path)
    $chains += "[${i}:v]setpts=(PTS-STARTPTS)*$($v.Stretch.ToString($inv)),fps=15,scale=-2:900," +
        "tpad=start_duration=$($before.ToString('0.###', $inv)):stop_duration=$([Math]::Max(0, $after).ToString('0.###', $inv)):color=black[v$($j + 1)]"
    "{0}: starts {1:o}, {2:0.0} s, stretched x{3:0.000}" -f (Split-Path $v.Path -Leaf), $v.Start, $v.Length, $v.Stretch
}
$filter = ($chains -join ";") + ";" + ((0..$windows.Count | ForEach-Object { "[v$_]" }) -join "") + "hstack=inputs=$($windows.Count + 1):shortest=1[out]"
$out = Join-Path $RunDir "combined.mp4"
& ffmpeg -y -loglevel error @inputs -filter_complex $filter -map "[out]" -t $total.ToString('0.###', $inv) -c:v libx264 -preset veryfast -crf 26 -pix_fmt yuv420p $out
if ($LASTEXITCODE -ne 0) { throw "ffmpeg exited with $LASTEXITCODE" }
"combined.mp4: {0:0.0} s from {1:o}" -f $total, $t0
