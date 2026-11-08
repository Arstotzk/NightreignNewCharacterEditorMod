param(
  [string]$Extra = "",
  [int]$HoldMs = 20,
  [int]$GapMs = 50,
  [int]$SettleMs = 600,
  [string]$Screenshot = "",
  [switch]$NoFocus,
  [switch]$DryRun
)
$ErrorActionPreference = 'Stop'

$sequence = "M,Down,F"
if (-not [string]::IsNullOrWhiteSpace($Extra)) { $sequence += ",$Extra" }

if ($DryRun) {
  Write-Host "sequence: $sequence (hold=${HoldMs}ms gap=${GapMs}ms settle=${SettleMs}ms)"
  return
}

$inputArgs = @{
  Sequence = $sequence
  HoldMs = $HoldMs
  GapMs = $GapMs
  SettleMs = $SettleMs
}
if ($NoFocus) { $inputArgs.NoFocus = $true }
& (Join-Path $PSScriptRoot 'game-input.ps1') @inputArgs

if (-not [string]::IsNullOrWhiteSpace($Screenshot)) {
  & (Join-Path $PSScriptRoot 'screenshot.ps1') -Out $Screenshot
}
