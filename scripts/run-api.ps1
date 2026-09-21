$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$values = @{}
Get-Content -LiteralPath (Join-Path $root '.env') | ForEach-Object {
    if ($_ -match '^([A-Z_]+)=(.*)$') { $values[$Matches[1]] = $Matches[2] }
}
$env:Jwt__Key = $values['JWT_KEY']
$env:ConnectionStrings__Database = 'Host=localhost;Port=5433;Database=' + $values['POSTGRES_DB'] + ';Username=' + $values['POSTGRES_USER'] + ';Password=' + $values['POSTGRES_PASSWORD']
Push-Location $root
try {
    dotnet tool restore
    if ($LASTEXITCODE -ne 0) { throw 'Falha ao restaurar ferramentas.' }
    dotnet ef database update --project backend/src/Orcai.Infrastructure --startup-project backend/src/Orcai.Api
    if ($LASTEXITCODE -ne 0) { throw 'Falha na migração. Verifique se o PostgreSQL está rodando.' }
    dotnet run --project backend/src/Orcai.Api
} finally { Pop-Location }
