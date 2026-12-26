<#
.SYNOPSIS
    Checks the Docker Compose files: the limits of the queue and the encrypted connection.
.DESCRIPTION
    Works with Windows PowerShell 5.1 and PowerShell 7, locally and in CI. Needs Docker.
    It uses its own project, container, ports and data, and removes them at the end. An existing
    broker and its settings in .env are not used or changed.
.EXAMPLE
    ./eng/Test-Broker.ps1
#>
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$deploy = Join-Path $root 'deploy/rabbitmq'
$work = Join-Path ([IO.Path]::GetTempPath()) "deskduck-broker-$([Guid]::NewGuid().ToString('N'))"
$certificates = Join-Path $work 'certificates'
$emptyFile = Join-Path $work 'empty.env'
$container = 'deskduck-test-rabbitmq'
$password = [Guid]::NewGuid().ToString('N')

$files = @(
    '-p', 'deskduck-test',
    '-f', (Join-Path $deploy 'docker-compose.yml'),
    '-f', (Join-Path $deploy 'docker-compose.tls.yml'))
$compose = @('compose', '--env-file', $emptyFile) + $files

function Assert-That([bool]$Condition, [string]$Description) {
    if (-not $Condition) { throw "Failed: $Description" }
    Write-Host "OK: $Description"
}

# Both commands also write expected texts to the error output. If that is redirected, Windows
# PowerShell would otherwise turn them into an exception.
function Invoke-Compose {
    $ErrorActionPreference = 'Continue'
    docker @compose @args
}

function Send-Message([hashtable]$Settings) {
    $ErrorActionPreference = 'Continue'
    $all = @{ Password = $password } + $Settings
    foreach ($name in $all.Keys) { Set-Item "Env:DESKDUCK_RabbitMQ__$name" $all[$name] }
    try {
        dotnet $cli notify 'Test' --rabbitmq | Out-Host
        return $LASTEXITCODE
    }
    finally {
        foreach ($name in $all.Keys) { Remove-Item "Env:DESKDUCK_RabbitMQ__$name" }
    }
}

New-Item -ItemType Directory $certificates -Force | Out-Null
New-Item -ItemType File $emptyFile | Out-Null
$variables = @{
    RABBITMQ_CONTAINER = $container
    RABBITMQ_PORT = '35672'
    RABBITMQ_TLS_PORT = '35671'
    RABBITMQ_MANAGEMENT_PORT = '45672'
    RABBITMQ_CERTIFICATES = $certificates
    DESKDUCK_DATA_DIR = (Join-Path $work 'data')
}
foreach ($name in $variables.Keys) { Set-Item "Env:$name" $variables[$name] }

Push-Location $root
try {
    dotnet build src/DeskDuck.Cli --configuration Release --nologo -v quiet
    Assert-That ($LASTEXITCODE -eq 0) 'the command-line program can be built'
    $cli = Join-Path $root 'src/DeskDuck.Cli/bin/Release/net11.0/deskduck.dll'

    dotnet run eng/new-broker-certificates.cs -- localhost "--output=$certificates"
    Assert-That ($LASTEXITCODE -eq 0) 'the certificates can be created'

    if ([Environment]::OSVersion.Platform -eq 'Unix') {
        $rights = stat -c '%a' (Join-Path $certificates 'server-key.pem')
        Assert-That ($rights -eq '600') 'only the owner can read the key of the server'
    }

    # There is no default password. Everybody knows the earlier one.
    Invoke-Compose config --quiet 2>$null
    Assert-That ($LASTEXITCODE -ne 0) 'a password of your own is needed'

    $example = @('compose', '--env-file', (Join-Path $deploy '.env.example')) + $files
    & { $ErrorActionPreference = 'Continue'; docker @example config --quiet 2>$null }
    Assert-That ($LASTEXITCODE -ne 0) 'the example settings need a password of your own as well'

    $env:RABBITMQ_PASSWORD = 'deskduck'
    Invoke-Compose up --detach --quiet-pull 2>$null | Out-Null
    Assert-That ($LASTEXITCODE -ne 0) 'the public password is refused'
    Invoke-Compose down --volumes 2>$null | Out-Null

    $env:RABBITMQ_PASSWORD = $password
    Invoke-Compose up --detach --quiet-pull
    Assert-That ($LASTEXITCODE -eq 0) 'the broker starts'

    $copy = docker exec $container stat -c '%U %a' /run/deskduck/server-key.pem
    Assert-That ($copy -eq 'rabbitmq 600') 'inside the container, only RabbitMQ can read the key'

    Invoke-Compose wait setup | Out-Null
    $policies = docker exec $container rabbitmqctl --quiet list_policies --formatter json | ConvertFrom-Json
    $policy = $policies | Where-Object { $_.name -eq 'deskduck-limits' }
    Assert-That ($null -ne $policy) 'the limits exist'

    Assert-That ((Send-Message @{ Port = '35672' }) -eq 0) 'a local connection works'

    $queues = docker exec $container rabbitmqctl --quiet list_queues name messages policy --formatter json | ConvertFrom-Json
    $queue = $queues | Where-Object { $_.name -eq 'deskduck.notifications' }
    Assert-That ($queue.messages -eq 1) 'the message is in the queue'
    Assert-That ($queue.policy -eq 'deskduck-limits') 'the limits apply to the queue'

    $tls = @{ Port = '35671'; UseTls = 'true' }
    $authority = Join-Path $certificates 'ca.pem'
    Assert-That ((Send-Message ($tls + @{ CaCertificateFile = $authority })) -eq 0) 'an encrypted connection works'
    Assert-That ((Send-Message $tls) -eq 2) 'an unknown certificate authority is refused'
    Assert-That ((Send-Message ($tls + @{ CaCertificateFile = $authority; HostName = '127.0.0.1' })) -eq 2) `
        'a certificate for another name is refused'

    Write-Host 'The Docker Compose files work.'
}
finally {
    if (-not $env:RABBITMQ_PASSWORD) { $env:RABBITMQ_PASSWORD = $password }
    Invoke-Compose down --volumes 2>$null
    foreach ($name in @($variables.Keys) + 'RABBITMQ_PASSWORD') { Remove-Item "Env:$name" -ErrorAction SilentlyContinue }
    Remove-Item $work -Recurse -Force
    Pop-Location
}
