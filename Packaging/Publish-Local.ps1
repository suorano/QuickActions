[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) "publish"),

    [string] $CertificatePath,

    [string] $CertificatePassword = "",

    [string] $CertificateThumbprint
)

$ErrorActionPreference = "Stop"

$projectDirectory = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $projectDirectory "QuickActions.csproj"
$packageScript = Join-Path $PSScriptRoot "Build-ContextMenuPackage.ps1"
$resolvedOutput = [IO.Path]::GetFullPath($OutputDirectory)
$stagingDirectory = Join-Path ([IO.Path]::GetTempPath()) ("QuickActions.Publish." + [Guid]::NewGuid().ToString("N"))
$configPath = Join-Path $resolvedOutput "config.json"
$configHashBefore = $null

if (Test-Path -LiteralPath $configPath) {
    $configHashBefore = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
}

try {
    New-Item -ItemType Directory -Path $stagingDirectory | Out-Null
    New-Item -ItemType Directory -Path $resolvedOutput -Force | Out-Null

    & dotnet publish $projectPath `
        -c Release `
        -r win-x64 `
        --self-contained false `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -o $stagingDirectory
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet publish failed (exit code $LASTEXITCODE)."
    }

    Get-ChildItem -LiteralPath $stagingDirectory -Force | ForEach-Object {
        Copy-Item -LiteralPath $_.FullName -Destination $resolvedOutput -Recurse -Force
    }

    $packageArguments = @{
        OutputDirectory = $resolvedOutput
    }
    if (-not [string]::IsNullOrWhiteSpace($CertificatePath)) {
        $packageArguments.CertificatePath = $CertificatePath
        $packageArguments.CertificatePassword = $CertificatePassword
    }
    if (-not [string]::IsNullOrWhiteSpace($CertificateThumbprint)) {
        $packageArguments.CertificateThumbprint = $CertificateThumbprint
    }
    & $packageScript @packageArguments

    if ($null -ne $configHashBefore) {
        if (-not (Test-Path -LiteralPath $configPath)) {
            throw "Existing publish\config.json was removed unexpectedly."
        }
        $configHashAfter = (Get-FileHash -LiteralPath $configPath -Algorithm SHA256).Hash
        if ($configHashAfter -ne $configHashBefore) {
            throw "Existing publish\config.json changed unexpectedly."
        }
        Write-Host "Preserved existing config.json (SHA256: $configHashAfter)"
    }

    Write-Host "Local publish completed: $resolvedOutput"
}
finally {
    if (Test-Path -LiteralPath $stagingDirectory) {
        Remove-Item -LiteralPath $stagingDirectory -Recurse -Force
    }
}
