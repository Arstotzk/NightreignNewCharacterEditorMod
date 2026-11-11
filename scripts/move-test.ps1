param(
  # Directory for frames and the combined grid.png
  [Parameter(Mandatory = $true)][string]$Out,
  # Each step: "<keys for game-input.ps1>|<frame names after it, comma separated>"
  [string[]]$Steps = @(
    '+A,Wait:1500|strafe1,strafe2',
    '-A,Wait:500,Space|roll1,roll2',
    'Wait:900,F|jump1,jump2,jump3',
    'Wait:1200,LMB|atk1,atk2'
  )
)
# Movement smoke test in the hub: run input steps and grab frames right after
# each one, then tile them into grid.png (look at it to compare builds).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$gi = Join-Path $PSScriptRoot 'game-input.ps1'
$shot = Join-Path $PSScriptRoot 'screenshot.ps1'
New-Item -ItemType Directory -Force $Out | Out-Null
$frames = @()
$first = $true
foreach ($step in $Steps) {
  $keys, $names = $step -split '\|', 2
  $inp = @{ Sequence = $keys; HoldMs = 80; SettleMs = 0 }
  if (-not $first) { $inp.NoFocus = $true }
  & $gi @inp
  $first = $false
  foreach ($n in ($names -split ',' | Where-Object { $_ })) {
    $p = Join-Path $Out "$n.png"
    & $shot -Out $p | Out-Null
    $frames += $p
  }
}
& python -c @"
import sys
from PIL import Image
fs = sys.argv[1:]
ims = [Image.open(f).resize((480, 270)) for f in fs]
cols = 4
c = Image.new('RGB', (480 * cols, 270 * ((len(ims) + cols - 1) // cols)))
for i, im in enumerate(ims):
    c.paste(im, ((i % cols) * 480, (i // cols) * 270))
c.save(fs[0].rsplit('\\', 1)[0] + '\\grid.png')
"@ @frames
Write-Host "grid: $(Join-Path $Out 'grid.png')"
