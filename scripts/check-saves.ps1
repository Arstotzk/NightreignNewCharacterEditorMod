param(
  [string]$SaveDir = "$env:APPDATA\Nightreign\76561198057471168",
  [switch]$Update
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$baselineFile = Join-Path $root 'baseline\saves.sha256'
$files = @('NR0000.sl2', 'NR0000_hero_test.sl2')

$game = Get-Process nightreign -ErrorAction SilentlyContinue
if ($game) {
  Write-Warning "nightreign is running (pid $($game.Id)); close it before the test"
}

$current = @{}
foreach ($f in $files) {
  $path = Join-Path $SaveDir $f
  if (-not (Test-Path $path)) { throw "save not found: $path" }
  $current[$f] = (Get-FileHash $path -Algorithm SHA256).Hash
}

if ($Update -or -not (Test-Path $baselineFile)) {
  New-Item -ItemType Directory -Force (Split-Path -Parent $baselineFile) | Out-Null
  $lines = foreach ($f in $files) { "$($current[$f])  $f" }
  Set-Content $baselineFile $lines -Encoding ascii
  Write-Host "baseline written: $baselineFile"
  exit 0
}

$expected = @{}
foreach ($line in Get-Content $baselineFile) {
  if ($line -match '^([0-9A-Fa-f]{64})\s+(\S+)') { $expected[$Matches[2]] = $Matches[1].ToUpper() }
}

$ok = $true
foreach ($f in $files) {
  $want = $expected[$f]
  $have = $current[$f]
  if ($want -eq $have) {
    Write-Host "OK    $f  $have"
  } else {
    Write-Host "DIFF  $f" -ForegroundColor Red
    Write-Host "      expected $want"
    Write-Host "      actual   $have"
    $ok = $false
  }
}
if (-not $ok) { exit 1 }
