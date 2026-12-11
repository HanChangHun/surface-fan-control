$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$previewRoot = Join-Path $PSScriptRoot 'dist\preview'
New-Item -ItemType Directory -Path $previewRoot -Force | Out-Null
$previewManifest = Join-Path $previewRoot 'preview.manifest'
$manifestText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'src\SurfaceFanControl.manifest')).Replace('requireAdministrator','asInvoker')
[IO.File]::WriteAllText($previewManifest,$manifestText)
$previewExe = Join-Path $previewRoot 'SurfaceFan.Preview.exe'
$sources = @('SurfaceFanProtocolV2.cs','SurfaceFanControlV2.cs','FanCeiling.cs','FanRequestBehavior.cs','AppUpdate.cs','UpdateTrust.cs','UpdateFlow.cs','UpdateHandoff.cs','SurfaceFanDiagnostics.cs','DesktopIntegration.cs','VisualControls.cs','ShellStyle.cs','AssemblyInfo.cs') | ForEach-Object { Join-Path $PSScriptRoot ('src\' + $_) }
& $compiler /nologo /target:winexe /platform:x64 ('/win32manifest:' + $previewManifest) ('/win32icon:' + (Join-Path $PSScriptRoot 'assets\surface-fan.ico')) ('/resource:' + (Join-Path $PSScriptRoot 'assets\surface-fan-256.png') + ',SurfaceFan.Mark.png') ('/out:' + $previewExe) /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:Microsoft.CSharp.dll /reference:System.Runtime.Serialization.dll $sources
if ($LASTEXITCODE -ne 0) { throw 'Preview compilation failed.' }
$imagePath = Join-Path $previewRoot 'surface-fan.png'
$previewProcess = Start-Process -FilePath $previewExe -ArgumentList @('--render-preview',('"' + $imagePath + '"')) -WindowStyle Hidden -Wait -PassThru
if ($previewProcess.ExitCode -ne 0) { throw 'Preview rendering failed.' }
Get-Item -LiteralPath $imagePath
