param(
  [int]$NewHero = 11,
  [int]$FromHero = 1,
  [string]$Name = "hero$NewHero"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$defs = Join-Path $root 'tools\Smithbox\Assets\PARAM\NR\Defs'
$vanilla = Join-Path $root 'research\vanilla\regulation.bin'
$params = Join-Path $root 'research\sf\params'
$work = Join-Path $root 'research\sf\work'
$outDir = Join-Path $root "mod\$Name"
$out = Join-Path $outDir 'regulation.bin'
$paramTool = Join-Path $root 'src\NrParamTool\bin\Release\net10.0\NrParamTool.exe'
$regTool = Join-Path $root 'src\NrRegTool\bin\Release\net10.0\NrRegTool.exe'

if (!(Test-Path $vanilla)) { throw "vanilla regulation not found: $vanilla" }
if (!(Test-Path $params)) {
  & $regTool extract $vanilla $params
}
if (Test-Path $work) { Remove-Item $work -Recurse -Force }
Copy-Item $params $work -Recurse

& $paramTool clone-hero $work $defs --new-hero-id $NewHero --clone-from $FromHero
New-Item -ItemType Directory -Force $outDir | Out-Null
& $regTool apply $vanilla $work $out zstd
Write-Host "Built $out"
