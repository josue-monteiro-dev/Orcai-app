# Runs the local API against the Azure database, signed in with your Entra user (az login).
# Requires: this machine's IP allowed in the server firewall.
# -Migrate applies pending migrations to the Azure database and exits; without it, nothing changes the schema.
param([switch]$Migrate)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$server = 'pg-orcai-dev-c691.postgres.database.azure.com'

$user = az ad signed-in-user show --query userPrincipalName -o tsv
if ($LASTEXITCODE -ne 0 -or -not $user) { throw 'Entre com az login antes de continuar.' }

$jwtKey = (Get-Content -LiteralPath (Join-Path $root '.env') | Where-Object { $_ -match '^JWT_KEY=' }) -replace '^JWT_KEY=', ''
if (-not $jwtKey) { throw 'JWT_KEY ausente no .env. Execute scripts/setup.ps1.' }

$env:Jwt__Key = $jwtKey
$env:ConnectionStrings__Database = "Host=$server;Database=orcai;Username=$user;SslMode=Require"
$env:Postgres__UseManagedIdentity = 'true'
$env:Frontend__Origin = 'http://localhost:5173'
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$env:ASPNETCORE_URLS = 'http://localhost:5080'
# Never changes the schema of the shared database by itself: migrations go through scripts/deploy.ps1 (or -Migrate).
$env:Database__MigrateOnStartup = if ($Migrate) { 'true' } else { 'false' }
# The agent worker stays off: this is a shared database and a local API must not answer real customers.
$env:WhatsApp__WorkerEnabled = 'false'

Push-Location $root
try {
    if ($Migrate) { dotnet run --project backend/src/Orcai.Api --no-launch-profile -- --migrate }
    else { dotnet run --project backend/src/Orcai.Api --no-launch-profile }
} finally { Pop-Location }
