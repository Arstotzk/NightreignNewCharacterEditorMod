param(
    [Parameter(Mandatory = $true)]
    [string]$DuskbloodsNup,
    [string]$NightreignHiBinder = 'research\nr\chr\c0000_a00_hi.anibnd.dcx',
    [double]$Height = 16.8,
    [double]$Distance = 12.0,
    [switch]$ZeroRootMotion,
    [switch]$PoseProbe,
    [switch]$SkipBaseBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $donor = (Resolve-Path -LiteralPath $DuskbloodsNup).Path
    $hi = (Resolve-Path -LiteralPath $NightreignHiBinder).Path
    $base = Join-Path $root 'build\duskbloods-airjump-base'
    $out = Join-Path $root 'build\duskbloods-airjump'
    $work = Join-Path $root 'build\duskbloods-airjump-work'
    $patcher = 'src\NrCuervoAirJump'
    if (-not $SkipBaseBuild) {
        & "$PSScriptRoot\build-dist.ps1" -Out $base -Report 'build\duskbloods-airjump-report.json'
        & "$PSScriptRoot\build-hero-plugin.ps1" -Out $base
    }
    foreach ($file in @('profile.me3', 'natives\hero_select.dll', 'chr\c0000.anibnd.dcx', 'chr\c0000.behbnd.dcx')) {
        if (-not (Test-Path -LiteralPath (Join-Path $base $file))) { throw "Missing clean base: $file" }
    }

    & python "$PSScriptRoot\port_cuervo_airjump.py" $work --extract $donor
    if ($LASTEXITCODE -ne 0) { throw 'Duskbloods extraction failed' }
    & dotnet run --project $patcher -c Release -- unpack $work $base $hi
    if ($LASTEXITCODE -ne 0) { throw 'Binder extraction failed' }
    $culture = [Globalization.CultureInfo]::InvariantCulture
    $motionArgs = @('--height', $Height.ToString($culture), '--distance', $Distance.ToString($culture))
    if ($ZeroRootMotion) { $motionArgs += '--zero-root-motion' }
    if ($PoseProbe) { $motionArgs += '--pose-probe' }
    & python "$PSScriptRoot\port_cuervo_airjump.py" $work @motionArgs
    if ($LASTEXITCODE -ne 0) { throw 'HKX port failed' }
    & dotnet run --project $patcher -c Release --no-build -- pack $work $base $hi
    if ($LASTEXITCODE -ne 0) { throw 'Binder repack or round trip failed' }

    New-Item -ItemType Directory -Path $out -Force | Out-Null
    Get-ChildItem -LiteralPath $base | Copy-Item -Destination $out -Recurse -Force
    Copy-Item "$work\packed\*.dcx" (Join-Path $out 'chr') -Force
    Copy-Item "$work\packed\regulation.bin" $out -Force
    & "$PSScriptRoot\build-hks.ps1" -Out $out -CuervoDuskbloodsAirJump
    & "$PSScriptRoot\build-hero-plugin.ps1" -Out $out
    $profile = Join-Path $out 'profile.me3'
    $content = Get-Content -LiteralPath $profile -Raw
    if ($content -notmatch '(?m)^\s*savefile\s*=') { throw 'Base profile must have a separate savefile' }
    $content = $content -replace '(?m)^savefile\s*=\s*"[^"]+"', 'savefile = "NR0000_cuervo_airjump.sl2"'
    [IO.File]::WriteAllText($profile, $content, [Text.UTF8Encoding]::new($false))
    Write-Host "Test profile: $profile"
    Write-Host 'Launch: play-mod.bat'
} finally {
    Pop-Location
}
