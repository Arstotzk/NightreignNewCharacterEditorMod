param(
  [string]$Out = "dist_plugin",
  [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  $manifest = Join-Path $root 'src\NrHeroSelectPlugin\Cargo.toml'
  if (-not $NoBuild) {
    $cargo = (Get-Command cargo -ErrorAction SilentlyContinue).Source
    if (-not $cargo) {
      $cargo = Join-Path $env:USERPROFILE '.cargo\bin\cargo.exe'
    }
    if (-not (Test-Path $cargo)) {
      throw "cargo not found. Install Rust (GNU toolchain) first: https://rustup.rs"
    }

    # WinLibs/MinGW is needed by retour's libudis86-sys build script.
    $mingw = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages') `
      -Directory -Filter 'BrechtSanders.WinLibs*' -ErrorAction SilentlyContinue |
      ForEach-Object { Join-Path $_.FullName 'mingw64\bin' } |
      Where-Object { Test-Path (Join-Path $_ 'gcc.exe') } |
      Select-Object -First 1
    if (-not $mingw) {
      throw "MinGW gcc not found (WinLibs). Install with: winget install -e --id BrechtSanders.WinLibs.POSIX.UCRT"
    }

    $env:Path = "$($env:USERPROFILE)\.cargo\bin;$mingw;$env:Path"
    $env:CC = Join-Path $mingw 'gcc.exe'
    $env:CXX = Join-Path $mingw 'g++.exe'

    & $cargo build --release --manifest-path $manifest
    if ($LASTEXITCODE -ne 0) { throw "cargo build failed with exit code $LASTEXITCODE" }
  }

  $dll = Join-Path $root 'src\NrHeroSelectPlugin\target\release\nr_hero_select_plugin.dll'
  if (-not (Test-Path $dll)) { throw "plugin DLL not found: $dll" }

  $outDir = if (Test-Path $Out) { (Resolve-Path $Out).Path } else { Join-Path $root $Out }
  $nativeDir = Join-Path $outDir 'natives'
  New-Item -ItemType Directory -Force $nativeDir | Out-Null
  Copy-Item $dll (Join-Path $nativeDir 'hero_select.dll') -Force

  $profilePath = Join-Path $outDir 'profile.me3'
  if (-not (Test-Path $profilePath)) {
    @'
profileVersion = "v1"
savefile = "NR0000_hero_test.sl2"

[[supports]]
game = "nightreign"

[[package]]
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
