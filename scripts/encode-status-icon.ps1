param(
    [Parameter(Mandatory)][string]$Source,
    [Parameter(Mandatory)][string]$Destination
)

$ErrorActionPreference = 'Stop'
$smithbox = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/Smithbox'
[void][Reflection.Assembly]::LoadFrom((Join-Path $smithbox 'DirectXTexNet.dll'))
[DirectXTexNet.TexHelper]::LoadInstanceFrom((Join-Path $smithbox 'DirectXTexNetImpl.dll'))
$sourceImage = [DirectXTexNet.TexHelper]::Instance.LoadFromWICFile($Source, 0)
try {
    $compressed = $sourceImage.Compress(0, [DirectXTexNet.DXGI_FORMAT]::BC7_UNORM, 0, 0.5)
    try {
        $compressed.SaveToDDSFile(0, 0, $Destination)
    } finally {
        $compressed.Dispose()
    }
} finally {
    $sourceImage.Dispose()
}
