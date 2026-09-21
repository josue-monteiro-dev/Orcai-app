$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$envPath = Join-Path $root '.env'
if (Test-Path -LiteralPath $envPath) { Write-Host '.env já existe; valores preservados.'; exit 0 }
function New-RandomHex([int]$size) {
    $bytes = New-Object byte[] $size
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
}
$content = @(
    'POSTGRES_DB=orcai'
    'POSTGRES_USER=orcai'
    ('POSTGRES_PASSWORD=' + (New-RandomHex 24))
    ('JWT_KEY=' + (New-RandomHex 48))
) -join [Environment]::NewLine
[IO.File]::WriteAllText($envPath, $content, [Text.UTF8Encoding]::new($false))
Write-Host 'Configuração local criada. Execute: docker compose up --build'
