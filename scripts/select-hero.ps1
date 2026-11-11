param(
  [string]$Package = "dist",
  [string]$Profile = "",
  [int]$Slot = 0,
  [string]$Navigate = "",
  [string]$Screenshot = "",
  [switch]$NoLaunch,
  [switch]$Confirm,
  [switch]$Reopen,
  [switch]$Quit,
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
  } else {
    Wait-State 'hub' 10 | Out-Null
  }

  Start-Sleep -Milliseconds 300
  Send-Keys 'M,Wait:500,Down,Wait:300,F' 500
  try {
    Wait-State 'charselect' 10 | Out-Null
  } catch {
    Send-Keys 'Q' 300
    Send-Keys 'M,Wait:500,Down,Wait:300,F' 500
    Wait-State 'charselect' 15 | Out-Null
  }

  if (-not [string]::IsNullOrWhiteSpace($Navigate)) {
    Send-Keys $Navigate 300
  }

  if ([string]::IsNullOrWhiteSpace($Screenshot)) {
    $label = if ($Slot -gt 0) { "slot$Slot" } else { "manual" }
    $Screenshot = Join-Path $root "research\select_$label.png"
  }
  & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $Screenshot
  Write-Host "screenshot: $Screenshot"

  if ($Confirm) {
    Send-Keys 'F' 500
    Wait-State 'hub' 60 | Out-Null
    $base = [IO.Path]::ChangeExtension($Screenshot, $null)
    if ($base.EndsWith('.')) { $base = $base.Substring(0, $base.Length - 1) }
    $after = $base + "_after.png"
    & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $after
    Write-Host "screenshot: $after"

    if ($Reopen) {
      Send-Keys 'M,Wait:500,Down,Wait:300,F' 500
      Wait-State 'charselect' 15 | Out-Null
      $reopenShot = $base + "_reopen.png"
      & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $reopenShot
      Write-Host "screenshot: $reopenShot"
    }
  }

  if ($Quit) {
    Send-Keys 'Q,Wait:800' 200
    $game = Get-Process nightreign -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($game) {
      Add-Type @"
using System;
using System.Runtime.InteropServices;
public static class NrQuit {
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
  [DllImport("user32.dll")] public static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);
}
"@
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
