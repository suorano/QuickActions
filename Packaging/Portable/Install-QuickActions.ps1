[CmdletBinding()]
param(
    [switch] $NoPause
)

$ErrorActionPreference = "Stop"
$packageName = "QuickActions.ContextMenu"
$requiredDesktopRuntimeMajor = $null
$exitCode = 0

function Test-IsAdministrator {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]$identity
    return $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

function Test-DesktopRuntime {
    $dotnetPath = Join-Path $env:ProgramFiles "dotnet\dotnet.exe"
    if (-not (Test-Path -LiteralPath $dotnetPath)) { return $false }

    $runtimes = & $dotnetPath --list-runtimes 2>$null
    return $null -ne ($runtimes | Where-Object {
        $_ -match ("^Microsoft\.WindowsDesktop\.App\s+" + $requiredDesktopRuntimeMajor + "\.")
    } | Select-Object -First 1)
}

function Install-DesktopRuntime {
    $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
    if ($null -eq $winget) {
        $message = "The .NET {0} Desktop Runtime is missing and WinGet is unavailable. Install it from https://dotnet.microsoft.com/download/dotnet/{0}.0" -f $requiredDesktopRuntimeMajor
        throw $message
    }

    Write-Host "Installing the .NET $requiredDesktopRuntimeMajor Desktop Runtime through WinGet..."
    $arguments = @(
        "install",
        "--id", "Microsoft.DotNet.DesktopRuntime.$requiredDesktopRuntimeMajor",
        "--exact",
        "--source", "winget",
        "--accept-package-agreements",
        "--accept-source-agreements",
        "--silent",
        "--disable-interactivity"
    )
    $process = Start-Process -FilePath $winget.Source `
        -ArgumentList $arguments `
        -WindowStyle Hidden `
        -Wait `
        -PassThru
    if ($process.ExitCode -ne 0 -or -not (Test-DesktopRuntime)) {
        throw "The .NET $requiredDesktopRuntimeMajor Desktop Runtime installation failed (exit code $($process.ExitCode))."
    }
}

if (-not (Test-IsAdministrator)) {
    $powerShellPath = Join-Path $env:SystemRoot "System32\WindowsPowerShell\v1.0\powershell.exe"
    $arguments = @(
        "-NoLogo",
        "-NoProfile",
        "-ExecutionPolicy", "Bypass",
        "-File", ('"' + $MyInvocation.MyCommand.Path + '"')
    )
    if ($NoPause) { $arguments += "-NoPause" }

    try {
        $process = Start-Process -FilePath $powerShellPath `
            -Verb RunAs `
            -ArgumentList $arguments `
            -Wait `
            -PassThru
        exit $process.ExitCode
    }
    catch {
        Write-Host "Administrator approval was not granted. Installation was cancelled." -ForegroundColor Red
        exit 1
    }
}

try {
    $portableDirectory = [IO.Path]::GetFullPath($PSScriptRoot)
    $exePath = Join-Path $portableDirectory "QuickActions.exe"
    $configPath = Join-Path $portableDirectory "config.json"
    $packagePath = Join-Path $portableDirectory "QuickActions.ContextMenu.msix"
    $certificatePath = Join-Path $portableDirectory "QuickActions.Local.cer"
    $shellDirectory = Join-Path $portableDirectory "ShellExtension"
    $shellRuntimeConfigPath = Join-Path $shellDirectory "QuickActions.ShellExtension.runtimeconfig.json"
    $requiredFiles = @(
        $exePath,
        $packagePath,
        $certificatePath,
        (Join-Path $shellDirectory "QuickActions.ShellExtension.comhost.dll"),
        (Join-Path $shellDirectory "QuickActions.ShellExtension.dll"),
        $shellRuntimeConfigPath
    )

    if (-not [Environment]::Is64BitOperatingSystem) {
        throw "This portable build requires 64-bit Windows."
    }
    if ([Environment]::OSVersion.Version.Build -lt 22000) {
        throw "The native context menu requires Windows 11 build 22000 or later."
    }

    $missingFiles = @($requiredFiles | Where-Object { -not (Test-Path -LiteralPath $_) })
    if ($missingFiles.Count -gt 0) {
        throw "The portable directory is incomplete. Missing files:`n$($missingFiles -join "`n")"
    }

    $runtimeConfig = Get-Content -Raw -LiteralPath $shellRuntimeConfigPath | ConvertFrom-Json
    $requiredDesktopRuntimeMajor = ([version]$runtimeConfig.runtimeOptions.framework.version).Major
    if ($requiredDesktopRuntimeMajor -lt 1) {
        throw "The shell runtime configuration does not contain a valid framework version."
    }

    $configHashBefore = $null
    if (Test-Path -LiteralPath $configPath) {
        $configHashBefore = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
    }

    if (-not (Test-DesktopRuntime)) {
        Install-DesktopRuntime
    }

    $certificate = [Security.Cryptography.X509Certificates.X509Certificate2]::new($certificatePath)
    if ($certificate.Subject -ne "CN=QuickActions") {
        throw "The public certificate has an unexpected subject: $($certificate.Subject)"
    }

    $packageSignature = Get-AuthenticodeSignature -LiteralPath $packagePath
    if ($null -eq $packageSignature.SignerCertificate) {
        throw "QuickActions.ContextMenu.msix does not contain a signing certificate."
    }
    if ($packageSignature.SignerCertificate.Thumbprint -ne $certificate.Thumbprint) {
        throw "The public certificate does not match the package signature."
    }

    $trustedCertificatePath = "Cert:\LocalMachine\TrustedPeople\$($certificate.Thumbprint)"
    if (-not (Test-Path -LiteralPath $trustedCertificatePath)) {
        Import-Certificate -FilePath $certificatePath `
            -CertStoreLocation "Cert:\LocalMachine\TrustedPeople" | Out-Null
    }

    $trustedSignature = Get-AuthenticodeSignature -LiteralPath $packagePath
    if ($trustedSignature.Status -ne [Management.Automation.SignatureStatus]::Valid) {
        throw "Package signature validation failed: $($trustedSignature.StatusMessage)"
    }

    Get-AppxPackage -Name $packageName -ErrorAction SilentlyContinue |
        Remove-AppxPackage -ErrorAction Stop
    Add-AppxPackage -Path $packagePath `
        -ExternalLocation $portableDirectory `
        -ForceUpdateFromAnyVersion `
        -ErrorAction Stop

    $installedPackage = Get-AppxPackage -Name $packageName
    if ($null -eq $installedPackage -or $installedPackage.Status -ne "Ok") {
        throw "Windows did not report a healthy QuickActions context-menu registration."
    }

    $packageHash = (Get-FileHash -LiteralPath $packagePath -Algorithm SHA256).Hash
    $stateKey = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey("Software\QuickActions")
    try {
        $stateKey.SetValue("ModernExternalPath", $portableDirectory)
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
            throw "The existing config.json was removed unexpectedly."
        }
        $configHashAfter = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
        if ($configHashAfter -ne $configHashBefore) {
            throw "The existing config.json changed unexpectedly."
        }
    }

    Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class QuickActionsExplorerRefresh
{
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(uint eventId, uint flags, IntPtr item1, IntPtr item2);
}
"@
    [QuickActionsExplorerRefresh]::SHChangeNotify(0x08000000, 0, [IntPtr]::Zero, [IntPtr]::Zero)

    Write-Host ""
    Write-Host "QuickActions native context menu installed successfully." -ForegroundColor Green
    Write-Host "Portable directory: $portableDirectory"
    Write-Host "If you move this directory, run the first-use .cmd installer again."
}
catch {
    $exitCode = 1
    Write-Host ""
    Write-Host "Installation failed: $($_.Exception.Message)" -ForegroundColor Red
}
finally {
    if (-not $NoPause) {
        Write-Host ""
        Read-Host "Press Enter to close"
    }
}

exit $exitCode
