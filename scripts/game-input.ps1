param(
  [string]$Sequence = "",
  [string]$ProcessName = "nightreign",
  [int]$HoldMs = 20,
  [int]$GapMs = 50,
  [int]$SettleMs = 250,
  [switch]$NoFocus,
  [switch]$FocusOnly,
  [string]$Screenshot = ""
)
$ErrorActionPreference = 'Stop'

if (-not ('NrGameInput' -as [type])) {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NrGameInput {
  [StructLayout(LayoutKind.Sequential)]
  public struct INPUT { public uint type; public InputUnion U; }
  [StructLayout(LayoutKind.Explicit, Size = 32)]
  public struct InputUnion { [FieldOffset(0)] public KEYBDINPUT ki; }
  [StructLayout(LayoutKind.Sequential)]
  public struct KEYBDINPUT { public ushort wVk; public ushort wScan; public uint dwFlags; public uint time; public IntPtr dwExtraInfo; }

  [DllImport("user32.dll", SetLastError = true)]
  public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
  [DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr SetActiveWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern void mouse_event(uint flags, int dx, int dy, uint data, IntPtr extra);

  public static uint Key(ushort vk, ushort scan, bool up, bool extended) {
    INPUT input = new INPUT();
    input.type = 1;
    input.U.ki = new KEYBDINPUT();
    input.U.ki.wVk = vk;
    input.U.ki.wScan = scan;
    input.U.ki.dwFlags = (uint)((up ? 2 : 0) | (extended ? 1 : 0));
    input.U.ki.time = 0;
    input.U.ki.dwExtraInfo = IntPtr.Zero;
    return SendInput(1, new INPUT[] { input }, Marshal.SizeOf(typeof(INPUT)));
  }
}
"@
}

$script:NrKeys = @{
  'Up'    = @(0x26, 0x48, $true)
  'Down'  = @(0x28, 0x50, $true)
  'Left'  = @(0x25, 0x4B, $true)
  'Right' = @(0x27, 0x4D, $true)
  'Enter' = @(0x0D, 0x1C, $false)
  'Esc'   = @(0x1B, 0x01, $false)
  'Space' = @(0x20, 0x39, $false)
  'Tab'   = @(0x09, 0x0F, $false)
  'Backspace' = @(0x08, 0x0E, $false)
  'F' = @(0x46, 0x21, $false)
  'I' = @(0x49, 0x17, $false)
  '1' = @(0x31, 0x02, $false)
  '2' = @(0x32, 0x03, $false)
  '3' = @(0x33, 0x04, $false)
  'M' = @(0x4D, 0x32, $false)
  'Q' = @(0x51, 0x10, $false)
  'E' = @(0x45, 0x12, $false)
  'R' = @(0x52, 0x13, $false)
  'W' = @(0x57, 0x11, $false)
  'A' = @(0x41, 0x1E, $false)
  'S' = @(0x53, 0x1F, $false)
  'D' = @(0x44, 0x20, $false)
  'F1' = @(0x70, 0x3B, $false)
  'F2' = @(0x71, 0x3C, $false)
  'F3' = @(0x72, 0x3D, $false)
  'F4' = @(0x73, 0x3E, $false)
}

function Focus-Game {
  param([string]$Name = "nightreign")
  $proc = Get-Process -Name $Name -ErrorAction SilentlyContinue | Select-Object -First 1
  if (-not $proc) { throw "process '$Name' is not running" }

  $hWnd = $proc.MainWindowHandle
  [uint32]$processId = 0
  $gameThread = [NrGameInput]::GetWindowThreadProcessId($hWnd, [ref]$processId)
  $current = [NrGameInput]::GetCurrentThreadId()
  [NrGameInput]::AttachThreadInput($current, $gameThread, $true) | Out-Null
  [NrGameInput]::ShowWindow($hWnd, 9) | Out-Null
  [NrGameInput]::SetForegroundWindow($hWnd) | Out-Null
  [NrGameInput]::SetActiveWindow($hWnd) | Out-Null
  [NrGameInput]::SetFocus($hWnd) | Out-Null
  [NrGameInput]::AttachThreadInput($current, $gameThread, $false) | Out-Null
  Start-Sleep -Milliseconds 100
  if ([NrGameInput]::GetForegroundWindow() -ne $hWnd) {
    throw "failed to focus '$Name'"
  }
  return $proc
}

function Send-GameKey {
  param(
    [Parameter(Mandatory = $true)][string]$Key,
    [int]$Hold = 20
  )
  if ($Key -eq 'LMB') {
    [NrGameInput]::mouse_event(2, 0, 0, 0, [IntPtr]::Zero)
    Start-Sleep -Milliseconds $Hold
    [NrGameInput]::mouse_event(4, 0, 0, 0, [IntPtr]::Zero)
    return
  }
  $spec = $script:NrKeys[$Key]
  if (-not $spec) { throw "unknown key '$Key' (known: $($script:NrKeys.Keys -join ', '))" }
  $vk, $scan, $extended = $spec

  $sent = [NrGameInput]::Key([uint16]$vk, [uint16]$scan, $false, [bool]$extended)
  if ($sent -eq 0) { throw "SendInput failed for '$Key' (game may be elevated)" }
  Start-Sleep -Milliseconds $Hold
  $sent = [NrGameInput]::Key([uint16]$vk, [uint16]$scan, $true, [bool]$extended)
  if ($sent -eq 0) { throw "SendInput failed for '$Key' keyup" }
}

function Send-GameSequence {
  param(
    [Parameter(Mandatory = $true)][string]$Keys,
    [int]$Hold = 20,
    [int]$Gap = 50,
    [int]$Settle = 250
  )

  $tokens = $Keys -split '[,;\s]+' | Where-Object { $_ -ne '' }
  foreach ($raw in $tokens) {
    if ($raw -match '^(?:wait|sleep):(\d+)$') {
      Start-Sleep -Milliseconds ([int]$Matches[1])
      continue
    }

    # +Key / -Key: press / release only (chords like '+W,Wait:500,F,-W').
    if ($raw -match '^([+-])(.+)$') {
      $spec = $script:NrKeys[$Matches[2].ToUpperInvariant()]
      if (-not $spec) { $spec = $script:NrKeys[$Matches[2]] }
      if (-not $spec) { throw "unknown key '$($Matches[2])'" }
      [NrGameInput]::Key([uint16]$spec[0], [uint16]$spec[1], $Matches[1] -eq '-', [bool]$spec[2]) | Out-Null
      Start-Sleep -Milliseconds $Gap
      continue
    }

    $count = 1
    $name = $raw
    if ($raw -match '^(.+?)(?:[*x:])(\d+)$') {
      $name = $Matches[1]
      $count = [int]$Matches[2]
    }

    if ($name.Length -eq 1) { $name = $name.ToUpperInvariant() }
    for ($i = 0; $i -lt $count; $i++) {
      Send-GameKey -Key $name -Hold $Hold
      if ($i -lt $count - 1) { Start-Sleep -Milliseconds $Gap }
    }
    Start-Sleep -Milliseconds $Gap
  }

  if ($Settle -gt 0) { Start-Sleep -Milliseconds $Settle }
}

if (-not $NoFocus) { Focus-Game -Name $ProcessName | Out-Null }
if ($FocusOnly) { return }

if ($Sequence) {
  Send-GameSequence -Keys $Sequence -Hold $HoldMs -Gap $GapMs -Settle $SettleMs
}

if ($Screenshot) {
  & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $Screenshot
}
