param([string]$OutputDirectory = (Join-Path $PSScriptRoot 'dist\app'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$output = (Resolve-Path -LiteralPath $OutputDirectory).Path
$sources = @('SurfaceFanProtocolV2.cs','SurfaceFanControlV2.cs','FanCeiling.cs','FanRequestBehavior.cs','AppUpdate.cs','UpdateTrust.cs','UpdateFlow.cs','UpdateHandoff.cs','SurfaceFanDiagnostics.cs','DesktopIntegration.cs','VisualControls.cs','ShellStyle.cs','AssemblyInfo.cs') | ForEach-Object { Join-Path $PSScriptRoot ('src\' + $_) }
& $compiler /nologo /target:winexe /platform:x64 ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\SurfaceFanControl.manifest')) ('/win32icon:' + (Join-Path $PSScriptRoot 'assets\surface-fan.ico')) ('/resource:' + (Join-Path $PSScriptRoot 'assets\surface-fan-256.png') + ',SurfaceFan.Mark.png') ('/out:' + (Join-Path $output 'SurfaceFanControl.exe')) /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Runtime.Serialization.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
& $compiler /nologo /target:winexe /platform:x64 ('/win32manifest:' + (Join-Path $PSScriptRoot 'src\SurfaceFanLauncher.manifest')) ('/win32icon:' + (Join-Path $PSScriptRoot 'assets\surface-fan.ico')) ('/out:' + (Join-Path $output 'SurfaceFan.exe')) /reference:System.Windows.Forms.dll /reference:Microsoft.CSharp.dll /reference:System.Runtime.Serialization.dll (Join-Path $PSScriptRoot 'src\DesktopIntegration.cs') (Join-Path $PSScriptRoot 'src\Launcher.cs') (Join-Path $PSScriptRoot 'src\AssemblyInfo.cs')
if ($LASTEXITCODE -ne 0) { throw 'Launcher compilation failed.' }
& $compiler /nologo /target:winexe /platform:x64 ('/win32icon:' + (Join-Path $PSScriptRoot 'assets\surface-fan.ico')) ('/out:' + (Join-Path $output 'SurfaceFanStartupCleanup.exe')) /reference:System.Windows.Forms.dll /reference:Microsoft.CSharp.dll /reference:System.Runtime.Serialization.dll (Join-Path $PSScriptRoot 'src\DesktopIntegration.cs') (Join-Path $PSScriptRoot 'src\StartupCleanup.cs') (Join-Path $PSScriptRoot 'src\AssemblyInfo.cs')
if ($LASTEXITCODE -ne 0) { throw 'Startup cleanup compilation failed.' }
& $compiler /nologo /target:winexe /platform:x64 ('/win32icon:' + (Join-Path $PSScriptRoot 'assets\surface-fan.ico')) ('/out:' + (Join-Path $output 'SurfaceFanUpdater.exe')) /reference:System.Windows.Forms.dll /reference:System.Runtime.Serialization.dll (Join-Path $PSScriptRoot 'src\UpdateRunner.cs') (Join-Path $PSScriptRoot 'src\AppUpdate.cs') (Join-Path $PSScriptRoot 'src\UpdateTrust.cs') (Join-Path $PSScriptRoot 'src\AssemblyInfo.cs')
if ($LASTEXITCODE -ne 0) { throw 'Updater compilation failed.' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'assets\surface-fan.ico') -Destination (Join-Path $output 'surface-fan.ico') -Force
if (Test-Path (Join-Path $PSScriptRoot 'README.md')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $output 'README.txt') -Force }
if (Test-Path (Join-Path $PSScriptRoot 'LICENSE')) { Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'LICENSE') -Destination (Join-Path $output 'LICENSE.txt') -Force }
Get-Item -LiteralPath (Join-Path $output 'SurfaceFanControl.exe')
