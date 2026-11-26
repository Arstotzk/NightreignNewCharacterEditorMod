[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$BuiltPackage,
    [Parameter(Mandatory = $true)]
    [string]$RuntimeDll,
    [Parameter(Mandatory = $true)]
    [string]$Out
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$templates = Join-Path $root 'framework\install'
$source = (Resolve-Path -LiteralPath $BuiltPackage).Path
$runtime = (Resolve-Path -LiteralPath $RuntimeDll).Path
$output = [IO.Path]::GetFullPath($Out)
$assetDirs = 'action', 'chr', 'material', 'menu', 'msg', 'parts', 'sd', 'sfx'
$coreGuide = 'ADDING-A-CHARACTER-RU.txt'
$cuervoGuide = 'INSTALL-RU.txt'

foreach ($file in 'hero_relics.txt', 'regulation.bin') {
    if (-not (Test-Path -LiteralPath (Join-Path $source $file) -PathType Leaf)) { throw "Missing $file in $source" }
}
foreach ($dir in $assetDirs) {
    if (-not (Test-Path -LiteralPath (Join-Path $source $dir) -PathType Container)) { throw "Missing $dir in $source" }
}
if (Test-Path -LiteralPath $output) { throw "Choose a new output directory. Already exists: $output" }

$stage = Join-Path (Split-Path -Parent $output) ('.cuervo-install-' + [guid]::NewGuid())
$core = Join-Path $stage 'core'
$character = Join-Path $stage 'character'
$archives = Join-Path $stage 'archives'
$natives = Join-Path $core 'NightreignCharacterMod\natives'
$content = Join-Path $character 'CuervoCharacter'
$characters = Join-Path $core 'NightreignCharacterMod\characters'
New-Item -ItemType Directory -Path $natives, $characters, $content, $archives -Force | Out-Null

Copy-Item -LiteralPath $runtime -Destination (Join-Path $natives 'hero_select.dll')

foreach ($file in 'hero_relics.txt', 'regulation.bin') {
    Copy-Item -LiteralPath (Join-Path $source $file) -Destination $content
}
foreach ($dir in $assetDirs) {
    Copy-Item -LiteralPath (Join-Path $source $dir) -Destination $content -Recurse
}

Copy-Item -LiteralPath (Join-Path $templates $coreGuide) -Destination $core
Copy-Item -LiteralPath (Join-Path $templates $cuervoGuide) -Destination $character

Add-Type -AssemblyName System.IO.Compression.FileSystem
[IO.Compression.ZipFile]::CreateFromDirectory($core, (Join-Path $archives 'NightreignCharacterMod.zip'))
[IO.Compression.ZipFile]::CreateFromDirectory($character, (Join-Path $archives 'CuervoCharacter.zip'))
foreach ($file in $coreGuide, $cuervoGuide, 'NightreignCharacterMod.me3', 'NightreignCharacterMod-Seamless.me3', 'ADD-TO-PROFILE.txt') {
    Copy-Item -LiteralPath (Join-Path $templates $file) -Destination $archives
}
[IO.Directory]::Move($archives, $output)
$resolvedStage = (Resolve-Path -LiteralPath $stage).Path
if ($resolvedStage -eq $stage -and
    (Split-Path -Parent $resolvedStage) -eq (Split-Path -Parent $output)) {
    Remove-Item -LiteralPath $resolvedStage -Recurse -Force
}
Write-Host "Install archives: $output"
