[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $OutputDirectory,

    [string] $CertificatePath,

    [string] $CertificatePassword = "",

    [string] $CertificateThumbprint
)

$ErrorActionPreference = "Stop"

$packagingDirectory = $PSScriptRoot
$manifestPath = Join-Path $packagingDirectory "AppxManifest.xml"
$resolvedOutput = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null

$sdkRoot = "${env:ProgramFiles(x86)}\Windows Kits\10\bin"
$sdkDirectory = Get-ChildItem -LiteralPath $sdkRoot -Directory |
    Where-Object { $_.Name -match '^\d+\.\d+\.\d+\.\d+$' } |
    Sort-Object { [version]$_.Name } -Descending |
    Select-Object -First 1
if (-not $sdkDirectory) {
    throw "Windows SDK was not found. Install the Windows 10/11 SDK first."
}

$makeAppx = Join-Path $sdkDirectory.FullName "x64\makeappx.exe"
$signTool = Join-Path $sdkDirectory.FullName "x64\signtool.exe"
if (-not (Test-Path -LiteralPath $makeAppx)) {
    throw "MakeAppx.exe was not found: $makeAppx"
}

$temporaryDirectory = Join-Path ([IO.Path]::GetTempPath()) ("QuickActions.Package." + [Guid]::NewGuid().ToString("N"))
$packagePath = Join-Path $resolvedOutput "QuickActions.ContextMenu.msix"
$publicCertificatePath = Join-Path $resolvedOutput "QuickActions.Local.cer"

try {
    New-Item -ItemType Directory -Path $temporaryDirectory | Out-Null
    Copy-Item -LiteralPath $manifestPath -Destination (Join-Path $temporaryDirectory "AppxManifest.xml")

    & $makeAppx pack /o /d $temporaryDirectory /nv /p $packagePath
    if ($LASTEXITCODE -ne 0) {
        throw "Failed to build the sparse MSIX package (exit code $LASTEXITCODE)."
    }

    if (-not [string]::IsNullOrWhiteSpace($CertificatePath) -and
        -not [string]::IsNullOrWhiteSpace($CertificateThumbprint)) {
        throw "Specify either CertificatePath or CertificateThumbprint, not both."
    }

    if ([string]::IsNullOrWhiteSpace($CertificatePath) -and
        [string]::IsNullOrWhiteSpace($CertificateThumbprint)) {
        if (Test-Path -LiteralPath $publicCertificatePath) {
            Remove-Item -LiteralPath $publicCertificatePath -Force
        }
        Write-Warning "The package is unsigned. It validates the manifest, but Windows will not install it."
        Write-Warning "For release, provide a trusted signing certificate whose Subject is CN=QuickActions."
    }
    else {
        if (-not (Test-Path -LiteralPath $signTool)) {
            throw "SignTool.exe was not found: $signTool"
        }
        if (-not [string]::IsNullOrWhiteSpace($CertificateThumbprint)) {
            & $signTool sign /fd SHA256 /sha1 $CertificateThumbprint /s My $packagePath
        }
        else {
            $resolvedCertificate = [IO.Path]::GetFullPath($CertificatePath)
            & $signTool sign /fd SHA256 /f $resolvedCertificate /p $CertificatePassword $packagePath
        }
        if ($LASTEXITCODE -ne 0) {
            throw "Failed to sign the MSIX package (exit code $LASTEXITCODE)."
        }

        $signature = Get-AuthenticodeSignature -LiteralPath $packagePath
        if ($null -eq $signature.SignerCertificate) {
            throw "The signed MSIX package did not expose its public signing certificate."
        }
        Export-Certificate `
            -Cert $signature.SignerCertificate `
            -FilePath $publicCertificatePath `
            -Force | Out-Null

        Write-Host "Built and signed: $packagePath"
        Write-Host "Exported public certificate: $publicCertificatePath"
    }
}
finally {
    if (Test-Path -LiteralPath $temporaryDirectory) {
        Remove-Item -LiteralPath $temporaryDirectory -Recurse -Force
    }
}
