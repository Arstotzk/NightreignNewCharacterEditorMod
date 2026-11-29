param(
  [string]$Out = "dist_plugin",
  [string]$Game = "C:\Program Files (x86)\Steam\steamapps\common\ELDEN RING NIGHTREIGN\Game",
  # Lua files appended (in name order) after the vanilla decompiled script.
  # Later global function definitions override the vanilla ones.
  [string]$Addons = "",
  # Text c0000.hks + common_define.hks used instead of the decompiled vanilla one
  # (MoreWeapons: adds the ER DLC weapon categories, e.g. backhand blade 58).
  [string]$Base = "",
  [switch]$Vanilla,
  [string]$AppendScript = ""
)
# Builds <Out>/action/script/c0000.hks as Lua source:
# vanilla c0000.hks (NR data0) -> DSLuaDecompiler -> + addons -> hks_fix.py
# (repairs decompiler output, checks Lua 5.1 syntax; needs `pip install lupa`).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
  $work = Join-Path $root 'build\hks'
  $bytecode = Join-Path $work 'action\script\c0000.hks'
  if (-not (Test-Path $bytecode)) {
    $tool = Join-Path $root 'src\NrArchiveTool\bin\Release\net10.0\NrArchiveTool.exe'
    if (-not (Test-Path -LiteralPath $tool -PathType Leaf)) {
      dotnet build src\NrArchiveTool\NrArchiveTool.csproj -c Release --nologo | Out-Host
      if ($LASTEXITCODE -ne 0) { throw "NrArchiveTool build failed with exit code $LASTEXITCODE" }
    }
    & $tool extract "$Game\data0.bhd" "$Game\data0.bdt" $work "/action/script/c0000.hks" | Out-Host
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $bytecode)) { throw "c0000.hks extract failed" }
  }

  $lua = Join-Path $work 'c0000.lua'
  $outDir = if ([IO.Path]::IsPathRooted($Out)) { $Out } else { Join-Path $root $Out }
  $dest = Join-Path $outDir 'action\script\c0000.hks'
  New-Item -ItemType Directory -Force (Split-Path $dest) | Out-Null
  if (-not $Vanilla -and $Base -and (Test-Path (Join-Path $Base 'c0000.hks'))) {
    $lua = Join-Path $Base 'c0000.hks'
    $commonDefine = Join-Path $Base 'common_define.hks'
    if (Test-Path -LiteralPath $commonDefine -PathType Leaf) {
      Copy-Item -LiteralPath $commonDefine -Destination (Split-Path $dest) -Force
    }
    Write-Host "HKS base: $Base"
  } elseif (-not (Test-Path $lua) -or (Get-Item $lua).LastWriteTime -lt (Get-Item $bytecode).LastWriteTime) {
    $dec = Join-Path $root 'tools\DSLuaDecompiler\DSLuaDecompiler.exe'
    if (-not (Test-Path $dec)) { throw "DSLuaDecompiler not found: $dec (see tools/RE_TOOLS.md)" }
    $env:DOTNET_ROLL_FORWARD = 'Major'   # built for .NET 7, runs on 8+
    & $dec $bytecode -o $lua | Out-Host
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $lua)) { throw "decompile failed" }
  }

  $text = [IO.File]::ReadAllText($lua)   # strips the BOM
  if (-not $Vanilla -and $Addons -and (Test-Path $Addons)) {
    foreach ($a in Get-ChildItem $Addons -Filter *.lua | Sort-Object Name) {
      $text += "`n-- ==== addon: $($a.Name) ====`n" + [IO.File]::ReadAllText($a.FullName)
      Write-Host "HKS addon: $($a.Name)"
    }
  }
  if ($AppendScript -and -not $Vanilla) {
    $text += [Environment]::NewLine + [IO.File]::ReadAllText((Resolve-Path -LiteralPath $AppendScript).Path)
  }
  $joined = Join-Path $work 'c0000.joined.lua'
  [IO.File]::WriteAllText($joined, $text, (New-Object Text.UTF8Encoding $false))
  & python (Join-Path $PSScriptRoot 'hks_fix.py') $joined $dest | Out-Host
  if ($LASTEXITCODE -ne 0) { throw "hks_fix.py failed" }
  Write-Host "HKS: $dest ($((Get-Item $dest).Length) bytes)"
} finally {
  Pop-Location
}
