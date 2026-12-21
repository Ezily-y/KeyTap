# Use -VerifyOnly locally. Public packaging requires a trusted code-signing certificate.
[CmdletBinding(DefaultParameterSetName='Publish')]
param(
    [Parameter(Mandatory,ParameterSetName='Verify')][switch]$VerifyOnly,
    [Parameter(Mandatory,ParameterSetName='Publish')][string]$CertificatePath,
    [Parameter(Mandatory,ParameterSetName='Publish')][uri]$TimestampServer
)
$ErrorActionPreference='Stop'
$source=Split-Path -Parent $PSScriptRoot
$bin=Join-Path $source 'bin'
$exe='轻连按键.exe'
$expected='F5CFC563D02D7BCD28A3AEFF0015D93E1FC80D3C6CF68F4BA23E4ECE81FCA346'
$files=@($exe,'vk\dfy_hid.exe','licenses\HIDMaestro-LICENSE.txt','licenses\HIDMaestro-THIRD-PARTY-NOTICES.txt','使用说明.txt')
foreach($name in $files) {
    if(!(Test-Path -LiteralPath (Join-Path $bin $name) -PathType Leaf)){throw "Missing release file $name"}
}
if((Get-FileHash -LiteralPath (Join-Path $bin 'vk\dfy_hid.exe')).Hash -ne $expected){throw 'Unexpected helper'}
if($VerifyOnly){Write-Output 'Release files and helper hash verified. No signing or public archive.';return}
if($CertificatePath -notmatch '^Cert:\\(CurrentUser|LocalMachine)\\My\\[0-9a-fA-F]{40}$'){throw 'Select a certificate from the Windows certificate store'}
$cert=Get-Item -LiteralPath $CertificatePath
if(!$cert.HasPrivateKey -or $cert.Subject -eq $cert.Issuer -or !$cert.Verify() -or
    $cert.EnhancedKeyUsageList.ObjectId.Value -notcontains '1.3.6.1.5.5.7.3.3'){throw 'A trusted code signing certificate is required'}
if(!$TimestampServer.IsAbsoluteUri -or $TimestampServer.Scheme -notin 'http','https'){throw 'Select the timestamp service provided by your CA'}
$out=Join-Path $bin ('release-'+[Guid]::NewGuid().ToString('N'))
$payload=Join-Path $out '轻连按键'
New-Item -ItemType Directory -Path $payload,(Join-Path $payload 'vk'),(Join-Path $payload 'licenses') | Out-Null
foreach($name in $files){
    Copy-Item -LiteralPath (Join-Path $bin $name) -Destination (Join-Path $payload $name)
}
function Set-ReleaseSignature([string]$file) {
    $sig=Set-AuthenticodeSignature -FilePath $file -Certificate $cert -HashAlgorithm SHA256 -TimestampServer $TimestampServer
    if($sig.Status -ne 'Valid' -or !$sig.TimeStamperCertificate -or $sig.SignerCertificate.Thumbprint -ne $cert.Thumbprint){throw 'Signature verification failed'}
}
Set-ReleaseSignature (Join-Path $payload $exe)
$cat=Join-Path $out 'release.cat'
New-FileCatalog -Path $payload -CatalogFilePath $cat -CatalogVersion 2.0 | Out-Null
Set-ReleaseSignature $cat
if((Test-FileCatalog -Path $payload -CatalogFilePath $cat).ToString() -ne 'Valid'){throw 'Catalog mismatch'}
if((Get-FileHash -LiteralPath (Join-Path $payload 'vk\dfy_hid.exe')).Hash -ne $expected){throw 'Helper changed'}
Compress-Archive -LiteralPath $payload,$cat -DestinationPath "$out.zip"
Get-FileHash -LiteralPath "$out.zip"
