[CmdletBinding()]
param(
  [Parameter(Mandatory)] [string]$Manifest,
  [string]$Destination,
  [switch]$NoBuild
)
$ErrorActionPreference = 'Stop'
$manifestPath = (Resolve-Path -LiteralPath $Manifest).Path
$crate = Split-Path -Parent $manifestPath
$crateName = [regex]::Match((Get-Content -LiteralPath $manifestPath -Raw), '(?m)^name = "([^"]+)"').Groups[1].Value
if (-not $crateName) { throw "Missing Cargo package name: $manifestPath" }

if (-not $NoBuild) {
  $priorPath = $env:Path
  $priorCc = $env:CC
  $priorCxx = $env:CXX
  try {
    $gcc = Get-Command gcc -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $gcc -or -not (Test-Path -LiteralPath (Join-Path (Split-Path $gcc.Source) 'windres.exe'))) {
      $winGet = Join-Path $env:USERPROFILE 'AppData\Local\Microsoft\WinGet\Packages'
      $minGw = Get-ChildItem -LiteralPath $winGet -Directory -Filter 'BrechtSanders.WinLibs*' -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'mingw64\bin' } |
        Where-Object { Test-Path -LiteralPath (Join-Path $_ 'windres.exe') } |
        Select-Object -First 1
      if (-not $minGw) { throw 'MinGW with gcc and windres is required. Put its bin directory on PATH.' }
    } else {
      $minGw = Split-Path $gcc.Source
    }
    $env:Path = "$minGw;$priorPath"
    $env:CC = Join-Path $minGw 'gcc.exe'
    $env:CXX = Join-Path $minGw 'g++.exe'
    & cargo build --locked --release --target x86_64-pc-windows-gnu --target-dir (Join-Path $crate 'target') --manifest-path $manifestPath | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Cargo failed for $crateName (exit $LASTEXITCODE)" }
  } finally {
    $env:Path = $priorPath
    $env:CC = $priorCc
    $env:CXX = $priorCxx
  }
}

$dll = Join-Path $crate "target\x86_64-pc-windows-gnu\release\$crateName.dll"
if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw "Plugin DLL not found: $dll" }
if ($Destination) {
  New-Item -ItemType Directory -Force (Split-Path -Parent ([IO.Path]::GetFullPath($Destination))) | Out-Null
  Copy-Item -LiteralPath $dll -Destination $Destination -Force
} else {
  Write-Output $dll
}
