param(
  [Parameter(Mandatory)]
  [ValidateSet('Open', 'Navigate', 'Confirm')]
  [string]$Action,

  [Parameter(Mandatory)][string]$Refs,
  [Parameter(Mandatory)][string]$Screenshot,
  [string]$Navigate,
  [string]$OpenSequence = 'M,Wait:500,Down,Wait:300,F',
  [string]$ConfirmSequence = 'F',
  [string]$Python = 'python'
)

$ErrorActionPreference = 'Stop'
$inputScript = Join-Path $PSScriptRoot 'game-input.ps1'
$detector = Join-Path $PSScriptRoot 'game_state.py'
$Refs = (Resolve-Path -LiteralPath $Refs).Path
$Screenshot = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Screenshot)
$outputDirectory = Split-Path -Parent $Screenshot
if (!(Test-Path -LiteralPath $outputDirectory -PathType Container)) {
  throw "Create the screenshot output directory first: $outputDirectory"
}
if ($Action -eq 'Navigate' -and [string]::IsNullOrWhiteSpace($Navigate)) {
  throw 'Supply -Navigate after checking the highlighted hero.'
}

function Wait-GameState {
  param([string]$State, [string]$Capture)

  & $inputScript -FocusOnly
  $arguments = @($detector, '--refs', $Refs, '--wait', $State)
  if ($Capture) { $arguments += @('--screenshot', $Capture) }
  & $Python @arguments
  if ($LASTEXITCODE -ne 0) { throw "Could not verify the '$State' screen." }
}

switch ($Action) {
  'Open' {
    Wait-GameState 'hub'
    & $inputScript -Sequence $OpenSequence
    Wait-GameState 'charselect' $Screenshot
  }
  'Navigate' {
    Wait-GameState 'charselect'
    & $inputScript -Sequence $Navigate
    Wait-GameState 'charselect' $Screenshot
  }
  'Confirm' {
    Wait-GameState 'charselect'
    & $inputScript -Sequence $ConfirmSequence
    Wait-GameState 'hub' $Screenshot
  }
}

Write-Output $Screenshot
