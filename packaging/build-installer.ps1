param(
    [Parameter(Mandatory = $true)] [string] $AppSource,
    [Parameter(Mandatory = $true)] [string] $OutputRoot,
    [string] $Version = '0.12.1',
    [string] $RepositoryUrl = 'https://github.com/HanChangHun/surface-fan-control',
    [string] $CompilerPath
)
$ErrorActionPreference = 'Stop'
if ($Version -notmatch '^\d+\.\d+\.\d+$') { throw 'Version must be major.minor.patch.' }
if (!$CompilerPath) {
    $candidatePaths = @(
        (Join-Path $PSScriptRoot 'inno-build-tools\ISCC.exe'),
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe')
    )
    $CompilerPath = $candidatePaths | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
    if (!$CompilerPath) {
        $compilerCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
        if ($compilerCommand) { $CompilerPath = $compilerCommand.Source }
    }
}
if (!$CompilerPath -or !(Test-Path -LiteralPath $CompilerPath)) { throw 'Install Inno Setup 6 or 7, or pass -CompilerPath.' }
$resolvedSource = (Resolve-Path -LiteralPath $AppSource).Path
foreach ($requiredFile in @('SurfaceFan.exe','SurfaceFanControl.exe','SurfaceFanStartupCleanup.exe','SurfaceFanUpdater.exe','surface-fan.ico','README.txt','LICENSE.txt')) {
    if (!(Test-Path -LiteralPath (Join-Path $resolvedSource $requiredFile))) { throw "Missing app payload: $requiredFile" }
}
New-Item -ItemType Directory -Path $OutputRoot -Force | Out-Null
$resolvedOutput = (Resolve-Path -LiteralPath $OutputRoot).Path
& $CompilerPath ('/DAppVersion=' + $Version) ('/DAppSource=' + $resolvedSource) ('/DOutputRoot=' + $resolvedOutput) ('/DRepositoryUrl=' + $RepositoryUrl) (Join-Path $PSScriptRoot 'SurfaceFan.iss')
if ($LASTEXITCODE -ne 0) { throw "Installer compilation failed: $LASTEXITCODE" }
$installerFile = Join-Path $resolvedOutput ('SurfaceFan-' + $Version + '-Setup-x64.exe')
Get-Item -LiteralPath $installerFile | Select-Object FullName,Length
Get-FileHash -LiteralPath $installerFile -Algorithm SHA256
