param(
  [string]$Out = "dist",
  [string]$Registry = "build\registry.json",
  [string]$Heroes = "heroes",
  [string]$Game = "",
  [string]$VanillaRegulation = "",
  [string[]]$Languages = @(),
  [switch]$NoStats,
  [switch]$StrictStats,
  [switch]$NoUi,
  [switch]$NoHks,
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

  $builderArgs = @('build', '--heroes', $Heroes, '--registry', $Registry, '--out', $Out)
  if (![string]::IsNullOrWhiteSpace($Game)) { $builderArgs += @('--game', $Game) }
  if (![string]::IsNullOrWhiteSpace($VanillaRegulation)) {
    $builderArgs += @('--vanilla-regulation', $VanillaRegulation)
  } elseif (Test-Path (Join-Path $root 'research\vanilla\regulation.bin')) {
    $builderArgs += @('--vanilla-regulation', (Join-Path $root 'research\vanilla\regulation.bin'))
  }
  if ($Languages.Count -gt 0) { $builderArgs += @('--langs', ($Languages -join ',')) }
  if ($NoStats) { $builderArgs += '--no-stats' }
  if ($StrictStats) { $builderArgs += '--strict-stats' }

  & $exe @builderArgs
  if ($LASTEXITCODE -ne 0) { throw "dist build failed with exit code $LASTEXITCODE" }

  $verifyArgs = @('verify', '--package', $Out, '--heroes', $Heroes, '--registry', $Registry)
  if ($Languages.Count -gt 0) { $verifyArgs += @('--langs', ($Languages -join ',')) }
  if ($NoStats) { $verifyArgs += '--no-stats' }
  & $exe @verifyArgs
  if ($LASTEXITCODE -ne 0) { throw "dist verification failed with exit code $LASTEXITCODE" }

  if (-not $NoUi) {
    $uiArgs = @{ Out = $Out }
    if (![string]::IsNullOrWhiteSpace($Game)) { $uiArgs.Game = $Game }
    if ($RequireUi) { $uiArgs.RequireTools = $true }
    & (Join-Path $PSScriptRoot 'build-ui-overrides.ps1') @uiArgs

    & python (Join-Path $PSScriptRoot 'build_hero_icons.py') --report (Join-Path $root 'build\report.json') --out $Out
    if ($LASTEXITCODE -ne 0) { throw "hero icons failed with exit code $LASTEXITCODE" }
  }

  if (-not $NoHks) {
    $hksArgs = @{ Out = $Out }
    if (![string]::IsNullOrWhiteSpace($Game)) { $hksArgs.Game = $Game }
    & (Join-Path $PSScriptRoot 'build-hks.ps1') @hksArgs
  }

  Write-Host "Dist: $Out"
} finally {
  Pop-Location
}
