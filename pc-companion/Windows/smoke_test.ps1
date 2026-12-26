# CI check for the Windows companion: opens the real program, acts as a phone and reads the virtual
# controller the way a game does (XInput). Usage: smoke_test.ps1 -Exe path [-Shot name]
param([Parameter(Mandatory)][string]$Exe, [string]$Shot = "companion")
$ErrorActionPreference = "Stop"

Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class Pad {
  [StructLayout(LayoutKind.Sequential)] public struct State { public uint Packet; public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
  [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint index, out State state);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  public struct Rect { public int Left, Top, Right, Bottom; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr window, out Rect rect);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr window, IntPtr hdc, uint flags);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
  delegate bool Each(IntPtr window, IntPtr arg);
  [DllImport("user32.dll")] static extern bool EnumWindows(Each each, IntPtr arg);
  public static IntPtr[] Windows(uint process) {
    var found = new System.Collections.Generic.List<IntPtr>();
    EnumWindows((w, a) => { uint p; GetWindowThreadProcessId(w, out p); if (p == process && IsWindowVisible(w)) found.Add(w); return true; }, IntPtr.Zero);
    return found.ToArray();
  }
}
"@

function Send($stream, [int]$seq, [int]$kind, [byte[]]$payload) {
  $length = 7 + $payload.Length
  [byte[]]$frame = @(($length -band 255), ($length -shr 8), 1, 9, ($seq -band 255), ($seq -shr 8), $kind) + $payload
  $stream.Write($frame, 0, $frame.Length); $stream.Flush()
}
function Read-Exactly($stream, [int]$count) {
  $data = New-Object byte[] $count; $at = 0
  while ($at -lt $count) { $n = $stream.Read($data, $at, $count - $at); if ($n -le 0) { throw "the companion closed the connection" }; $at += $n }
  ,$data
}
function Find-Pad([uint32]$buttons) {
  foreach ($i in 0..3) { $s = New-Object Pad+State; if ([Pad]::XInputGetState($i, [ref]$s) -eq 0 -and $s.Buttons -eq $buttons) { return $s } }
}

$app = Start-Process -FilePath $Exe -PassThru
try {
  # The first try connects as early as it can, while the window is still opening; both must work.
  [byte[]]$hello = @(1, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF) + [Text.Encoding]::ASCII.GetBytes("MBP") + 1
  $early = $null; $body = $null
  foreach ($attempt in 1..2) {
    $client = $null
    foreach ($try in 1..60) {
      if ($app.HasExited) { throw "the companion closed with code $($app.ExitCode)" }
      try { $client = New-Object Net.Sockets.TcpClient("127.0.0.1", 47800); break } catch { Start-Sleep -Milliseconds 200 }
    }
    if (-not $client) { throw "the companion does not listen on 47800" }
    $client.ReceiveTimeout = 5000
    $stream = $client.GetStream()
    Send $stream 1 0 $hello
    try {
      do { $head = Read-Exactly $stream 5; $body = Read-Exactly $stream (($head[0] + 256 * $head[1]) - 5) } while ($head[4] -ne 0)
      Write-Host "ok: connection $attempt accepted"
      if ($attempt -eq 1) { Send $stream 2 37 @(); $client.Close() }
    } catch { Write-Host "connection $attempt refused: $_"; if ($attempt -eq 2) { throw }; $early = "$_" }
    if ($attempt -eq 1) { Start-Sleep -Seconds 5 }
  }
  if ($body[2] -ne 1) { throw "expected OS 1 (Windows), got $($body[2])" }

  # A held, left stick right, right trigger half: buttons, four axes, two spare bytes less, triggers.
  [byte[]]$state = [BitConverter]::GetBytes([uint16]0x1000) + [BitConverter]::GetBytes([int16]20000) + (,0 * 6) + @(0, 127)
  $seen = $null
  foreach ($i in 1..50) { Send $stream (1 + $i) 1 $state; Start-Sleep -Milliseconds 100; if ($seen = Find-Pad 0x1000) { break } }
  if (-not $seen) { throw "no game would see the A button" }
  if ($seen.LX -ne 20000 -or $seen.RT -ne 127) { throw "wrong stick or trigger: LX $($seen.LX), RT $($seen.RT)" }
  Write-Host "ok: XInput sees A, the left stick and the right trigger"

  [Pad]::SetProcessDPIAware() | Out-Null
  Add-Type -AssemblyName System.Drawing
  # Each window draws itself, so whatever is in front of it does not matter.
  $n = 0
  foreach ($window in [Pad]::Windows($app.Id)) {
    $rect = New-Object Pad+Rect; [Pad]::GetWindowRect($window, [ref]$rect) | Out-Null
    $w = $rect.Right - $rect.Left; $h = $rect.Bottom - $rect.Top
    if ($w -lt 200 -or $h -lt 200) { continue }
    $picture = New-Object Drawing.Bitmap $w, $h
    $g = [Drawing.Graphics]::FromImage($picture); $hdc = $g.GetHdc()
    [Pad]::PrintWindow($window, $hdc, 2) | Out-Null
    $g.ReleaseHdc($hdc); $g.Dispose()
    $n++; $picture.Save((Join-Path (Get-Location) "$Shot-$n.png"))
  }

  Send $stream 90 37 @()
  # As the app does: end our side and let the companion close, so that the goodbye is read.
  $client.Client.Shutdown([Net.Sockets.SocketShutdown]::Send)
  Start-Sleep -Seconds 2
  # A pad kept for a reconnection rests at neutral: none at all may be left.
  if (Find-Pad 0) { throw "a resting controller stayed after the goodbye" }
  if (Find-Pad 0x1000) { throw "the controller stayed pressed after the goodbye" }
  $client.Close()
  if ($app.HasExited) { throw "the companion closed by itself" }
  Write-Host "ok: goodbye removes the controller"
  if ($early) { throw "a phone that connects while the window opens is refused: $early" }
}
finally {
  $log = Join-Path $env:LOCALAPPDATA "Mobilepad/companion.log"
  if (Test-Path $log) { Write-Host "--- companion.log"; Get-Content $log -Tail 40 | Write-Host }
  if (-not $app.HasExited) { $app.CloseMainWindow() | Out-Null; if (-not $app.WaitForExit(5000)) { $app.Kill() } }
}
