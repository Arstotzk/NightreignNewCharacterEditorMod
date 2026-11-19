param(
    [ValidatePattern('^v[0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z]+(?:[.-][0-9A-Za-z]+)*)?$')]
    [string]$Version = 'v0.1.1-coop-test',
    [string]$Out
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$templates = Join-Path $root 'coop-test'
$coop = Join-Path $root 'other_mods\SeamlessCoop\SeamlessCoop'
$me3 = Join-Path $root 'tools\me3'
$releaseRoot = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $root 'release' }
$outDir = Join-Path $releaseRoot $Version

if (Test-Path -LiteralPath $outDir) {
    if (-not (Test-Path -LiteralPath $outDir -PathType Container) -or
        (Get-ChildItem -LiteralPath $outDir -Force | Select-Object -First 1)) {
        throw "Release already exists: $outDir. Move it aside or choose another -Version or -Out."
    }
}

foreach ($required in @(
        (Join-Path $coop 'nrsc.dll'), (Join-Path $coop 'nrsc_settings.ini'),
        (Join-Path $coop 'locale\english.json'), (Join-Path $coop 'crashpad\crashpad_handler.exe'),
        (Join-Path $me3 'bin\me3.exe'), (Join-Path $me3 'bin\me3-launcher.exe'),
        (Join-Path $me3 'bin\me3_mod_host.dll'))) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing input: $required" }
}

$stage = Join-Path $releaseRoot ('.coop-release-' + [guid]::NewGuid())
$install = Join-Path $stage 'NightreignCoopTest'
$myMod = Join-Path $install 'NightreignNewCharacterEditorMod'
$others = Join-Path $install 'OtherMods'
$me3Out = Join-Path $others 'me3'
$work = Join-Path $root ('build\coop-release-' + [guid]::NewGuid())
$heroes = Join-Path $work 'heroes'
$registry = Join-Path $work 'registry.json'
New-Item -ItemType Directory -Path $myMod, $me3Out, $heroes -Force | Out-Null
try {
    # Build fresh assets without the example pack; keep the developer edition intact.
    Get-ChildItem -LiteralPath (Join-Path $root 'heroes') |
        Where-Object { $_.Name -notin @('example', 'example.hero.json') } |
        Copy-Item -Destination $heroes -Recurse
    $devRegistry = Join-Path $root 'build\registry.json'
    if (Test-Path -LiteralPath $devRegistry -PathType Leaf) {
        Copy-Item -LiteralPath $devRegistry -Destination $registry
    }
    & (Join-Path $PSScriptRoot 'build-dist.ps1') -Out $myMod -Heroes $heroes -Registry $registry `
        -Report (Join-Path $work 'report.json') -UiWorkDir (Join-Path $work 'ui') -RequireUi
    # The builder also writes an offline profile and help; neither belongs in the install folder.
    Remove-Item -LiteralPath (Join-Path $myMod 'README.md'), (Join-Path $myMod 'profile.me3')
    & (Join-Path $PSScriptRoot 'build-hero-plugin.ps1') -Out $myMod
    # The existing plugin builder also writes an offline profile. Do not ship it.
    Remove-Item -LiteralPath (Join-Path $myMod 'profile.me3')

    Copy-Item -LiteralPath $coop -Destination $others -Recurse
    Copy-Item -LiteralPath (Join-Path $me3 'bin') -Destination $me3Out -Recurse
    foreach ($license in @('LICENSE-MIT', 'LICENSE-APACHE')) {
        Copy-Item -LiteralPath (Join-Path $me3 $license) -Destination $me3Out
    }
    $ini = Join-Path $others 'SeamlessCoop\nrsc_settings.ini'
    $text = [IO.File]::ReadAllText($ini)
    $ext = [regex]'(?m)^[ \t]*save_file_extension[ \t]*=[^\r\n]*'
    if ($ext.Matches($text).Count -ne 1) { throw "Expected one save_file_extension in $ini" }
    [IO.File]::WriteAllText($ini, $ext.Replace($text, 'save_file_extension = nrheroescoop'))

    foreach ($name in @('play-coop.bat', 'play-coop.ps1', 'coop.me3', 'me3.toml')) {
        Copy-Item -LiteralPath (Join-Path $templates $name) -Destination $install
    }
    Copy-Item -LiteralPath (Join-Path $templates 'README.md') -Destination $stage
    & (Join-Path $me3Out 'bin\me3.exe') --config-file (Join-Path $install 'me3.toml') profile show --file (Join-Path $install 'coop.me3')
    if ($LASTEXITCODE -ne 0) { throw 'me3 rejected the co-op profile.' }

    if (Test-Path -LiteralPath $outDir) { [IO.Directory]::Delete($outDir) }
    [IO.Directory]::Move($stage, $outDir)
    Write-Host "Co-op test release: $outDir"
} catch {
    Write-Warning "Packaging failed. Staging files: $stage"
    throw
}
