param([int]$TimeoutSec = 30)
# Close Nightreign with Alt+F4 and wait for the process to exit.
$game = Get-Process nightreign -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $game) { return }
if (-not ('NrQuit' -as [type])) {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NrQuit {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
"@
}
[NrQuit]::SetForegroundWindow($game.MainWindowHandle) | Out-Null
Start-Sleep -Milliseconds 200
[NrQuit]::keybd_event(0x12, 0x38, 0, [UIntPtr]::Zero)
[NrQuit]::keybd_event(0x73, 0x3E, 0, [UIntPtr]::Zero)
Start-Sleep -Milliseconds 80
[NrQuit]::keybd_event(0x73, 0x3E, 2, [UIntPtr]::Zero)
[NrQuit]::keybd_event(0x12, 0x38, 2, [UIntPtr]::Zero)
if (-not $game.WaitForExit($TimeoutSec * 1000)) { throw "nightreign did not exit in $TimeoutSec s" }
