param(
  [string]$Out = "dist",
  [string]$Registry = "build\registry.json",
  [string]$Heroes = "heroes",
  [string]$Game = "",
  [string]$VanillaRegulation = "",
  [string]$Report = "",
  [string]$UiWorkDir = "",
  [string[]]$Languages = @(),
  [switch]$NoStats,
  [switch]$StrictStats,
  [switch]$NoUi,
  [switch]$NoHks,
  [string]$HksAddons = "",
  [switch]$RequireUi,
  [switch]$NoBuild,
  # Mod whose player behavior/animations/HKS carry the ER DLC weapon categories
  # (Cuervo's Smithscript Cirque needs them). Empty = vanilla files.
  [string]$WeaponBase = "",
  [string]$MotionGraphDonor = "",
  [switch]$WithMoreWeapons
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  if ($WithMoreWeapons) {
    if (-not $WeaponBase) { throw "-WithMoreWeapons requires -WeaponBase" }
    $WeaponBase = (Resolve-Path -LiteralPath $WeaponBase).Path.TrimEnd('\', '/')
    $outPath = [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
    foreach ($file in 'regulation.bin', 'dll\custom_drop_fxrs.dll', 'dll\custom_drop_fxrs.yaml') {
      if (-not (Test-Path -LiteralPath (Join-Path $WeaponBase $file) -PathType Leaf)) {
        throw "Missing MoreWeapons file: $file"
      }
    }
    if ($outPath -eq $WeaponBase -or
        $outPath.StartsWith($WeaponBase + '\', [StringComparison]::OrdinalIgnoreCase) -or
        $WeaponBase.StartsWith($outPath + '\', [StringComparison]::OrdinalIgnoreCase)) {
      throw "The output and MoreWeapons source must be separate directories."
    }
  }
  if (-not $NoBuild) {
    dotnet build src\NrHeroBuilder\NrHeroBuilder.csproj -c Release --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "builder build failed with exit code $LASTEXITCODE" }
  }

  $exe = Join-Path $root 'src\NrHeroBuilder\bin\Release\net10.0\NrHeroBuilder.exe'
  if (!(Test-Path $exe)) { throw "builder not found: $exe (run without -NoBuild)" }

  $builderArgs = @('build', '--heroes', $Heroes, '--registry', $Registry, '--out', $Out)
  if ($Report) { $builderArgs += @('--report', $Report) }
  $artReport = if ($Report) { $Report } else { Join-Path $root 'build\report.json' }
  if (![string]::IsNullOrWhiteSpace($Game)) { $builderArgs += @('--game', $Game) }
  if (![string]::IsNullOrWhiteSpace($VanillaRegulation)) {
    $builderArgs += @('--vanilla-regulation', $VanillaRegulation)
  } elseif (Test-Path (Join-Path $root 'research\vanilla\regulation.bin')) {
    $builderArgs += @('--vanilla-regulation', (Join-Path $root 'research\vanilla\regulation.bin'))
  }
  if ($Languages.Count -gt 0) { $builderArgs += @('--langs', ($Languages -join ',')) }
  if ($NoStats) { $builderArgs += '--no-stats' }
  if ($StrictStats) { $builderArgs += '--strict-stats' }
  if ($WeaponBase) { $builderArgs += @('--anim-base', $WeaponBase) }
  if ($MotionGraphDonor) { $builderArgs += @('--motion-graph-donor', $MotionGraphDonor) }
  if ($WithMoreWeapons) { $builderArgs += @('--mod-base', $WeaponBase) }

  & $exe @builderArgs
  if ($LASTEXITCODE -ne 0) { throw "dist build failed with exit code $LASTEXITCODE" }

  $verifyArgs = @('verify', '--package', $Out, '--heroes', $Heroes, '--registry', $Registry)
  if ($Languages.Count -gt 0) { $verifyArgs += @('--langs', ($Languages -join ',')) }
  if ($NoStats) { $verifyArgs += '--no-stats' }
  & $exe @verifyArgs
  if ($LASTEXITCODE -ne 0) { throw "dist verification failed with exit code $LASTEXITCODE" }

  if ($WeaponBase) {
    if (-not (Test-Path $WeaponBase)) { throw "WeaponBase not found: $WeaponBase (pass -WeaponBase '' for vanilla files)" }
    $chr = Join-Path $Out 'chr'
    New-Item -ItemType Directory -Force $chr | Out-Null
    foreach ($f in 'c0000.behbnd.dcx', 'c0000.anibnd.dcx', 'c0000_a6x.anibnd.dcx') {
      # c0000.anibnd may already be built by the builder (animImport) on top of $WeaponBase.
      if (-not (Test-Path (Join-Path $chr $f))) { Copy-Item (Join-Path $WeaponBase "chr\$f") $chr }
    }
    # Weapon icons of the DLC weapons (iconId 12272 = Cirque).
    New-Item -ItemType Directory -Force (Join-Path $Out 'menu') | Out-Null
    Copy-Item (Join-Path $WeaponBase 'menu\21_common_dlc01_h.*') (Join-Path $Out 'menu')
    # c0000.chrbnd: player FLVER with the weapon dummy polys of the new categories
    # (without it the weapon floats where it was drawn and melee hits nothing).
    # sfx: DLC weapon effects (thrown Cirque trail).
    Copy-Item (Join-Path $WeaponBase 'chr\c0000.chrbnd.dcx') $chr
    New-Item -ItemType Directory -Force (Join-Path $Out 'sfx') | Out-Null
    Copy-Item (Join-Path $WeaponBase 'sfx\sfxbnd_commoneffects_dlc01.ffxbnd.dcx') (Join-Path $Out 'sfx')
    # sd: MW's cs_c4340.bnk carries the DLC weapon sounds (Cirque blade flight and hits).
    New-Item -ItemType Directory -Force (Join-Path $Out 'sd') | Out-Null
    Copy-Item (Join-Path $WeaponBase 'sd\cs_c4340.bnk') (Join-Path $Out 'sd')
    Write-Host "Weapon base: $WeaponBase (chr behavior + anims)"
  }

  if (-not $NoUi) {
    $uiArgs = @{ Out = $Out; Report = $artReport }
    if (![string]::IsNullOrWhiteSpace($Game)) { $uiArgs.Game = $Game }
    if ($UiWorkDir) { $uiArgs.WorkDir = $UiWorkDir }
    if ($RequireUi) { $uiArgs.RequireTools = $true }
    & (Join-Path $PSScriptRoot 'build-ui-overrides.ps1') @uiArgs

    $iconArgs = @('--report', $artReport, '--out', $Out)
    if ($WithMoreWeapons) { $iconArgs += @('--mod-base', $WeaponBase) }
    & python (Join-Path $PSScriptRoot 'build_hero_icons.py') @iconArgs
    if ($LASTEXITCODE -ne 0) { throw "hero icons failed with exit code $LASTEXITCODE" }

    $artArgs = @('--report', $artReport, '--out', $Out)
    if ($WeaponBase) { $artArgs += @('--weapon-base', $WeaponBase) }
    & python (Join-Path $PSScriptRoot 'build_hero_garb.py') @artArgs
    if ($LASTEXITCODE -ne 0) { throw "hero select and weapon Codex art failed with exit code $LASTEXITCODE" }
  }

  if (-not $NoHks -and $HksAddons) {
    $hksArgs = @{ Out = $Out; Addons = $HksAddons; Base = $(if ($WeaponBase) { Join-Path $WeaponBase 'action\script' } else { '' }) }
    if (![string]::IsNullOrWhiteSpace($Game)) { $hksArgs.Game = $Game }
    & (Join-Path $PSScriptRoot 'build-hks.ps1') @hksArgs
  }

  if ($WithMoreWeapons) {
    # Generated files already include the shared edits. Fill in the remaining
    # MoreWeapons models, sounds, icons, and native drop effects.
    foreach ($file in Get-ChildItem -LiteralPath $WeaponBase -Recurse -File) {
      $relative = $file.FullName.Substring($WeaponBase.Length + 1)
      $destination = Join-Path $Out $relative
      if (-not (Test-Path -LiteralPath $destination)) {
        New-Item -ItemType Directory -Force (Split-Path -Parent $destination) | Out-Null
        Copy-Item -LiteralPath $file.FullName -Destination $destination
      }
    }
    Add-Content -LiteralPath (Join-Path $Out 'profile.me3') -Value @'

[[natives]]
path = "dll/custom_drop_fxrs.dll"
'@
  }

  Write-Host "Dist: $Out"
} finally {
  Pop-Location
}
