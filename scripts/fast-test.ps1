param(
  [string]$Package = "dist",
  [string]$Profile = "",
  [int]$Slot = 11,
  [string]$Screenshot = "",
  [string]$Navigate = "",
  [switch]$NoLaunch,
  [switch]$FromHub,
  [switch]$Quit,
  [switch]$HubOnly,
  [int]$HoldMs = 20,
  [int]$GapMs = 50
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  function Wait-ForGame {
    param([double]$Timeout = 60)
    $deadline = (Get-Date).AddSeconds($Timeout)
    while ((Get-Date) -lt $deadline) {
      $game = Get-Process nightreign -ErrorAction SilentlyContinue | Select-Object -First 1
      if ($game -and $game.MainWindowHandle -ne 0) { return $game }
      Start-Sleep -Milliseconds 200
    }
    throw "nightreign did not start"
  }

  function Focus-ForCapture {
    for ($i = 0; $i -lt 5; $i++) {
      try {
        & (Join-Path $PSScriptRoot 'game-input.ps1') -FocusOnly
        return
      } catch {
        Start-Sleep -Milliseconds 500
      }
    }
    throw "failed to focus nightreign"
  }

  function Wait-State {
    param([string]$States, [double]$Timeout = 90)
    Focus-ForCapture
    $output = & python (Join-Path $PSScriptRoot 'game_state.py') --wait $States --timeout $Timeout --quiet 2>&1
    if ($LASTEXITCODE -ne 0) { throw "state wait failed: $output" }
    return (($output | Select-Object -Last 1) -as [string]).Trim()
  }

  function Send-Keys {
    param([string]$Sequence, [int]$Settle = 250)
    & (Join-Path $PSScriptRoot 'game-input.ps1') -Sequence $Sequence -HoldMs $HoldMs -GapMs $GapMs -SettleMs $Settle
  }

  if (-not $NoLaunch) {
    $me3 = Join-Path $root 'tools\me3\bin\me3.exe'
    if (-not [string]::IsNullOrWhiteSpace($Profile)) {
      $profilePath = (Resolve-Path $Profile).Path
      Write-Host "launching profile $profilePath"
      Start-Process -FilePath $me3 -ArgumentList @('launch', '-p', $profilePath) -WorkingDirectory $root | Out-Null
    } else {
      $packagePath = (Resolve-Path $Package).Path
      Write-Host "launching $packagePath"
      Start-Process -FilePath $me3 -ArgumentList @('launch', '-g', 'nightreign', '--package', $packagePath) -WorkingDirectory $root | Out-Null
    }
    Wait-ForGame 60 | Out-Null

    # The title screen is sometimes skipped entirely (dialog/main menu already
    # visible), so accept any of the three as the starting point.
    $state = Wait-State 'title,dialog,mainmenu' 120
    if ($state -eq 'title') {
      # The first key after launch is sometimes swallowed; retry Enter.
      $next = $null
      for ($i = 0; $i -lt 10 -and -not $next; $i++) {
        Send-Keys 'Enter' 200
        try { $next = Wait-State 'dialog,mainmenu' 3 } catch { }
      }
      if (-not $next) { throw "title did not advance" }
      $state = $next
    }

    if ($state -eq 'dialog') {
      $ok = $false
      for ($i = 0; $i -lt 5 -and -not $ok; $i++) {
        Start-Sleep -Milliseconds 500
        Send-Keys 'F' 200
        try { Wait-State 'mainmenu' 10 | Out-Null; $ok = $true } catch { }
      }
      if (-not $ok) { throw "dialog did not advance to main menu" }
    }

    $hub = $false
    for ($i = 0; $i -lt 3 -and -not $hub; $i++) {
      Send-Keys 'F' 200
      try { Wait-State 'hub' 60 | Out-Null; $hub = $true } catch { }
    }
    if (-not $hub) { throw "main menu did not load the hub" }
  } elseif (-not $FromHub) {
    Wait-State 'hub' 10 | Out-Null
  }

  if ($HubOnly) { Write-Host "in hub"; return }
  if ($Slot -lt 11) { throw "Slot must be >= 11" }
  $rights = [Math]::Max(0, $Slot - 11)

  # M opens the quick menu; Down selects "Character Select"; F confirms.
  # Do not wait for the map screen: its bottom-right HUD matches the hub.
  Start-Sleep -Milliseconds 300
  Send-Keys 'M,Wait:500,Down,Wait:300,F' 500
  try {
    Wait-State 'charselect' 10 | Out-Null
  } catch {
    Send-Keys 'Q' 300
    Send-Keys 'M,Wait:500,Down,Wait:300,F' 500
    Wait-State 'charselect' 15 | Out-Null
  }

  # The 3-row UI shows slots 11..15 in the third row. The select screen opens
  # on the current hero (Recluse = row 1, column 1), so one Down reaches slot 12.
  $sequence = $Navigate
  if ([string]::IsNullOrWhiteSpace($sequence)) {
    $sequence = "Down"
    if ($Slot -eq 11) { $sequence += ",Left" }
    elseif ($Slot -gt 12) { $sequence += ",Right*$($Slot - 12)" }
  }
  Send-Keys $sequence 300

  if ([string]::IsNullOrWhiteSpace($Screenshot)) {
    $Screenshot = Join-Path $root "research\fast_slot$Slot.png"
  }
  & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $Screenshot
  Write-Host "screenshot: $Screenshot"

  if ($Quit) {
    Send-Keys 'Q,Wait:800' 200
    Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NrQuit {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
"@
    $game = Get-Process nightreign -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($game) {
      [NrQuit]::SetForegroundWindow($game.MainWindowHandle) | Out-Null
      Start-Sleep -Milliseconds 200
      [NrQuit]::keybd_event(0x12, 0x38, 0, [UIntPtr]::Zero)
      [NrQuit]::keybd_event(0x73, 0x3E, 0, [UIntPtr]::Zero)
      Start-Sleep -Milliseconds 80
      [NrQuit]::keybd_event(0x73, 0x3E, 2, [UIntPtr]::Zero)
      [NrQuit]::keybd_event(0x12, 0x38, 2, [UIntPtr]::Zero)
    }
  }
} finally {
  Pop-Location
}
