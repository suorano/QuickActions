[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory,

    [Parameter(Mandatory = $true)]
    [string] $Password,

    [switch] $TrustForCurrentUser,

    [switch] $TrustForLocalMachine
)

$ErrorActionPreference = "Stop"

if ($TrustForCurrentUser -and $TrustForLocalMachine) {
    throw "Choose either TrustForCurrentUser or TrustForLocalMachine, not both."
}

$resolvedOutput = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null
$securePassword = ConvertTo-SecureString -String $Password -AsPlainText -Force

$certificate = New-SelfSignedCertificate `
    -Type Custom `
    -Subject "CN=QuickActions" `
    -FriendlyName "QuickActions local package signing" `
    -CertStoreLocation "Cert:\CurrentUser\My" `
    -KeyAlgorithm RSA `
    -KeyLength 2048 `
    -HashAlgorithm SHA256 `
    -KeyUsage DigitalSignature `
    -TextExtension @("2.5.29.37={text}1.3.6.1.5.5.7.3.3", "2.5.29.19={text}") `
    -NotAfter (Get-Date).AddYears(3)

$pfxPath = Join-Path $resolvedOutput "QuickActions.Development.pfx"
$cerPath = Join-Path $resolvedOutput "QuickActions.Development.cer"
Export-PfxCertificate -Cert $certificate -FilePath $pfxPath -Password $securePassword | Out-Null
Export-Certificate -Cert $certificate -FilePath $cerPath | Out-Null

if ($TrustForLocalMachine) {
    Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null
    Write-Warning "The development certificate was added to LocalMachine\TrustedPeople for all users."
}
elseif ($TrustForCurrentUser) {
    Import-Certificate -FilePath $cerPath -CertStoreLocation "Cert:\CurrentUser\TrustedPeople" | Out-Null
    Write-Warning "The development certificate was added to CurrentUser\TrustedPeople."
}
else {
    Write-Warning "The certificate is not trusted yet. Import the .cer into LocalMachine\TrustedPeople before installing the package."
}

Write-Host "PFX: $pfxPath"
Write-Host "CER: $cerPath"
Write-Host "Thumbprint: $($certificate.Thumbprint)"
