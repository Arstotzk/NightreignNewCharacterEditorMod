param(
  [string]$Config = "heroes\cuervo\hero.json",
  [string]$Out = "",
  [int]$Slot = 0,
  [int]$NameId = 0,
  [string]$Registry = "",
  [string]$Game = "",
  [string]$VanillaRegulation = "",
  [string[]]$Languages = @(),
  [switch]$NoMsg,
  [switch]$NoRuntime,
  [switch]$NoStats,
  [switch]$StrictStats,
  [switch]$NoUi,
  [switch]$RequireUi,
  [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  if (-not $NoBuild) {
    dotnet build src\NrHeroBuilder\NrHeroBuilder.csproj -c Release --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "builder build failed with exit code $LASTEXITCODE" }
  }

  $exe = Join-Path $root 'src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe'
  if (!(Test-Path $exe)) { throw "builder not found: $exe (run without -NoBuild)" }
  if (!(Test-Path $Config)) { throw "hero config not found: $Config" }

  if ([string]::IsNullOrWhiteSpace($Out)) {
    $resolved = Resolve-Path $Config
    if (Test-Path $resolved -PathType Container) {
      $packName = Split-Path -Leaf $resolved
    } else {
      $packName = [IO.Path]::GetFileNameWithoutExtension($resolved)
      if ($packName -eq 'hero') { $packName = Split-Path -Leaf (Split-Path -Parent $resolved) }
      $packName = $packName -replace '\.hero$', ''
    }
    $Out = Join-Path $root "mod\$packName"
  }

  $builderArgs = @('build', '--config', $Config, '--out', $Out)
  if ($Slot -gt 0) { $builderArgs += @('--slot', $Slot) }
  if ($NameId -gt 0) { $builderArgs += @('--name-id', $NameId) }
  if (![string]::IsNullOrWhiteSpace($Registry)) { $builderArgs += @('--registry', $Registry) }
  if (![string]::IsNullOrWhiteSpace($Game)) { $builderArgs += @('--game', $Game) }
  if (![string]::IsNullOrWhiteSpace($VanillaRegulation)) {
    $builderArgs += @('--vanilla-regulation', $VanillaRegulation)
  } elseif (Test-Path (Join-Path $root 'research\vanilla\regulation.bin')) {
    $builderArgs += @('--vanilla-regulation', (Join-Path $root 'research\vanilla\regulation.bin'))
  }
  if ($Languages.Count -gt 0) { $builderArgs += @('--langs', ($Languages -join ',')) }
  if ($NoMsg) { $builderArgs += '--no-msg' }
  if ($NoRuntime) { $builderArgs += '--no-runtime' }
  if ($NoStats) { $builderArgs += '--no-stats' }
  if ($StrictStats) { $builderArgs += '--strict-stats' }

  & $exe @builderArgs
  if ($LASTEXITCODE -ne 0) { throw "hero build failed with exit code $LASTEXITCODE" }

  if (-not $NoUi) {
    $uiArgs = @{ Out = $Out }
    if (![string]::IsNullOrWhiteSpace($Game)) { $uiArgs.Game = $Game }
    if ($RequireUi) { $uiArgs.RequireTools = $true }
    & (Join-Path $PSScriptRoot 'build-ui-overrides.ps1') @uiArgs
  }

  Write-Host "Package: $Out"
} finally {
  Pop-Location
}
