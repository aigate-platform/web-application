#requires -Version 7.4
param([switch]$Reset)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
Push-Location $PSScriptRoot
$oldOwner = $env:LK14_PASSWORD
$oldRuntime = $env:LK14_RUNTIME_PASSWORD
try {
    $tool = 'backend/tools/Gateway.QaSeed'
    $compose = @('compose', '-p', 'gateway-lk14', '-f', "$tool/compose.yaml")
    [void][IO.Directory]::CreateDirectory((Join-Path $PSScriptRoot '.secrets/lk14'))
    function Get-Lk14Password([string]$name) {
        $path = Join-Path $PSScriptRoot ".secrets/lk14/$name"
        if (-not (Test-Path -LiteralPath $path)) {
            $stream = [IO.File]::Open($path, 'CreateNew', 'Write', 'None')
            try { $stream.Write([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
            finally { $stream.Dispose() }
        }
        $bytes = [IO.File]::ReadAllBytes($path)
        if ($bytes.Length -ne 32) { throw "Invalid QA secret file: $name" }
        return [Convert]::ToHexString($bytes)
    }
    $env:LK14_PASSWORD = Get-Lk14Password 'owner'
    $env:LK14_RUNTIME_PASSWORD = Get-Lk14Password 'runtime'
    dotnet build "$tool/Gateway.QaSeed.csproj" --nologo
    if ($Reset) {
        # Only the dedicated QA project and its data volume are disposable.
        docker @compose down --volumes
    }
    docker @compose up -d --wait qa-postgres
    dotnet "$tool/bin/Debug/net10.0/Gateway.QaSeed.dll" 55414
}
finally {
    $env:LK14_PASSWORD = $oldOwner
    $env:LK14_RUNTIME_PASSWORD = $oldRuntime
    Pop-Location
}
