$ErrorActionPreference = 'Stop'
Import-Module "$PSHOME\Modules\Microsoft.PowerShell.Utility\Microsoft.PowerShell.Utility.psd1"
$bin = Join-Path $PSScriptRoot '..\bin'
$exe = Join-Path $bin 'avifdec.exe'
$expected = 'A03664DDFFB9D847EB484AF6CEEFFCE96E03D641DA5C577D26662487DEE689F2'
if (!(Test-Path -LiteralPath $exe)) {
    $archive = Join-Path $bin 'libavif-1.4.2.zip'
    Invoke-WebRequest -UseBasicParsing -Uri 'https://github.com/AOMediaCodec/libavif/releases/download/v1.4.2/windows-artifacts.zip' -OutFile $archive
    if ((Get-FileHash $archive).Hash -ne 'CB2D9FEA43DCBAB1D0707E3B37EB7B08070AD2FB60A2C188C39EC12382C0484A') {
        throw 'Unexpected libavif archive hash'
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('avifdec.exe'), $exe)
    } finally {
        $zip.Dispose()
    }
}
if ((Get-FileHash $exe).Hash -ne $expected) { throw 'Unexpected avifdec.exe hash' }
