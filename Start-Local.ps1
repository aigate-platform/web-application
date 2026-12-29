#requires -Version 7.4
param([switch]$InitPrimaryAdmin)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Push-Location $PSScriptRoot
try {
    if (-not (Test-Path -LiteralPath .env)) {
        Copy-Item -LiteralPath .env.example -Destination .env
    }
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '.secrets/dev'))
    foreach ($key in 'session', 'backend') {
        $path = Join-Path $PSScriptRoot ".secrets/dev/$key"
        if (-not (Test-Path -LiteralPath $path)) {
            $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
            try { $stream.Write([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
            finally { $stream.Dispose() }
        }
        if ((Get-Item -LiteralPath $path).Length -ne 32) { throw "Invalid local key file $path" }
    }
    dotnet tool restore
    dotnet build backend/src/Gateway.Api/Gateway.Api.csproj
    docker compose up -d --wait postgres redis
    # Never replay a nonempty stream by recreating a lost group at 0-0.
    $bootstrap = Get-Content -Raw -LiteralPath 'database/bootstrap-queue.lua'
    function Initialize-GatewayStream([string]$Stream, [string]$Group) {
        $result = docker compose exec -T redis redis-cli --raw EVAL $bootstrap 1 $Stream $Group
        if ($result -ne 'OK') { throw "Cannot initialize $Stream safely. Check the existing Redis stream and groups." }
    }
    Initialize-GatewayStream 'jobs:generation' 'routing-workers'
    Initialize-GatewayStream 'jobs:indexing' 'ml-workers'
    $postgres = (docker compose config --format json | ConvertFrom-Json).services.postgres.environment
    $address = docker compose port postgres 5432
    if ($address -notmatch '^127\.0\.0\.1:(\d+)$') { throw "Unexpected PostgreSQL address: $address" }

    $migration = @{
        Database__Host = '127.0.0.1'
        Database__Port = $Matches[1]
        Database__Name = $postgres.POSTGRES_DB
        GATEWAY_MIGRATION_USER = $postgres.POSTGRES_USER
        GATEWAY_MIGRATION_PASSWORD = $postgres.POSTGRES_PASSWORD
    }
    $previous = @{}
    try {
        foreach ($name in $migration.Keys) {
            $previous[$name] = [Environment]::GetEnvironmentVariable($name)
            [Environment]::SetEnvironmentVariable($name, $migration[$name])
        }
        dotnet ef database update --no-build --project backend/src/Gateway.DataAccess --startup-project backend/src/Gateway.Api
        if ($InitPrimaryAdmin) {
            dotnet backend/src/Gateway.Api/bin/Debug/net10.0/Gateway.Api.dll --init-primary-admin
        }
    }
    finally {
        foreach ($name in $previous.Keys) {
            [Environment]::SetEnvironmentVariable($name, $previous[$name])
        }
    }

    docker compose build backend
    docker compose run --rm --no-deps backend --seed-settings
    docker compose up -d --wait backend
    $url = 'http://' + (docker compose port backend 8080)
    Invoke-RestMethod "$url/health/ready" -RetryIntervalSec 1 -MaximumRetryCount 10
    Write-Host "$url/swagger"
}
finally {
    Pop-Location
}
