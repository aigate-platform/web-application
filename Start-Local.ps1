#requires -Version 7.4
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Push-Location $PSScriptRoot
try {
    if (-not (Test-Path -LiteralPath .env)) {
        Copy-Item -LiteralPath .env.example -Destination .env
    }
    dotnet tool restore
    dotnet build backend/src/Gateway.Api/Gateway.Api.csproj
    docker compose up -d --wait postgres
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
