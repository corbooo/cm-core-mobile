#requires -Version 5.1

[CmdletBinding()]
param(
    [string]$KeyStore = (Join-Path $env:LOCALAPPDATA 'CMCore\Signing\cmcore.keystore'),
    [string]$KeyAlias = 'cmcore',
    [string]$AndroidSdkDirectory = (Join-Path $env:LOCALAPPDATA 'Android\Sdk'),
    [string]$JavaSdkDirectory = (Join-Path $env:LOCALAPPDATA 'Android\Jdk')
)

$ErrorActionPreference = 'Stop'

$project = Join-Path $PSScriptRoot 'CMCore.Mobile.csproj'
$apk = Join-Path $PSScriptRoot 'bin\Release\net10.0-android\publish\com.corbinm.cmcore-Signed.apk'

if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Project not found: $project"
}

if (-not (Test-Path -LiteralPath $KeyStore -PathType Leaf)) {
    throw "Signing keystore not found: $KeyStore. Restore your original release key; do not generate a replacement."
}

if (-not (Test-Path -LiteralPath $AndroidSdkDirectory -PathType Container)) {
    throw "Android SDK not found: $AndroidSdkDirectory"
}

if (-not (Test-Path -LiteralPath (Join-Path $JavaSdkDirectory 'bin\java.exe') -PathType Leaf)) {
    throw "Java SDK not found or incomplete: $JavaSdkDirectory"
}

Get-Command dotnet -CommandType Application -ErrorAction Stop | Out-Null

$KeyStore = (Resolve-Path -LiteralPath $KeyStore).Path
$AndroidSdkDirectory = (Resolve-Path -LiteralPath $AndroidSdkDirectory).Path
$JavaSdkDirectory = (Resolve-Path -LiteralPath $JavaSdkDirectory).Path

# Do not overwrite a pre-existing secret in the caller's environment.
if ($null -ne [Environment]::GetEnvironmentVariable('CMCORE_SIGNING_PASSWORD', 'Process')) {
    throw 'CMCORE_SIGNING_PASSWORD is already set. Remove that environment variable and rerun the script.'
}

[xml]$projectXml = Get-Content -LiteralPath $project -Raw
$version = $projectXml.Project.PropertyGroup.ApplicationDisplayVersion
$build = $projectXml.Project.PropertyGroup.ApplicationVersion

Write-Host "Publishing CM Core Mobile v$version (build $build)" -ForegroundColor Cyan
Write-Host "Signing with existing keystore: $KeyStore"
Write-Host 'This creates an APK only. It does not install or modify the app on a phone.'

$password = $null

try {
    $password = Read-Host 'Enter release signing password' -AsSecureString

    if ($password.Length -eq 0) {
        throw 'Signing password cannot be empty.'
    }

    # The SDK resolves env: references when signing the APK. The password
    # is not a command-line argument or written to a configuration file.
    $env:CMCORE_SIGNING_PASSWORD = [System.Net.NetworkCredential]::new('', $password).Password

    $publishArgs = @(
        'publish'
        $project
        '-f'
        'net10.0-android'
        '-c'
        'Release'
        "-p:AndroidSdkDirectory=$AndroidSdkDirectory"
        "-p:JavaSdkDirectory=$JavaSdkDirectory"
        '-p:AndroidPackageFormats=apk'
        '-p:AndroidKeyStore=true'
        "-p:AndroidSigningKeyStore=$KeyStore"
        "-p:AndroidSigningKeyAlias=$KeyAlias"
        '-p:AndroidSigningKeyPass=env:CMCORE_SIGNING_PASSWORD'
        '-p:AndroidSigningStorePass=env:CMCORE_SIGNING_PASSWORD'
    )

    & dotnet @publishArgs
    $exitCode = $LASTEXITCODE

    if ($exitCode -ne 0) {
        throw "Release publish failed (exit code $exitCode)."
    }

    if (-not (Test-Path -LiteralPath $apk -PathType Leaf)) {
        throw "Publish finished but the expected signed APK was not found: $apk"
    }
}
finally {
    Remove-Item Env:CMCORE_SIGNING_PASSWORD -ErrorAction SilentlyContinue

    if ($null -ne $password) {
        $password.Dispose()
    }
}

Write-Host ''
Write-Host 'Release APK ready:' -ForegroundColor Green
Write-Host $apk
