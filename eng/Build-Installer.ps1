<#
.SYNOPSIS
    Builds the installer for Windows.
.DESCRIPTION
    The installer contains the app, the "deskduck" command and everything they need. It is written
    to artifacts/installer, together with a file that contains its SHA-256 checksum.
    Nothing has to be installed for this. The compiler for the installer comes from NuGet.
.EXAMPLE
    ./eng/Build-Installer.ps1 -Version 1.0.0
.EXAMPLE
    ./eng/Build-Installer.ps1 -Version 1.0.0 -Platform ARM64
#>
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.]+)?$')]
    [string]$Version = '0.0.0-local',

    [ValidateSet('x64', 'ARM64')]
    [string]$Platform = 'x64',

    # Only for eng/Test-Installer.ps1: other names, so an installed DeskDuck is not touched.
    [hashtable]$TestSettings = @{}
)

$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$runtime = "win-$($Platform.ToLowerInvariant())"
$source = Join-Path $root "artifacts/installer-files/$Platform"
$output = Join-Path $root 'artifacts/installer'
$project = Join-Path $PSScriptRoot 'installer/InnoSetup.csproj'
$name = "DeskDuck-$Version-$($Platform.ToLowerInvariant())-setup"

function Assert-Success([string]$Step) {
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit code $LASTEXITCODE)." }
}

Push-Location $root
try {
    # Old files would become part of the installer.
    if (Test-Path $source) { Remove-Item $source -Recurse -Force }
    New-Item -ItemType Directory $output -Force | Out-Null

    dotnet publish src/DeskDuck.Desktop --configuration Release --runtime $runtime --self-contained `
        "-p:Platform=$Platform" -p:WindowsAppSDKSelfContained=true -p:DebugType=none `
        "-p:Version=$Version" --output (Join-Path $source 'app') --nologo
    Assert-Success 'Building the app'

    dotnet publish src/DeskDuck.Cli --configuration Release --runtime $runtime --self-contained `
        -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:DebugType=none `
        "-p:Version=$Version" --output (Join-Path $source 'cli') --nologo
    Assert-Success 'Building the command-line program'

    dotnet restore $project --nologo
    Assert-Success 'Downloading the installer compiler'
    $compiler = dotnet msbuild $project -getProperty:InnoSetupCompiler
    Assert-Success 'Finding the installer compiler'

    # The NuGet package does not come from the makers of Inno Setup, but its programs are signed by
    # them. Previously a changed package would have built the installer unnoticed.
    foreach ($file in Get-ChildItem (Split-Path $compiler -Parent) -File | Where-Object { $_.Extension -in '.exe', '.dll' }) {
        $signature = Get-AuthenticodeSignature $file.FullName
        if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch '(^|, )O=Pyrsys B\.V\.(,|$)') {
            throw "$($file.Name) is not signed by Pyrsys B.V., the maker of Inno Setup ($($signature.Status))."
        }
    }

    # Windows only accepts numbers as the file version, so "-beta.1" is left out there.
    $arguments = @(
        '/Qp',
        "/DAppVersion=$Version",
        "/DFileVersion=$($Version.Split('-')[0]).0",
        "/DArchitecture=$(if ($Platform -eq 'ARM64') { 'arm64' } else { 'x64compatible' })",
        "/DSourceDir=$source",
        "/DOutputDir=$output",
        "/DOutputName=$name")
    foreach ($setting in $TestSettings.Keys) { $arguments += "/D$setting=$($TestSettings[$setting])" }

    & $compiler @arguments (Join-Path $PSScriptRoot 'installer/DeskDuck.iss')
    Assert-Success 'Building the installer'

    $installer = Get-Item (Join-Path $output "$name.exe")
    $hash = (Get-FileHash $installer -Algorithm SHA256).Hash.ToLowerInvariant()
    Set-Content (Join-Path $output "$name.exe.sha256") "$hash  $($installer.Name)" -Encoding ascii
    Write-Host ('Created {0} ({1:N0} MB)' -f $installer.FullName, ($installer.Length / 1MB))
}
finally {
    Pop-Location
}
