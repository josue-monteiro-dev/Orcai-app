$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$envPath = Join-Path $root '.env'
function New-RandomHex([int]$size) {
    $bytes = New-Object byte[] $size
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    return [BitConverter]::ToString($bytes).Replace('-', '').ToLowerInvariant()
}
if (Test-Path -LiteralPath $envPath) {
    # Existing values are kept; only settings added after this file was created are filled in.
    if (-not (Select-String -LiteralPath $envPath -Pattern '^API_PROXY_SECRET=' -Quiet)) {
        $existing = [IO.File]::ReadAllText($envPath)
        $separator = if ($existing.EndsWith("`n")) { '' } else { [Environment]::NewLine }
        [IO.File]::AppendAllText($envPath, $separator + 'API_PROXY_SECRET=' + (New-RandomHex 32) + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
        Write-Host '.env já existe; API_PROXY_SECRET adicionado e os demais valores preservados.'
    }
    else { Write-Host '.env já existe; valores preservados.' }
    exit 0
}
$content = @(
    'POSTGRES_DB=orcai'
    'POSTGRES_USER=orcai'
    ('POSTGRES_PASSWORD=' + (New-RandomHex 24))
    ('JWT_KEY=' + (New-RandomHex 48))
    ('API_PROXY_SECRET=' + (New-RandomHex 32))
) -join [Environment]::NewLine
[IO.File]::WriteAllText($envPath, $content, [Text.UTF8Encoding]::new($false))
Write-Host 'Configuração local criada. Execute: docker compose up --build'
