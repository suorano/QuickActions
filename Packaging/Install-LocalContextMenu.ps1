[CmdletBinding()]
param(
    [string] $PublishDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) "publish"),

    [string] $ResultPath
)

$ErrorActionPreference = "Stop"

$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "This installer must be run as administrator."
}

$certificateScript = Join-Path $PSScriptRoot "New-DevelopmentCertificate.ps1"
$packageScript = Join-Path $PSScriptRoot "Build-ContextMenuPackage.ps1"
$resolvedPublish = [IO.Path]::GetFullPath($PublishDirectory)
$configPath = Join-Path $resolvedPublish "config.json"
$exePath = Join-Path $resolvedPublish "QuickActions.exe"
$packagePath = Join-Path $resolvedPublish "QuickActions.ContextMenu.msix"
$temporaryDirectory = Join-Path ([IO.Path]::GetTempPath()) ("QuickActions.Install." + [Guid]::NewGuid().ToString("N"))
$temporaryPassword = [Guid]::NewGuid().ToString("N") + [Guid]::NewGuid().ToString("N")
$configHashBefore = $null
$configHashAfter = $null
$newCertificate = $null
$registrationSucceeded = $false

if (-not (Test-Path -LiteralPath $exePath)) {
    throw "QuickActions.exe was not found: $exePath"
}

if (Test-Path -LiteralPath $configPath) {
    $configHashBefore = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
}
$existingThumbprints = @(Get-ChildItem Cert:\CurrentUser\My |
    Where-Object { $_.Subject -eq "CN=QuickActions" } |
    ForEach-Object Thumbprint)

try {
    New-Item -ItemType Directory -Path $temporaryDirectory | Out-Null

    & $certificateScript `
        -OutputDirectory $temporaryDirectory `
        -Password $temporaryPassword `
        -TrustForLocalMachine

    $newCertificate = Get-ChildItem Cert:\CurrentUser\My |
        Where-Object {
            $_.Subject -eq "CN=QuickActions" -and
            $_.Thumbprint -notin $existingThumbprints
        } |
        Sort-Object NotBefore -Descending |
        Select-Object -First 1
    if ($null -eq $newCertificate) {
        throw "The newly created QuickActions signing certificate could not be located."
    }

    & $packageScript `
        -OutputDirectory $resolvedPublish `
        -CertificateThumbprint $newCertificate.Thumbprint

    $signature = Get-AuthenticodeSignature -LiteralPath $packagePath
    if ($signature.Status -ne [System.Management.Automation.SignatureStatus]::Valid) {
        throw "The package signature is not trusted: $($signature.Status) $($signature.StatusMessage)"
    }

    Get-AppxPackage -Name "QuickActions.ContextMenu" |
        Remove-AppxPackage -ErrorAction Stop
    Add-AppxPackage -Path $packagePath -ExternalLocation $resolvedPublish -ErrorAction Stop

    $installedPackage = Get-AppxPackage -Name "QuickActions.ContextMenu"
    if ($null -eq $installedPackage -or $installedPackage.Status -ne "Ok") {
        throw "Windows did not report the QuickActions context-menu package as healthy."
    }

    $packageHash = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
    $stateKey = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\QuickActions")
    try {
        $stateKey.SetValue("ModernExternalPath", $resolvedPublish)
        $stateKey.SetValue("ModernPackageHash", $packageHash)
    }
    finally {
        $stateKey.Dispose()
    }

    $legacyPaths = @(
        "Registry::HKEY_CURRENT_USER\Software\Classes\Directory\shell\QuickActions",
        "Registry::HKEY_CURRENT_USER\Software\Classes\Directory\Background\shell\QuickActions",
        "Registry::HKEY_CURRENT_USER\Software\Classes\Drive\shell\QuickActions"
    )
    foreach ($legacyPath in $legacyPaths) {
        if (Test-Path -LiteralPath $legacyPath) {
            Remove-Item -LiteralPath $legacyPath -Recurse -Force
        }
    }

    $classesPath = "Registry::HKEY_CURRENT_USER\Software\Classes"
    Get-ChildItem -LiteralPath $classesPath | Where-Object {
        $_.PSChildName -eq "QuickActions.Cascade" -or
        $_.PSChildName.StartsWith("QuickActions.Cascade.", [StringComparison]::OrdinalIgnoreCase)
    } | Remove-Item -Recurse -Force

    if ($null -ne $configHashBefore) {
        if (-not (Test-Path -LiteralPath $configPath)) {
            throw "Existing publish\config.json was removed unexpectedly."
        }
        $configHashAfter = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
        if ($configHashAfter -ne $configHashBefore) {
            throw "Existing publish\config.json changed unexpectedly."
        }
    }

    $legacyKeyRemaining = $legacyPaths | Where-Object { Test-Path -LiteralPath $_ }
    if ($legacyKeyRemaining.Count -gt 0) {
        throw "Legacy context-menu entries remain after native package registration."
    }

    $registrationSucceeded = $true

    if (-not [string]::IsNullOrWhiteSpace($ResultPath)) {
        [ordered]@{
            Succeeded = $true
            Identity = [Security.Principal.WindowsIdentity]::GetCurrent().Name
            CertificateThumbprint = $newCertificate.Thumbprint
            CertificateSubject = $newCertificate.Subject
            CertificateTrustedStore = "LocalMachine\\TrustedPeople"
            PackageFullName = $installedPackage.PackageFullName
            PackageStatus = [string]$installedPackage.Status
            ExternalLocation = $resolvedPublish
            ConfigSha256 = $configHashAfter
            SignatureStatus = [string]$signature.Status
        } | ConvertTo-Json | Set-Content -LiteralPath $ResultPath -Encoding UTF8
    }
}
catch {
    if (-not [string]::IsNullOrWhiteSpace($ResultPath)) {
        [ordered]@{
            Succeeded = $false
            Identity = [Security.Principal.WindowsIdentity]::GetCurrent().Name
            Error = $_.Exception.Message
        } | ConvertTo-Json | Set-Content -LiteralPath $ResultPath -Encoding UTF8
    }
    throw
}
finally {
    $temporaryPassword = $null
    if (Test-Path -LiteralPath $temporaryDirectory) {
        Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
    }

    if (-not $registrationSucceeded -and $null -ne $newCertificate) {
        Get-AppxPackage -Name "QuickActions.ContextMenu" -ErrorAction SilentlyContinue |
            Remove-AppxPackage -ErrorAction SilentlyContinue
        Get-Item -LiteralPath ("Cert:\LocalMachine\TrustedPeople\" + $newCertificate.Thumbprint) -ErrorAction SilentlyContinue |
            Remove-Item -Force
        Get-Item -LiteralPath ("Cert:\CurrentUser\TrustedPeople\" + $newCertificate.Thumbprint) -ErrorAction SilentlyContinue |
            Remove-Item -Force
        Get-Item -LiteralPath ("Cert:\CurrentUser\My\" + $newCertificate.Thumbprint) -ErrorAction SilentlyContinue |
            Remove-Item -Force
    }
}
