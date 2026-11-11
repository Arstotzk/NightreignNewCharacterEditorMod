param(
  [switch]$SkipCheatEngine,
  [switch]$SkipFrida
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$tools = Join-Path $root 'tools'
$dl = Join-Path $tools 'downloads'
New-Item -ItemType Directory -Force $dl | Out-Null
$log = Join-Path $tools 'install-re-tools.log'

function Log {
  param([string]$Message)
  $line = "[$(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')] $Message"
  Write-Host $line
  Add-Content -Path $log -Value $line
}

function Download {
  param([string]$Url, [string]$OutFile)
  if ((Test-Path $OutFile) -and ((Get-Item $OutFile).Length -gt 0)) {
    Log "already downloaded: $OutFile"
    return
  }
  Log "download: $Url"
  # Some systems cannot reach the certificate revocation server; --ssl-no-revoke
  # avoids CRYPT_E_REVOCATION_OFFLINE without disabling TLS validation.
  & curl.exe -L --ssl-no-revoke --fail --retry 3 --connect-timeout 30 --retry-delay 3 -o $OutFile $Url
  if ($LASTEXITCODE -ne 0) {
    Log "curl failed ($LASTEXITCODE), trying Invoke-WebRequest"
    Invoke-WebRequest -Uri $Url -OutFile $OutFile -UseBasicParsing -Headers @{ 'User-Agent' = 'Mozilla/5.0' }
  }
  if (-not (Test-Path $OutFile)) { throw "download failed: $Url" }
  Log "saved: $OutFile ($((Get-Item $OutFile).Length) bytes)"
}

function Get-GitHubAsset {
  param([string]$Repo, [scriptblock]$Filter)
  $release = Invoke-RestMethod "https://api.github.com/repos/$Repo/releases/latest" -Headers @{ 'User-Agent' = 'opencode' }
  $asset = $release.assets | Where-Object { & $Filter $_.name } | Select-Object -First 1
  if (-not $asset) { throw "no matching asset in $Repo release $($release.tag_name)" }
  return @{ Url = $asset.browser_download_url; Name = $asset.name }
}

function Expand-Zip {
  param([string]$Zip, [string]$Dest)
  New-Item -ItemType Directory -Force $Dest | Out-Null
  Expand-Archive -Path $Zip -DestinationPath $Dest -Force
}

try {
  Log "=== installing RE tools into $tools ==="

  # --- Ghidra ---
  try {
    $asset = Get-GitHubAsset -Repo 'NationalSecurityAgency/ghidra' -Filter { param($n) $n -like 'ghidra_*_PUBLIC_*.zip' }
    $zip = Join-Path $dl $asset.Name
    Download -Url $asset.Url -OutFile $zip
    if (-not (Test-Path (Join-Path $tools 'Ghidra'))) {
      Expand-Zip -Zip $zip -Dest (Join-Path $tools 'Ghidra')
    }
    Log "Ghidra: tools\Ghidra"
  } catch { Log "GHIDRA FAILED: $($_.Exception.Message)" }

  # --- JDK 25 (Ghidra 12.2 requires JDK 25+) ---
  try {
    $jdk = Invoke-RestMethod 'https://api.adoptium.net/v3/assets/latest/25/hotspot?architecture=x64&image_type=jdk&os=windows&vendor=eclipse' -Headers @{ 'User-Agent' = 'opencode' }
    $pkg = $jdk[0].binary.package
    $zip = Join-Path $dl $pkg.name
    Download -Url $pkg.link -OutFile $zip
    if (-not (Test-Path (Join-Path $tools 'JDK25'))) {
      Expand-Zip -Zip $zip -Dest (Join-Path $tools 'JDK25')
    }
    Log "JDK25: tools\JDK25"
  } catch { Log "JDK25 FAILED: $($_.Exception.Message)" }

  # --- x64dbg ---
  try {
    $asset = Get-GitHubAsset -Repo 'x64dbg/x64dbg' -Filter { param($n) $n -like 'snapshot_*.zip' -and $n -notlike 'symbols-*' }
    $zip = Join-Path $dl $asset.Name
    Download -Url $asset.Url -OutFile $zip
    if (-not (Test-Path (Join-Path $tools 'x64dbg'))) {
      Expand-Zip -Zip $zip -Dest (Join-Path $tools 'x64dbg')
    }
    Log "x64dbg: tools\x64dbg"
  } catch { Log "X64DBG FAILED: $($_.Exception.Message)" }

  # --- ReClass.NET ---
  try {
    $asset = Get-GitHubAsset -Repo 'ReClassNET/ReClass.NET' -Filter { param($n) $n -like '*.rar' -or $n -like '*.zip' }
    $arc = Join-Path $dl $asset.Name
    Download -Url $asset.Url -OutFile $arc
    $dest = Join-Path $tools 'ReClass.NET'
    if (-not (Test-Path $dest)) {
      New-Item -ItemType Directory -Force $dest | Out-Null
      if ($asset.Name -like '*.zip') { Expand-Zip -Zip $arc -Dest $dest }
      else {
        & tar.exe -xf $arc -C $dest
        if ($LASTEXITCODE -ne 0) { throw "tar could not extract $($asset.Name)" }
      }
    }
    Log "ReClass.NET: tools\ReClass.NET"
  } catch { Log "RECLASS FAILED: $($_.Exception.Message)" }

  # --- Nightreign Save Editor ---
  try {
    $asset = Get-GitHubAsset -Repo 'alfizari/Elden-Ring-Nightreign-Save-Editor' -Filter { param($n) $n -like '*WIN64_Onedir.zip' }
    $zip = Join-Path $dl $asset.Name
    Download -Url $asset.Url -OutFile $zip
    $dest = Join-Path $tools 'NightreignSaveEditor'
    if (-not (Test-Path $dest)) { Expand-Zip -Zip $zip -Dest $dest }
    Log "Nightreign Save Editor: tools\NightreignSaveEditor"
  } catch { Log "NIGHTREIGN SAVE EDITOR FAILED: $($_.Exception.Message)" }

  # --- DSLuaDecompiler (ER/NR HKS fork; built for .NET 7, run with DOTNET_ROLL_FORWARD=Major) ---
  try {
    $zip = Join-Path $dl 'DSLuaDecompiler-1.1.5.zip'
    Download -Url 'https://github.com/ElaDiDu/DSLuaDecompiler/releases/download/v1.1.5/DSLuaDecompiler.zip' -OutFile $zip
    $dest = Join-Path $tools 'DSLuaDecompiler'
    if (-not (Test-Path $dest)) { Expand-Zip -Zip $zip -Dest $dest }
    Log "DSLuaDecompiler: tools\DSLuaDecompiler"
  } catch { Log "DSLUADECOMPILER FAILED: $($_.Exception.Message)" }

  # --- DSAnimStudio (TAE / animation viewer) ---
  try {
    $zip = Join-Path $dl 'DSAS-V5-RC6.1.zip'
    Download -Url 'https://github.com/Meowmaritus/DSAnimStudio/releases/download/ver5.0-rc6.1/DSAS-V5-RC6.1.zip' -OutFile $zip
    $dest = Join-Path $tools 'DSAnimStudio'
    if (-not (Test-Path $dest)) { Expand-Zip -Zip $zip -Dest $dest }
    Log "DSAnimStudio: tools\DSAnimStudio"
  } catch { Log "DSANIMSTUDIO FAILED: $($_.Exception.Message)" }

  # --- Frida ---
  if (-not $SkipFrida) {
    try {
      Log "pip install frida-tools"
      & python -m pip install --user --upgrade frida-tools
      if ($LASTEXITCODE -ne 0) { throw "pip failed with exit code $LASTEXITCODE" }
      $candidate = Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Packages') -Directory -Filter 'PythonSoftwareFoundation.Python.3.12*' -ErrorAction SilentlyContinue |
        ForEach-Object { Join-Path $_.FullName 'LocalCache\local-packages\Python312\Scripts\frida.exe' } |
        Where-Object { Test-Path $_ } |
        Select-Object -First 1
      if (-not $candidate) {
        $scriptDir = (& python -c "import sysconfig; print(sysconfig.get_path('scripts'))").Trim()
        $candidate = Join-Path $scriptDir 'frida.exe'
      }
      if (Test-Path $candidate) {
        New-Item -ItemType Directory -Force (Join-Path $tools 'frida') | Out-Null
        Set-Content -Path (Join-Path $tools 'frida\frida-path.txt') -Value (Split-Path -Parent $candidate)
        Log "Frida: $candidate"
      } else {
        Log "Frida installed, but frida.exe was not found"
      }
    } catch { Log "FRIDA FAILED: $($_.Exception.Message)" }
  }

  # --- Cheat Engine (official installer, extracted without running it) ---
  if (-not $SkipCheatEngine) {
    try {
      $page = Invoke-WebRequest 'https://www.cheatengine.org/downloads.php' -UseBasicParsing -Headers @{ 'User-Agent' = 'Mozilla/5.0' }
      $match = [regex]::Match($page.Content, 'https://[^"'']+\.exe')
      if (-not $match.Success) { throw "could not find Cheat Engine installer link" }
      $installer = Join-Path $dl 'CheatEngine-installer.exe'
      Download -Url $match.Value -OutFile $installer

      $inno = Join-Path $tools 'innoextract'
      if (-not (Test-Path (Join-Path $inno 'innoextract.exe'))) {
        $asset = Get-GitHubAsset -Repo 'dscharrer/innoextract' -Filter { param($n) $n -like 'innoextract-*-windows.zip' }
        $zip = Join-Path $dl $asset.Name
        Download -Url $asset.Url -OutFile $zip
        Expand-Zip -Zip $zip -Dest $inno
      }
      $innoExe = Get-ChildItem $inno -Recurse -Filter 'innoextract.exe' | Select-Object -First 1
      if (-not $innoExe) { throw "innoextract.exe not found" }
      $ceDest = Join-Path $tools 'CheatEngine'
      if (Test-Path $ceDest) { Remove-Item $ceDest -Recurse -Force }
      New-Item -ItemType Directory -Force $ceDest | Out-Null
      & $innoExe.FullName -d $ceDest $installer
      if ($LASTEXITCODE -ne 0) { throw "innoextract failed with exit code $LASTEXITCODE" }
      Log "Cheat Engine: tools\CheatEngine"
    } catch { Log "CHEAT ENGINE FAILED: $($_.Exception.Message) (installer kept in tools\downloads)" }
  }

  Log "=== done ==="
} catch {
  Log "FATAL: $($_.Exception.Message)"
  throw
}
