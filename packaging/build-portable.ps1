param(
    [string] $AppSource = (Join-Path $PSScriptRoot '..\dist\app'),
    [string] $OutputRoot = (Join-Path $PSScriptRoot '..\dist'),
    [string] $Version = '0.12.2'
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must be major.minor.patch.' }
$source = (Resolve-Path -LiteralPath $AppSource).Path
# Package only the authored payload. An app run in the build directory may
# have left personal runtime diagnostics beside the executables.
$files = @('SurfaceFan.exe','SurfaceFanControl.exe','SurfaceFanStartupCleanup.exe','SurfaceFanUpdater.exe','surface-fan.ico','README.txt','LICENSE.txt') | ForEach-Object {
    $file = Join-Path $source $_
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw ('Missing payload: ' + $_) }
    $file
}
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
$archive = Join-Path (Resolve-Path -LiteralPath $OutputRoot).Path ('SurfaceFan-' + $Version + '-Portable-x64.zip')
Compress-Archive -LiteralPath $files -DestinationPath $archive -Force
Get-Item -LiteralPath $archive
