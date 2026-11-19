param([switch]$BackupOnly)

$ErrorActionPreference = 'Stop'
$saveExtension = 'nrheroescoop'

function Save-FirstLaunchBackup([string]$SaveRoot, [string]$DataRoot) {
    $backup = Join-Path $DataRoot "backups\first-launch-$saveExtension"
    $receipt = Join-Path $backup 'backup-complete.txt'
    if (Test-Path -LiteralPath $receipt -PathType Leaf) {
        Write-Host "First-launch backup already exists: $backup"
        return
    }
    if (Test-Path -LiteralPath $backup) {
        throw "Incomplete backup at $backup. Move it aside before retrying."
    }

    # Publish the snapshot only after the copy succeeds. A failed copy never
    # leaves a completion marker that could let the next launch skip backup.
    $pending = Join-Path (Split-Path -Parent $backup) ('.pending-' + [guid]::NewGuid())
    New-Item -ItemType Directory -Path $pending -Force | Out-Null
    if (Test-Path -LiteralPath $SaveRoot -PathType Container) {
        $copy = Join-Path $pending 'Nightreign'
        & "$env:SystemRoot\System32\robocopy.exe" $SaveRoot $copy /E /XJ /R:0 /W:0 /NFL /NDL /NJH /NJS /NP
        if ($LASTEXITCODE -ge 8) {
            throw "Backup failed (robocopy exit $LASTEXITCODE). Incomplete copy: $pending"
        }
        $status = 'Copied'
    } elseif (Test-Path -LiteralPath $SaveRoot) {
        throw "Expected a save directory, found a file: $SaveRoot"
    } else {
        $status = 'No Nightreign save directory existed at first launch'
    }

    @("Status: $status", "Source: $SaveRoot", "Time: $([DateTimeOffset]::Now.ToString('o'))") |
        Set-Content -LiteralPath (Join-Path $pending 'backup-complete.txt') -Encoding UTF8
    [IO.Directory]::Move($pending, $backup)
    Write-Host "$status. Backup location: $backup"
}

function Get-ActiveSteamId {
    $steam = Get-ItemProperty -LiteralPath 'HKCU:\Software\Valve\Steam\ActiveProcess' `
        -Name ActiveUser -ErrorAction SilentlyContinue
    if (-not (Get-Process -Name steam -ErrorAction SilentlyContinue) -or -not $steam.ActiveUser) {
        throw 'Open Steam and sign in before launching co-op so the correct save can be selected.'
    }
    # The Steam registry stores the low 32 bits of the SteamID64.
    $account = [long]$steam.ActiveUser -band 4294967295L
    return (76561197960265728L + $account).ToString()
}

function Initialize-CoopSave([string]$SaveDir) {
    $target = Join-Path $SaveDir "NR0000.$saveExtension"
    if (Test-Path -LiteralPath $target -PathType Leaf) {
        Write-Host 'Existing co-op save will be used.'
        return
    }

    $source = Join-Path $SaveDir 'NR0000.sl2'
    if (Test-Path -LiteralPath "$target.bak" -PathType Leaf) {
        $source = "$target.bak"
    }
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) {
        Write-Host 'No vanilla save for the current Steam account. Co-op will start a new game.'
        return
    }
    if ((Get-Item -LiteralPath $source).Length -eq 0) {
        throw "Cannot use an empty save: $source"
    }

    $pending = Join-Path $SaveDir ('.nrheroescoop-import-' + [guid]::NewGuid() + '.tmp')
    try {
        [IO.File]::Copy($source, $pending, $false)
        if ((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath $pending).Hash) {
            throw 'Save verification failed; co-op was not started.'
        }
        # File.Move cannot overwrite a save created while the copy was running.
        [IO.File]::Move($pending, $target)
    } finally {
        if (Test-Path -LiteralPath $pending) { Remove-Item -LiteralPath $pending }
    }
    if ($source -eq "$target.bak") {
        Write-Host 'Restored the existing co-op backup.'
    } else {
        Write-Host 'Copied vanilla progress into the new co-op save. The original was not changed.'
    }
}

$lock = $null
$exitCode = 0
try {
    if (-not $env:APPDATA -or -not $env:LOCALAPPDATA) {
        throw 'APPDATA or LOCALAPPDATA is not set.'
    }
    if (Get-Process -Name nightreign -ErrorAction SilentlyContinue) {
        throw 'Close Nightreign before using the co-op launcher.'
    }

    if (-not $BackupOnly) {
        $gameExe = Join-Path (Split-Path -Parent $PSScriptRoot) 'nightreign.exe'
        if (-not (Test-Path -LiteralPath $gameExe -PathType Leaf)) {
            throw 'Copy the whole NightreignCoopTest folder into Nightreign\Game, next to nightreign.exe, then run play-coop.bat there.'
        }
        $version = [Diagnostics.FileVersionInfo]::GetVersionInfo($gameExe)
        $versionNumber = '{0}.{1}.{2}.{3}' -f $version.FileMajorPart, $version.FileMinorPart, $version.FileBuildPart, $version.FilePrivatePart
        if ($versionNumber -ne '1.3.3.0') {
            throw "Unsupported Nightreign executable version: $versionNumber. This release requires Nightreign 1.03.3."
        }
        $steamId = Get-ActiveSteamId
    }

    $data = Join-Path $env:LOCALAPPDATA 'NightreignNewCharacterEditorMod\coop-test'
    New-Item -ItemType Directory -Path $data -Force | Out-Null
    $lock = [IO.File]::Open((Join-Path $data 'launch.lock'), 'OpenOrCreate', 'ReadWrite', 'None')
    Save-FirstLaunchBackup (Join-Path $env:APPDATA 'Nightreign') $data

    if (-not $BackupOnly) {
        $me3 = Join-Path $PSScriptRoot 'OtherMods\me3\bin\me3.exe'
        $config = Join-Path $PSScriptRoot 'me3.toml'
        $profile = Join-Path $PSScriptRoot 'coop.me3'
        $ini = Join-Path $PSScriptRoot 'OtherMods\SeamlessCoop\nrsc_settings.ini'
        $mod = Join-Path $PSScriptRoot 'NightreignNewCharacterEditorMod'
        foreach ($file in @($me3, $config, $profile, $ini,
                (Join-Path $PSScriptRoot 'OtherMods\SeamlessCoop\nrsc.dll'),
                (Join-Path $mod 'natives\hero_select.dll'),
                (Join-Path $mod 'regulation.bin'))) {
            if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
                throw "Release file missing: $file"
            }
        }
        $setting = @(Select-String -LiteralPath $ini -Pattern '^\s*save_file_extension\s*=')
        if ($setting.Count -ne 1 -or $setting[0].Line -notmatch "^\s*save_file_extension\s*=\s*$saveExtension\s*$") {
            throw "Co-op test save extension must be $saveExtension in $ini"
        }

        Initialize-CoopSave (Join-Path $env:APPDATA "Nightreign\$steamId")
        $profileData = Join-Path $data "profiles\$steamId"
        New-Item -ItemType Directory -Path $profileData -Force | Out-Null
        $env:NR_HERO_RELICS_STATE = Join-Path $profileData 'hero_relics.state'
        & $me3 --config-file $config launch --profile $profile --exe $gameExe --online false
        if ($LASTEXITCODE -ne 0) {
            throw "me3 launch failed (exit $LASTEXITCODE)."
        }
    }
} catch {
    [Console]::Error.WriteLine($_.Exception.Message)
    $exitCode = 1
} finally {
    if ($lock) { $lock.Dispose() }
}
exit $exitCode
