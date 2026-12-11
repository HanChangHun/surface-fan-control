param(
    [Parameter(Mandatory=$true)][string]$Installer,
    [Parameter(Mandatory=$true)][string]$Version,
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '..\dist'),
    [string]$KeyPath = (Join-Path $env:LOCALAPPDATA 'SurfaceFanRelease\update-signing-key.xml'),
    [switch]$InitializeKey
)
$ErrorActionPreference='Stop'
if($Version -notmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$'){throw 'Invalid release version'}
$rsa=New-Object Security.Cryptography.RSACryptoServiceProvider 2048
$rsa.PersistKeyInCsp=$false
try {
    if(!(Test-Path -LiteralPath $KeyPath)) {
        if(!$InitializeKey){throw 'Update signing key is missing. Restore the existing key; do not rotate it accidentally.'}
        $keyDirectory=Split-Path -Parent $KeyPath
        New-Item -ItemType Directory -Path $keyDirectory -Force | Out-Null
        $security=New-Object Security.AccessControl.DirectorySecurity
        $security.SetAccessRuleProtection($true,$false)
        $sid=[Security.Principal.WindowsIdentity]::GetCurrent().User
        foreach($identity in @($sid,(New-Object Security.Principal.SecurityIdentifier 'S-1-5-18'),(New-Object Security.Principal.SecurityIdentifier 'S-1-5-32-544'))){
            $rule=New-Object Security.AccessControl.FileSystemAccessRule($identity,'FullControl','ContainerInherit,ObjectInherit','None','Allow')
            $security.AddAccessRule($rule)
        }
        Set-Acl -LiteralPath $keyDirectory -AclObject $security
        [IO.File]::WriteAllText($KeyPath,$rsa.ToXmlString($true))
    } else { $rsa.FromXmlString([IO.File]::ReadAllText($KeyPath)) }
    $publicKey=$rsa.ToXmlString($false)
    $trustPath=Join-Path $PSScriptRoot '..\src\UpdateTrust.cs'
    if($InitializeKey){
        if(Test-Path -LiteralPath $trustPath){throw 'Public trust anchor already exists; initialization refused.'}
        [IO.File]::WriteAllText($trustPath,('internal static class UpdateTrust { internal const string PublicKeyXml = @"'+$publicKey+'"; }'))
        Write-Output 'Update signing key initialized outside the repository; public trust anchor written.'
        return
    }
    if(!([IO.File]::ReadAllText($trustPath).Contains($publicKey))){throw 'Signing key does not match the embedded public key'}
    $setup=Get-Item -LiteralPath $Installer
    if($setup.Name -ne ('SurfaceFan-'+$Version+'-Setup-x64.exe')){throw 'Unexpected installer filename'}
    $manifest=[ordered]@{version=$Version;url=('https://github.com/HanChangHun/surface-fan-control/releases/download/v'+$Version+'/'+$setup.Name);sha256=(Get-FileHash -LiteralPath $setup.FullName).Hash.ToLowerInvariant();size=$setup.Length}
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
    $bytes=[Text.Encoding]::UTF8.GetBytes(($manifest|ConvertTo-Json -Compress))
    [IO.File]::WriteAllBytes((Join-Path $OutputDirectory 'update.json'),$bytes)
    $signature=$rsa.SignData($bytes,[Security.Cryptography.CryptoConfig]::MapNameToOID('SHA256'))
    [IO.File]::WriteAllBytes((Join-Path $OutputDirectory 'update.sig'),$signature)
    Write-Output 'Signed update.json and update.sig.'
} finally { $rsa.Dispose() }
