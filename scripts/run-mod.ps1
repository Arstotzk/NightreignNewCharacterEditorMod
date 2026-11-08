param(
  [string]$Package = (Join-Path $PSScriptRoot '..\mod\files'),
  [switch]$Online
)
$ErrorActionPreference = 'Stop'
$me3 = Join-Path $PSScriptRoot '..\tools\me3\bin\me3.exe'
$Package = [IO.Path]::GetFullPath($Package)
$args = @('launch','-g','nightreign','--package',$Package)
if ($Online) { $args += '--online','true' }
Write-Host "me3 $($args -join ' ')"
& $me3 @args
