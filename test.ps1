$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$testRoot = Join-Path $PSScriptRoot 'dist\tests'
New-Item -ItemType Directory -Path $testRoot -Force | Out-Null
$testExe = Join-Path $testRoot 'SurfaceFan.Tests.exe'
$sources = @('SurfaceFanProtocolV2.cs','SurfaceFanControlV2.cs','FanCeiling.cs','FanRequestBehavior.cs','AppUpdate.cs','UpdateTrust.cs','UpdateFlow.cs','UpdateHandoff.cs','SurfaceFanDiagnostics.cs','DesktopIntegration.cs','VisualControls.cs','ShellStyle.cs','AssemblyInfo.cs') | ForEach-Object { Join-Path $PSScriptRoot ('src\' + $_) }
& $compiler /nologo /target:exe /platform:x64 ('/out:' + $testExe) /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Runtime.Serialization.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
$report = Join-Path $testRoot 'self-test.txt'
& $testExe --self-test $report
if ($LASTEXITCODE -ne 0) { throw 'Self-tests failed.' }
Get-Content -LiteralPath $report
