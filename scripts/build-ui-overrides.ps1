param(
  [string]$Out = "dist",
  [string]$Game = "",
  [string]$WorkDir = "research\ui_build",
  [string]$Report = "",
  [switch]$KeepWork,
  [switch]$RequireTools
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  function Find-GameDir {
    if (![string]::IsNullOrWhiteSpace($Game)) {
      if (Test-Path (Join-Path $Game 'nightreign.exe')) { return (Resolve-Path $Game).Path }
      throw "not a Nightreign Game directory: $Game"
    }

    $envGame = $env:NIGHTREIGN_GAME_DIR
    if (![string]::IsNullOrWhiteSpace($envGame) -and (Test-Path (Join-Path $envGame 'nightreign.exe'))) {
      return (Resolve-Path $envGame).Path
    }

    $steam = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -Name SteamPath -ErrorAction SilentlyContinue).SteamPath
    if (![string]::IsNullOrWhiteSpace($steam)) {
      $candidates = @((Join-Path $steam 'steamapps\common\ELDEN RING NIGHTREIGN\Game'))
      $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
      if (Test-Path $vdf) {
        foreach ($line in Get-Content $vdf) {
          if ($line -match '"path"\s+"(.+?)"') {
            $lib = $Matches[1].Replace('\\', '\')
            $candidates += (Join-Path $lib 'steamapps\common\ELDEN RING NIGHTREIGN\Game')
          }
        }
      }
      foreach ($candidate in $candidates) {
        if (Test-Path (Join-Path $candidate 'nightreign.exe')) { return (Resolve-Path $candidate).Path }
      }
    }
    return $null
  }

  function Find-Java {
    if (![string]::IsNullOrWhiteSpace($env:JAVA_HOME)) {
      $candidate = Join-Path $env:JAVA_HOME 'bin\java.exe'
      if (Test-Path $candidate) { return $candidate }
    }
    $cmd = Get-Command java -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $portable = Get-ChildItem (Join-Path $root 'tools\jre') -Recurse -Filter java.exe -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($portable) { return $portable.FullName }
    return $null
  }

  function Find-FFDec {
    $candidate = Join-Path $root 'tools\FFDec\ffdec.jar'
    if (Test-Path $candidate) { return $candidate }
    return $null
  }

  $gameDir = Find-GameDir
  $java = Find-Java
  $ffdec = Find-FFDec
  $python = (Get-Command python -ErrorAction SilentlyContinue).Source
  $missing = @()
  if (-not $gameDir) { $missing += 'Nightreign game directory (pass -Game or set NIGHTREIGN_GAME_DIR)' }
  if (-not $java) { $missing += 'Java (set JAVA_HOME or put a JRE in tools/jre)' }
  if (-not $ffdec) { $missing += 'FFDec (tools/FFDec/ffdec.jar)' }
  if (-not $python) { $missing += 'Python (for scripts/gfx_add_row.py)' }

  if ($missing.Count -gt 0) {
    $message = "UI 3-row override skipped: missing $($missing -join '; ')"
    if ($RequireTools) { throw $message }
    Write-Warning $message
    return
  }

  $archiveTool = Join-Path $root 'src\NrArchiveTool\bin\Release\net10.0\NrArchiveTool.exe'
  if (!(Test-Path $archiveTool)) {
    dotnet build src\NrArchiveTool\NrArchiveTool.csproj -c Release --nologo | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "NrArchiveTool build failed with exit code $LASTEXITCODE" }
  }

  $work = if ([IO.Path]::IsPathRooted($WorkDir)) { $WorkDir } else { Join-Path $root $WorkDir }
  if (Test-Path $work) { Remove-Item $work -Recurse -Force }
  New-Item -ItemType Directory -Force $work | Out-Null

  $outDir = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }
  $outMenu = Join-Path $outDir 'menu'
  New-Item -ItemType Directory -Force $outMenu | Out-Null

  $files = @(
    @{ Name = '02_600_heroselect.gfx'; Sprites = '80,91'; ReadyOffset = 2080 },
    @{ Name = '02_810_trainingareaheroselect.gfx'; Sprites = '26' }
  )
  if ($Report) {
    $files += @{ Name = '02_302_archive_hero.gfx'; Codex = $true }
    if ((Get-Content -LiteralPath $Report -Raw | ConvertFrom-Json).BattleRecord) {
      $files += @{ Name = '02_301_archive_top.gfx'; BattleRecord = $true }
    }
  }

  $bhd = Join-Path $gameDir 'data0.bhd'
  $bdt = Join-Path $gameDir 'data0.bdt'
  foreach ($file in $files) {
    & $archiveTool extract $bhd $bdt $work "/menu/$($file.Name)" | Out-Null
    $source = Join-Path $work "menu\$($file.Name)"
    if (!(Test-Path $source)) { throw "extracted GFX not found: $source" }

    $xml = Join-Path $work "$($file.Name).xml"
    $xml3 = Join-Path $work "$($file.Name).3rows.xml"
    & $java -jar $ffdec -swf2xml $source $xml | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "FFDec failed to export $($file.Name)" }

    if ($file.Codex) {
      & $python (Join-Path $PSScriptRoot 'gfx_add_codex_heroes.py') $xml $xml3 --report $Report | Out-Host
    } elseif ($file.BattleRecord) {
      & $python (Join-Path $PSScriptRoot 'gfx_add_row.py') $xml $xml3 --battle-record | Out-Host
    } else {
      $rowArgs = @($xml, $xml3, '--sprites', $file.Sprites, '--from-row', '0', '--to-row', '2', '--y', '4160')
      if ($file.ReadyOffset) { $rowArgs += @('--ready-dy', $file.ReadyOffset) }
      & $python (Join-Path $PSScriptRoot 'gfx_add_row.py') @rowArgs | Out-Host
    }
    if ($LASTEXITCODE -ne 0) { throw "GFX patch failed for $($file.Name)" }

    $destination = Join-Path $outMenu $file.Name
    & $java -jar $ffdec -xml2swf $xml3 $destination | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "FFDec failed to import $($file.Name)" }

    $bytes = [IO.File]::ReadAllBytes($destination)
    $ascii = [Text.Encoding]::ASCII.GetString($bytes)
    if (-not $ascii.StartsWith('GFX+') -or
        ($file.BattleRecord -and -not $ascii.Contains("I10`0")) -or
        (-not ($file.Codex -or $file.BattleRecord) -and -not $ascii.Contains('Item_2_0'))) {
      throw "UI override validation failed: $destination"
    }
    Write-Host "UI: $destination"
  }

  if (-not $KeepWork) { Remove-Item $work -Recurse -Force }
} finally {
  Pop-Location
}
