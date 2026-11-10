# Publishes the API and the site to Azure (rg-orcai-dev-c691).
#
#   1. Builds both images in the registry, tagged with -Tag (also baked in as APP_VERSION).
#   2. Applies pending migrations with your Entra login (az login). The API's own database user does not own the
#      tables, so the API never migrates at startup in Azure (Database__MigrateOnStartup=false).
#      Migrations must stay compatible with the version still running until the switch: add, do not rename or drop.
#   3. Switches the API, waits until /health/live reports the new version and /health/ready answers 200.
#      If it does not, puts the previous image back and stops.
#   4. Same for the site, checking /version.txt.
#
# Requires: az login, this machine's IP allowed in the PostgreSQL firewall, dotnet ef (dotnet tool install -g dotnet-ef).
param(
    [string]$Tag = (Get-Date -Format 'yyyyMMdd-HHmm'),
    [switch]$SkipMigrations,
    # Reuses images already built with this tag (for example, to resume a deploy that stopped after the build).
    [switch]$SkipBuild,
    [ValidateSet('all', 'api', 'web')][string]$Only = 'all'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$rg = 'rg-orcai-dev-c691'
$registry = 'crorcaidevc691'
$apiApp = 'app-orcai-dev-c691-api'
$webApp = 'app-orcai-dev-c691-web'
$apiUrl = 'https://app-orcai-dev-c691-api.azurewebsites.net'
$webUrl = 'https://app-orcai-dev-c691-web.azurewebsites.net'
$pgServer = 'pg-orcai-dev-c691.postgres.database.azure.com'
# Public OAuth client id, compiled into the site.
$googleClientId = '745237422731-0kmi5f4f63n3ifee06ckidb4t9b7ds0l.apps.googleusercontent.com'
$env:PYTHONUTF8 = '1'
$env:PYTHONIOENCODING = 'utf-8'

function Step($text) { Write-Host "`n==> $text" -ForegroundColor Cyan }

function Wait-Until([scriptblock]$check, [int]$minutes, [string]$what) {
    $deadline = (Get-Date).AddMinutes($minutes)
    while ((Get-Date) -lt $deadline) {
        try { if (& $check) { return $true } } catch { }
        Start-Sleep -Seconds 15
    }
    Write-Warning "$what não respondeu em $minutes minutos."
    return $false
}

function Switch-Image([string]$app, [string]$image, [scriptblock]$healthy, [string]$label) {
    $previous = (az webapp show -g $rg -n $app --query siteConfig.linuxFxVersion -o tsv) -replace '^DOCKER\|', ''
    Write-Host "Imagem atual: $previous"
    az webapp config container set -g $rg -n $app -o none --container-image-name $image
    az webapp restart -g $rg -n $app -o none
    if (Wait-Until $healthy 10 $label) { Write-Host "$label no ar com $image" -ForegroundColor Green; return }
    Write-Warning "Voltando $label para $previous."
    az webapp config container set -g $rg -n $app -o none --container-image-name $previous
    az webapp restart -g $rg -n $app -o none
    throw "$label não subiu com $image e voltou para $previous. Veja os logs: az webapp log download -g $rg -n $app"
}

az account show -o none 2>$null
if ($LASTEXITCODE -ne 0) { throw 'Entre com az login antes de continuar.' }

# A clean copy of the backend: Visual Studio and a running local API lock files under bin/ and obj/.
$work = Join-Path ([IO.Path]::GetTempPath()) "orcai-deploy-$Tag"
if (Test-Path $work) { Remove-Item -Recurse -Force $work }
robocopy (Join-Path $root 'backend') (Join-Path $work 'backend') /E /XD bin obj .vs TestResults /NFL /NDL /NJH /NJS /NP | Out-Null

$jobs = @()
if (-not $SkipBuild) { Step "Gerando imagens $Tag" }
if (-not $SkipBuild -and $Only -in 'all', 'api') {
    $jobs += Start-Job -Name api -ArgumentList (Join-Path $work 'backend'), $registry, $Tag -ScriptBlock {
        param($dir, $registry, $tag)
        Set-Location $dir
        az acr build -r $registry -t "orcai-api:$tag" --build-arg "APP_VERSION=$tag" . --no-logs -o tsv --query status 2>&1 | Select-Object -Last 1
    }
}
if (-not $SkipBuild -and $Only -in 'all', 'web') {
    $jobs += Start-Job -Name web -ArgumentList (Join-Path $root 'frontend'), $registry, $Tag, $googleClientId -ScriptBlock {
        param($dir, $registry, $tag, $clientId)
        Set-Location $dir
        az acr build -r $registry -t "orcai-web:$tag" --build-arg "APP_VERSION=$tag" --build-arg "GOOGLE_CLIENT_ID=$clientId" . --no-logs -o tsv --query status 2>&1 | Select-Object -Last 1
    }
}
if ($jobs) { $jobs | Wait-Job | Out-Null }
foreach ($job in $jobs) {
    $status = (Receive-Job $job) -join ' '
    Write-Host "$($job.Name): $status"
    if ($status -notmatch 'Succeeded') { throw "A imagem $($job.Name) não foi gerada: $status" }
}

if ($Only -in 'all', 'api' -and -not $SkipMigrations) {
    Step 'Aplicando migrações com o seu login'
    $user = az ad signed-in-user show --query userPrincipalName -o tsv
    $token = az account get-access-token --resource-type oss-rdbms --query accessToken -o tsv
    Push-Location (Join-Path $work 'backend')
    try {
        dotnet restore --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw 'Falha ao restaurar os pacotes do backend.' }
        dotnet ef database update -p src/Orcai.Infrastructure -s src/Orcai.Api `
            --connection "Host=$pgServer;Database=orcai;Username=$user;Password=$token;SSL Mode=Require;Options=-c role=orcai_owner"
        if ($LASTEXITCODE -ne 0) { throw 'Falha na migração. Confira se o seu IP está liberado no firewall do PostgreSQL.' }
    } finally { Pop-Location }
}

if ($Only -in 'all', 'api') {
    Step 'Trocando a API'
    Switch-Image $apiApp "$registry.azurecr.io/orcai-api:$Tag" {
        $live = Invoke-RestMethod "$apiUrl/health/live" -TimeoutSec 20
        $ready = Invoke-WebRequest "$apiUrl/health/ready" -TimeoutSec 20 -SkipHttpErrorCheck
        $live.version -eq $Tag -and $ready.StatusCode -eq 200
    } 'API'
}

if ($Only -in 'all', 'web') {
    Step 'Trocando o site'
    Switch-Image $webApp "$registry.azurecr.io/orcai-web:$Tag" {
        (Invoke-RestMethod "$webUrl/version.txt" -TimeoutSec 20).Trim() -eq $Tag
    } 'Site'
}

Remove-Item -Recurse -Force $work -ErrorAction SilentlyContinue
Step "Publicado: $Tag"
