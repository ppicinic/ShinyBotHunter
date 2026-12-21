# Records one top-level window at 15 fps into an mp4 with ffmpeg's gfxcapture (ffmpeg 8.1 or later), and writes a PNG
# snapshot whenever a file named <ShotDir>\shot-<name>.request appears. Stops when the file at -StopFile exists.
# PrintWindow makes the window's own thread draw, and BizHawk emulates on it: a video taken that way slowed Platinum from
# 59.8 to 52.0 and 53.3 frames a second, so only a requested snapshot uses it. gdigrab records BizHawk blank.
param(
    [Parameter(Mandatory)] [string] $ProcessName,
    [string] $TitleMatch = "",
    [Parameter(Mandatory)] [string] $OutFile,
    [Parameter(Mandatory)] [string] $StopFile,
    [Parameter(Mandatory)] [string] $ShotDir,
    [int] $Fps = 15
)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Win {
    [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr hwnd, out RECT r);
    public delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, System.Text.StringBuilder s, int n);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr h);
    public static IntPtr FindByTitlePart(string part) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((h, l) => { if (!IsWindowVisible(h)) return true; var sb = new System.Text.StringBuilder(512); GetWindowText(h, sb, 512); if (sb.ToString().Contains(part)) { found = h; return false; } return true; }, IntPtr.Zero);
        return found;
    }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
}
"@
$hwnd = [IntPtr]::Zero
for ($i = 0; $i -lt 60 -and $hwnd -eq [IntPtr]::Zero; $i++) {
    if ($TitleMatch -ne "") { $hwnd = [Win]::FindByTitlePart($TitleMatch) }
    else { $p = Get-Process $ProcessName -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1; if ($p) { $hwnd = $p.MainWindowHandle } }
    if ($hwnd -eq [IntPtr]::Zero) { Start-Sleep -Milliseconds 500 }
}
if ($hwnd -eq [IntPtr]::Zero) { throw "no window for $ProcessName" }
$r = New-Object Win+RECT
[Win]::GetWindowRect($hwnd, [ref]$r) | Out-Null
$w = $r.R - $r.L; $h = $r.B - $r.T
if ($w -le 0 -or $h -le 0) { throw "window has no size" }
$bmp = New-Object System.Drawing.Bitmap($w, $h, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
$g = [System.Drawing.Graphics]::FromImage($bmp)
$ffmpeg = (Get-Command ffmpeg).Source
$psi = New-Object System.Diagnostics.ProcessStartInfo
$psi.FileName = $ffmpeg
$graph = "gfxcapture=hwnd=$($hwnd.ToInt64()):max_framerate=${Fps}:capture_border=1:capture_cursor=0,hwdownload,format=bgra,scale=iw*2:ih*2:flags=neighbor"
# -fps_mode cfr and not the fps filter, which holds the first frame until the second and so makes the Output line below late.
# The movflags, the flush and the 2 s keyframes keep a killed recording playable to within a few seconds of its last frame.
$psi.Arguments = "-y -hide_banner -nostats -loglevel datetime+info -filter_complex `"$graph`" " +
    "-r $Fps -fps_mode cfr -c:v libx264 -preset veryfast -crf 23 -pix_fmt yuv420p " +
    "-g 30 -movflags +frag_keyframe+delay_moov -flush_packets 1 `"$OutFile`""
$psi.UseShellExecute = $false
$psi.RedirectStandardInput = $true
$psi.RedirectStandardError = $true
$ff = [System.Diagnostics.Process]::Start($psi)
$stderr = $ff.StandardError.ReadToEndAsync()
"recording $ProcessName hwnd=$hwnd ${w}x${h} -> $OutFile" | Out-File -FilePath "$OutFile.log" -Encoding utf8
try {
    while (-not (Test-Path $StopFile)) {
        Get-ChildItem -Path $ShotDir -Filter "shot-*.request" -ErrorAction SilentlyContinue | ForEach-Object {
            $name = $_.BaseName.Substring(5)
            $hdc = $g.GetHdc()
            # PrintWindow waits for the window's thread, for good when it hangs, and the stop file would go unseen.
            $drawn = -not [Win]::IsHungAppWindow($hwnd) -and [Win]::PrintWindow($hwnd, $hdc, 2)
            $g.ReleaseHdc($hdc)
            # False when the window hangs or has closed: the bitmap still holds an older picture.
            if ($drawn) { $bmp.Save((Join-Path $ShotDir "$name.png"), [System.Drawing.Imaging.ImageFormat]::Png) }
            Remove-Item $_.FullName -Force
        }
        Start-Sleep -Milliseconds 50
    }
}
finally {
    # ffmpeg has already ended by itself when the window closed.
    if (-not $ff.HasExited) { $ff.StandardInput.Write("q") }
    # gfxcapture sees the q only at the window's next frame or its close, and a minimised or hung window sends neither.
    $killed = -not $ff.WaitForExit(10000)
    if ($killed) { $ff.Kill(); $ff.WaitForExit() }
    $log = $stderr.Result
    $log | Out-File -FilePath "$OutFile.log" -Append -Encoding utf8
    if ($killed) { "ffmpeg killed 10 s after the stop: the window drew nothing after it; the video plays to a few seconds before its last new picture" | Out-File -FilePath "$OutFile.log" -Append -Encoding utf8 }
    # The first and last frames' wall times (UTC), for compose-run-video.ps1: ffmpeg opens the output at the first frame.
    $opened = [regex]::Match($log, "(?m)^(\S+ \S+) Output #0")
    $counted = [regex]::Match($log, "(?m)^\S+ \S+ frame=\s*(\d+)")
    if ($opened.Success -and $counted.Success) {
        $frames = [int]$counted.Groups[1].Value
        $start = [DateTime]::ParseExact($opened.Groups[1].Value, "yyyy-MM-dd HH:mm:ss.fff", [Globalization.CultureInfo]::InvariantCulture).ToUniversalTime()
        $first = $start.ToString("o")
        $last = $start.AddSeconds(($frames - 1) / $Fps).ToString("o")
    }
    "frames=$frames exit=$($ff.ExitCode) first=$first last=$last" | Out-File -FilePath "$OutFile.log" -Append -Encoding utf8
}
exit $ff.ExitCode
