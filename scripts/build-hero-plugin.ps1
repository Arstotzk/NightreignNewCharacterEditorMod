param(
  [string]$Out = "dist_plugin",
  [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  $manifest = Join-Path $root 'src\NrHeroSelectPlugin\Cargo.toml'
  $dll = & (Join-Path $PSScriptRoot 'build-native.ps1') -Manifest $manifest -NoBuild:$NoBuild
  $outDir = if (Test-Path $Out) { (Resolve-Path $Out).Path } else { Join-Path $root $Out }
  $nativeDir = Join-Path $outDir 'natives'
  New-Item -ItemType Directory -Force $nativeDir | Out-Null
  Copy-Item $dll (Join-Path $nativeDir 'hero_select.dll') -Force

  $profilePath = Join-Path $outDir 'profile.me3'
  if (-not (Test-Path $profilePath)) {
    @'
profileVersion = "v1"
start_online = false
savefile = "NR0000_hero_test.sl2"

[[supports]]
game = "nightreign"

[[packages]]
id = "nightreign-new-heroes"
path = "."

[[natives]]
path = "natives/hero_select.dll"
initializer = { function = "me3_init" }
'@ | Set-Content -Path $profilePath -Encoding UTF8
  } else {
    if (-not (Select-String -Path $profilePath -Pattern '^\s*savefile\s*=' -Quiet)) {
      $lines = Get-Content $profilePath
      $result = @()
      foreach ($line in $lines) {
        $result += $line
        if ($line -match '^\s*profileVersion\s*=') {
          $result += 'savefile = "NR0000_hero_test.sl2"'
        }
      }
      $result | Set-Content -Path $profilePath -Encoding UTF8
    }
    if (-not (Select-String -Path $profilePath -Pattern 'hero_select\.dll' -Quiet)) {
      Add-Content -Path $profilePath -Value @'

[[natives]]
path = "natives/hero_select.dll"
initializer = { function = "me3_init" }
'@
    }
  }

  Write-Host "Plugin: $(Join-Path $nativeDir 'hero_select.dll')"
  Write-Host "Profile: $profilePath"
  Write-Host "Run: tools\me3\bin\me3.exe launch -p `"$profilePath`""
} finally {
  Pop-Location
}
