param(
  [string]$Sequence = "",
  [string]$ProcessName = "nightreign",
  [int]$HoldMs = 20,
  [int]$GapMs = 50,
  [int]$SettleMs = 250,
  [switch]$NoFocus,
  [string]$Screenshot = ""
)
$ErrorActionPreference = 'Stop'

if (-not ('NrGameInput' -as [type])) {
  Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NrGameInput {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
"@
}

# VK, scan code, extended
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
  'M' = @(0x4D, 0x32, $false)
  'Q' = @(0x51, 0x10, $false)
  'E' = @(0x45, 0x12, $false)
  'W' = @(0x57, 0x11, $false)
  'A' = @(0x41, 0x1E, $false)
  'S' = @(0x53, 0x1F, $false)
  'D' = @(0x44, 0x20, $false)
  'F1' = @(0x70, 0x3B, $false)
  'F2' = @(0x71, 0x3C, $false)
  'F3' = @(0x72, 0x3D, $false)
  'F4' = @(0x73, 0x3E, $false)
}

function Send-GameKey {
  param(
    [Parameter(Mandatory = $true)][string]$Key,
    [int]$Hold = 20
  )
  $spec = $script:NrKeys[$Key]
  if (-not $spec) { throw "unknown key '$Key' (known: $($script:NrKeys.Keys -join ', '))" }
  $vk, $scan, $extended = $spec
  $downFlags = if ($extended) { 1 } else { 0 }
  $upFlags = $downFlags -bor 2

  [NrGameInput]::keybd_event([byte]$vk, [byte]$scan, [uint32]$downFlags, [UIntPtr]::Zero)
  Start-Sleep -Milliseconds $Hold
  [NrGameInput]::keybd_event([byte]$vk, [byte]$scan, [uint32]$upFlags, [UIntPtr]::Zero)
}

function Send-GameSequence {
  param(
    [Parameter(Mandatory = $true)][string]$Keys,
    [int]$Hold = 20,
    [int]$Gap = 35,
    [int]$Settle = 250
  )

  $tokens = $Keys -split '[,;\s]+' | Where-Object { $_ -ne '' }
  foreach ($raw in $tokens) {
    if ($raw -match '^(?:wait|sleep):(\d+)$') {
      Start-Sleep -Milliseconds ([int]$Matches[1])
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

function Focus-Game {
  param([string]$Name = "nightreign")
  $proc = Get-Process -Name $Name -ErrorAction SilentlyContinue | Select-Object -First 1
  if (-not $proc) { throw "process '$Name' is not running" }
  [NrGameInput]::SetForegroundWindow($proc.MainWindowHandle) | Out-Null
  Start-Sleep -Milliseconds 60
  return $proc
}

if ($Sequence) {
  if (-not $NoFocus) { Focus-Game -Name $ProcessName | Out-Null }
  Send-GameSequence -Keys $Sequence -Hold $HoldMs -Gap $GapMs -Settle $SettleMs
}

if ($Screenshot) {
  & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $Screenshot
}
