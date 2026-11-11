param(
  # Arrow keys from the current hero's cell to the hero to test, e.g. "Up,Up"
  [string]$Navigate = "",
  [Parameter(Mandatory = $true)][string]$Out,
  [string]$Profile = "dist_plugin\profile.me3",
  [string[]]$Steps = @(),
  [switch]$NoLaunch
)
# Launch (or reuse) the game, optionally select a hero, travel to the
# training area ("Арена для поединков", last item of the hub map list) and
# run scripts\move-test.ps1 there.
$ErrorActionPreference = 'Stop'
$gi = Join-Path $PSScriptRoot 'game-input.ps1'
$shot = Join-Path $PSScriptRoot 'screenshot.ps1'
New-Item -ItemType Directory -Force $Out | Out-Null
if ($Navigate) {
  $sel = @{ Profile = $Profile; Navigate = "$Navigate,Wait:2500"; Confirm = $true; Screenshot = (Join-Path $Out 'select.png') }
  if ($NoLaunch) { $sel.NoLaunch = $true }
  & (Join-Path $PSScriptRoot 'select-hero.ps1') @sel
} elseif (-not $NoLaunch) {
  throw "use -Navigate to launch and select, or -NoLaunch from the hub"
}
Start-Sleep -Milliseconds 1500
& $gi -Sequence 'M,Wait:800,Down*13,Wait:400' -GapMs 120
& $shot -Out (Join-Path $Out 'map.png') | Out-Null
& $gi -Sequence 'F,Wait:4000'
& $shot -Out (Join-Path $Out 'arena.png') | Out-Null
$mt = @{ Out = $Out }
if ($Steps.Count) { $mt.Steps = $Steps }
& (Join-Path $PSScriptRoot 'move-test.ps1') @mt
