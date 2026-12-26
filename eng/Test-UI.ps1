<#
.SYNOPSIS
    Builds the app and tests its real user interface.
.DESCRIPTION
    Needs Windows with a desktop. For about two minutes, windows open and close. The tests do not
    use the mouse or the keyboard, and they have their own data folder. An installed DeskDuck and
    its settings are not used or changed.
    The app is built with everything it needs, like in the installer. The Windows App Runtime does
    not have to be installed.
.EXAMPLE
    ./eng/Test-UI.ps1
#>
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$app = Join-Path $root 'artifacts/ui-tests'

function Assert-Success([string]$Step) {
    if ($LASTEXITCODE -ne 0) { throw "$Step failed (exit code $LASTEXITCODE)." }
}

Push-Location $root
try {
    if (Test-Path $app) { Remove-Item $app -Recurse -Force }

    dotnet publish src/DeskDuck.Desktop --configuration Release --runtime win-x64 --self-contained `
        -p:Platform=x64 -p:WindowsAppSDKSelfContained=true --output $app --nologo
    Assert-Success 'Building the app'

    $env:DESKDUCK_UI_TESTS = 'true'
    $env:DESKDUCK_UI_APP = Join-Path $app 'DeskDuck.exe'
    dotnet test tests/DeskDuck.UI.Tests --configuration Release --nologo --blame-hang-timeout 5m
    Assert-Success 'Testing the user interface'
}
finally {
    Remove-Item Env:DESKDUCK_UI_TESTS, Env:DESKDUCK_UI_APP -ErrorAction SilentlyContinue
    Pop-Location
}
