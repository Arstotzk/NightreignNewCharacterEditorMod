param(
    [Parameter(Mandatory)][string]$EldenRingGame,
    [string]$NightreignGame = "${env:ProgramFiles(x86)}\Steam\steamapps\common\ELDEN RING NIGHTREIGN\Game"
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $EldenRingGame = (Resolve-Path -LiteralPath $EldenRingGame).Path
    $NightreignGame = (Resolve-Path -LiteralPath $NightreignGame).Path
    dotnet build src\NrArchiveTool\NrArchiveTool.csproj -c Release --nologo
    if ($LASTEXITCODE -ne 0) { throw 'NrArchiveTool build failed.' }
    $archive = Join-Path $root 'src\NrArchiveTool\bin\Release\net10.0\NrArchiveTool.exe'
    $work = Join-Path $root 'research\cuervo-face'
    $erParams = Join-Path $work 'er-params'
    dotnet run -c Release --project src\NrRegTool -- extract (Join-Path $EldenRingGame 'regulation.bin') $erParams
    if ($LASTEXITCODE -ne 0) { throw 'Failed to extract Elden Ring parameters.' }
    foreach ($part in 'fc_m_0000', 'fg_a_0152', 'fg_a_1500', 'hd_m_1450', 'bd_m_1450', 'am_m_2750') {
        & $archive extract (Join-Path $EldenRingGame 'Data0.bhd') (Join-Path $EldenRingGame 'Data0.bdt') $work "/parts/$part" --game er
        if ($LASTEXITCODE -ne 0) { throw "Failed to extract $part." }
    }
    $nrWork = Join-Path $work 'nr'
    foreach ($asset in '/parts/bd_m_5020.partsbnd.dcx', '/material/allmaterial.matbinbnd.dcx') {
        & $archive extract (Join-Path $NightreignGame 'data0.bhd') (Join-Path $NightreignGame 'data0.bdt') $nrWork $asset
        if ($LASTEXITCODE -ne 0) { throw "Failed to extract $asset." }
    }

    $generated = Join-Path $work 'generated'
    dotnet run -c Release --project src\NrCuervoFace -- (Join-Path $work 'parts') $erParams `
        (Join-Path $root 'tools\Smithbox\Assets\PARAM\ER\Defs') (Join-Path $nrWork 'parts\bd_m_5020.partsbnd.dcx') `
        (Join-Path $nrWork 'material\allmaterial.matbinbnd.dcx') $generated
    if ($LASTEXITCODE -ne 0) { throw 'Cuervo face build failed.' }

    $assets = Join-Path $root 'heroes\cuervo\assets'
    foreach ($entry in @(
        'parts\hd_m_1450.partsbnd.dcx', 'parts\hd_m_1450_l.partsbnd.dcx',
        'parts\bd_m_1450.partsbnd.dcx', 'parts\bd_m_1450_l.partsbnd.dcx',
        'material\P[Cuervo]_EnshaFace.matbin', 'material\P[Cuervo]_EnshaNeck.matbin',
        'material\P[Cuervo]_EnshaEyes.matbin', 'material\P[Cuervo]_EnshaArms.matbin'
    )) {
        Copy-Item -LiteralPath (Join-Path $generated $entry) -Destination (Join-Path $assets $entry)
    }
    foreach ($file in 'am_m_2750.partsbnd.dcx', 'am_m_2750_l.partsbnd.dcx') {
        $entry = "parts\$file"
        Copy-Item -LiteralPath (Join-Path $work $entry) -Destination (Join-Path $assets $entry)
    }
    Write-Host 'Ensha imported into heroes\cuervo\assets; normal builds will include it.'
} finally {
    Pop-Location
}
