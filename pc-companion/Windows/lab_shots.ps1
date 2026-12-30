# CI check for the Lab's window on Windows: opens it over sample runs, goes through its tabs, makes it
# narrow, and starts a test without a phone, which has to end with a message. Saves a picture of each.
# Usage: lab_shots.ps1 -Exe path
param([Parameter(Mandatory)][string]$Exe)
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
Add-Type @"
using System;
using System.Runtime.InteropServices;
using System.Text;
public static class Win {
  public struct Rect { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr w, out Rect r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr w, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr w, IntPtr after, int x, int y, int cx, int cy, uint flags);
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr w);
  [DllImport("user32.dll")] public static extern IntPtr SendMessageTimeout(IntPtr w, uint m, IntPtr wp, IntPtr lp, uint flags, uint ms, out IntPtr result);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr w, StringBuilder s, int n);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr w);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr w, out uint p);
  delegate bool Each(IntPtr w, IntPtr a);
  [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr a);
  public static IntPtr Find(uint process, string title) {
    var found = IntPtr.Zero;
    EnumWindows((w, a) => { uint p; GetWindowThreadProcessId(w, out p); var s = new StringBuilder(200); GetWindowText(w, s, 200);
      if (p == process && IsWindowVisible(w) && s.ToString().StartsWith(title)) found = w; return found == IntPtr.Zero; }, IntPtr.Zero);
    return found;
  }
}
"@
[Win]::SetProcessDPIAware() | Out-Null

function Wait-Lab($app) {
  foreach ($i in 1..100) {
    if ($app.HasExited) { throw "the companion closed with code $($app.ExitCode)" }
    $w = [Win]::Find($app.Id, "Mobilepad Lab"); if ($w -ne [IntPtr]::Zero) { return $w }
    Start-Sleep -Milliseconds 300
  }
  throw "the Lab window did not open"
}
# In front of everything (a click only counts there) and always of the same size.
function Put($window, [int]$w, [int]$h) {
  $k = [Win]::GetDpiForWindow($window) / 96
  [Win]::SetWindowPos($window, [IntPtr](-1), 0, 0, [int]($w * $k), [int]($h * $k), 0x40) | Out-Null
  Start-Sleep -Milliseconds 500
}
$script:last = ""
function Shot($window, [string]$name) {
  Start-Sleep -Milliseconds 700
  $r = New-Object Win+Rect; [Win]::GetWindowRect($window, [ref]$r) | Out-Null
  $picture = New-Object Drawing.Bitmap ($r.Right - $r.Left), ($r.Bottom - $r.Top)
  $g = [Drawing.Graphics]::FromImage($picture); $hdc = $g.GetHdc()
  [Win]::PrintWindow($window, $hdc, 2) | Out-Null
  $g.ReleaseHdc($hdc); $g.Dispose()
  $picture.Save((Join-Path (Get-Location) "lab-$name.png"))
  # A window that failed to paint is one flat colour (or WinForms' red cross on white).
  $colours = @{}; for ($x = 5; $x -lt $picture.Width; $x += 23) { for ($y = 45; $y -lt $picture.Height; $y += 17) { $colours[$picture.GetPixel($x, $y).ToArgb()] = 1 } }
  if ($colours.Count -lt 40) { throw "the Lab looks empty in '$name': $($colours.Count) colours" }
  $now = (Get-FileHash "lab-$name.png").Hash
  if ($now -eq $script:last) { throw "'$name' looks exactly like the picture before it: the click did nothing" }
  $script:last = $now
  Write-Host "ok: $name ($($picture.Width)x$($picture.Height), $($colours.Count) colours)"
}
function Click($window, [int]$x, [int]$y) {
  $k = [Win]::GetDpiForWindow($window) / 96; $at = [IntPtr]([int]($x * $k) + ([int]($y * $k) -shl 16)); $o = [IntPtr]::Zero
  [Win]::SendMessageTimeout($window, 0x201, [IntPtr]1, $at, 2, 5000, [ref]$o) | Out-Null
  [Win]::SendMessageTimeout($window, 0x202, [IntPtr]0, $at, 2, 5000, [ref]$o) | Out-Null
}

$runs = Join-Path $env:LOCALAPPDATA "Mobilepad/lab/runs"
New-Item -ItemType Directory -Force $runs | Out-Null
Expand-Archive (Join-Path $PSScriptRoot "lab-sample.zip") $runs -Force

$app = Start-Process -FilePath $Exe -ArgumentList "--show-lab" -PassThru
try {
  $lab = Wait-Lab $app
  Start-Sleep -Seconds 3
  Put $lab 1008 712
  Shot $lab "1-summary"
  Click $lab 489 43; Shot $lab "2-details"
  Click $lab 571 43; Shot $lab "3-history"
  Click $lab 400 43
  Click $lab 171 140; Shot $lab "4-wifi"
  Click $lab 270 140; Shot $lab "5-bluetooth"
  Click $lab 290 174; Shot $lab "6-adjust"
  Put $lab 640 740
  Shot $lab "7-narrow"
}
finally { if (-not $app.HasExited) { $app.CloseMainWindow() | Out-Null; if (-not $app.WaitForExit(5000)) { $app.Kill(); $app.WaitForExit() } } }

# No phone: the run cannot start, and the window has to say so and be ready again.
$app = Start-Process -FilePath $Exe -ArgumentList "--lab", "latency", "wifi", "5" -PassThru
try {
  $lab = $null
  foreach ($i in 1..150) { if (($lab = [Win]::Find($app.Id, "Mobilepad Lab")) -ne [IntPtr]::Zero) { break }; if ($app.HasExited) { throw "the companion closed" }; Start-Sleep -Milliseconds 300 }
  if ($lab -eq [IntPtr]::Zero) { throw "the Lab did not open by itself" }
  Start-Sleep -Seconds 8
  Shot $lab "8-no-phone"
  if (-not $app.Responding) { throw "the companion does not respond after a failed run" }
}
finally { if (-not $app.HasExited) { $app.CloseMainWindow() | Out-Null; if (-not $app.WaitForExit(5000)) { $app.Kill() } } }
