param(
  [string]$Out = "mod\baseline",
  [string]$Game = "",
  [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  $common = @{
    Config = 'heroes\cuervo\hero.json'
    Out = $Out
    Slot = 11
    NameId = 288100
    Languages = @('en', 'ru')
    NoRuntime = $true
    NoStats = $true
    NoUi = $true
  }
  if (![string]::IsNullOrWhiteSpace($Game)) { $common.Game = $Game }
  if ($NoBuild) { $common.NoBuild = $true }

  & (Join-Path $PSScriptRoot 'build-hero.ps1') @common
  if ($LASTEXITCODE -ne 0) { throw "baseline build failed with exit code $LASTEXITCODE" }

  $exe = Join-Path $root 'src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe'
  & $exe verify --config $common.Config --package $Out --slot 11 --name-id 288100 --langs en,ru --no-stats
  if ($LASTEXITCODE -ne 0) { throw "baseline verification failed with exit code $LASTEXITCODE" }

  $package = Resolve-Path $Out
  $manifest = [ordered]@{
    schemaVersion = 1
    builtAt = (Get-Date).ToUniversalTime().ToString('o')
    description = 'Stage 0 baseline: hero slot 11 (Cuervo) + EN/RU name, cloned from Wylder.'
    config = 'heroes/cuervo/hero.json'
    slot = 11
    nameId = 288100
    package = $Out.Replace('\', '/')
    files = @()
  }

  Get-ChildItem $package -File -Recurse | Sort-Object FullName | ForEach-Object {
    $relative = $_.FullName.Substring($package.Path.Length).TrimStart('\', '/').Replace('\', '/')
    $manifest.files += [ordered]@{
      path = $relative
      size = $_.Length
      sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash
    }
  }

  $baselineDir = Join-Path $root 'baseline'
  New-Item -ItemType Directory -Force $baselineDir | Out-Null
  $manifestPath = Join-Path $baselineDir 'manifest.json'
  $manifest | ConvertTo-Json -Depth 6 | Set-Content -Path $manifestPath -Encoding utf8
  Write-Host "Baseline manifest: $manifestPath"
} finally {
  Pop-Location
}
