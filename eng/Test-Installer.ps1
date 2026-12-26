<#
.SYNOPSIS
    Builds the installer and tests installing, updating and uninstalling.
.DESCRIPTION
    Needs Windows with a desktop. It uses its own name, folder, data and registry keys. An
    installed DeskDuck, its settings and the real PATH are not used or changed.
.EXAMPLE
    ./eng/Test-Installer.ps1
#>
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$version = '0.0.1'
$appName = 'DeskDuck Installer Test'
$appId = '0F3A7C1E-5B9D-4E52-8C77-1C4D9E2B6A10'
$work = Join-Path ([IO.Path]::GetTempPath()) "deskduck-installer-$([Guid]::NewGuid().ToString('N'))"
$target = Join-Path $work 'App with spaces'
$data = Join-Path $work 'data'
$app = Join-Path $target 'DeskDuck.exe'
$command = Join-Path $target 'cli\deskduck.exe'

$testKey = 'Software\DeskDuck.Tests\Installer'
$uninstallKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{$appId}_is1"
$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) "$appName\$appName.lnk"
$oldPath = '%USERPROFILE%\bin;C:\Other Tools'

function Assert-That([bool]$Condition, [string]$Description) {
    if (-not $Condition) { throw "Failed: $Description" }
    Write-Host "OK: $Description"
}

function Wait-Until([scriptblock]$Condition, [string]$Description) {
    for ($i = 0; $i -lt 150 -and -not (& $Condition); $i++) { Start-Sleep -Milliseconds 200 }
    Assert-That (& $Condition) $Description
}

function Invoke-Program([string]$File, [string[]]$Arguments) {
    return (Start-Process $File -ArgumentList $Arguments -Wait -PassThru).ExitCode
}

# The value as it is stored, without replacing variables.
function Get-TestPath {
    $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey($testKey)
    try { return $key.GetValue('Path', '', 'DoNotExpandEnvironmentNames') } finally { $key.Dispose() }
}

function Start-App {
    $process = Start-Process $app -PassThru
    Wait-Until { & $command show 2>$null; $LASTEXITCODE -eq 0 } 'the installed app starts and can be reached'
    return $process
}

New-Item -ItemType Directory $work | Out-Null
$env:DESKDUCK_DATA_DIR = $data

# The same calculation as AppPaths.Create in the code.
$sha = [Security.Cryptography.SHA256]::Create()
$hash = $sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($data.ToUpperInvariant()))
$instanceName = 'DeskDuck-' + (($hash[0..5] | ForEach-Object { $_.ToString('X2') }) -join '')

$process = $null
try {
    & (Join-Path $PSScriptRoot 'Build-Installer.ps1') -Version $version -TestSettings @{
        AppName = $appName
        AppId = $appId
        InstanceName = $instanceName
        EnvironmentKey = $testKey
    } | Out-Null
    $installer = Join-Path $root "artifacts/installer/DeskDuck-$version-x64-setup.exe"

    $key = [Microsoft.Win32.Registry]::CurrentUser.CreateSubKey($testKey)
    $key.SetValue('Path', $oldPath, 'ExpandString')
    $key.Dispose()

    $silent = '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART'
    $install = $silent + "/DIR=`"$target`"", '/TASKS=addtopath', "/LOG=`"$work\install.log`""

    # First installation
    Assert-That ((Invoke-Program $installer $install) -eq 0) 'the installation succeeds'
    Assert-That ((Get-Item $app).VersionInfo.ProductVersion.StartsWith($version)) 'the app has the right version'
    Assert-That (Test-Path (Join-Path $target 'Assets\Characters\cat\idle.gif')) 'the characters are included'
    Assert-That (Test-Path $shortcut) 'the start menu contains the app'
    Assert-That ((Get-ItemProperty $uninstallKey).DisplayVersion -eq $version) 'Windows knows the app'
    Assert-That ((Get-TestPath) -eq "$oldPath;$target\cli") 'the command was added to the PATH'

    # Update while the app is running
    $process = Start-App
    & $command notify 'Test'
    Assert-That ($LASTEXITCODE -eq 0) 'the installed command works'
    Assert-That ((Invoke-Program $installer $install) -eq 0) 'an update succeeds while the app is running'
    Assert-That $process.HasExited 'the update has ended the app'
    Assert-That ((Get-TestPath) -eq "$oldPath;$target\cli") 'the PATH contains the command only once'

    # Uninstallation while the app is running
    $process = Start-App
    Invoke-Program (Join-Path $target 'unins000.exe') $silent | Out-Null

    # The uninstaller continues in a temporary copy, so it can also delete itself.
    Wait-Until { -not (Test-Path $target) } 'all files were removed'
    Wait-Until { -not (Test-Path $uninstallKey) } 'Windows does not know the app anymore'
    Assert-That $process.HasExited 'the uninstallation has ended the app'
    Assert-That (-not (Test-Path $shortcut)) 'the start menu entry was removed'
    Assert-That ((Get-TestPath) -eq $oldPath) 'the PATH is the same as before'
    Assert-That (Test-Path (Join-Path $data 'logs')) 'the data of the user still exists'

    Write-Host 'The installer works.'
}
catch {
    Get-Content (Join-Path $work 'install.log') -Tail 30 -ErrorAction SilentlyContinue | Out-Host
    throw
}
finally {
    if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force }
    if (Test-Path (Join-Path $target 'unins000.exe')) {
        Invoke-Program (Join-Path $target 'unins000.exe') ('/VERYSILENT', '/SUPPRESSMSGBOXES') | Out-Null
        Start-Sleep -Seconds 3
    }

    Remove-Item Env:DESKDUCK_DATA_DIR
    Remove-Item "HKCU:\$testKey" -Recurse -ErrorAction SilentlyContinue
    Remove-Item (Join-Path $root "artifacts/installer/DeskDuck-$version-x64-setup.exe*") -ErrorAction SilentlyContinue
    Remove-Item $work -Recurse -Force -ErrorAction SilentlyContinue
}
