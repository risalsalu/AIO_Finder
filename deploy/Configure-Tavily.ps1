param([string]$KeyFile = '.local-agent/deployment/tavily-api-key.txt', [switch]$ValidateOnly)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$key = $null
try {
    $lines = @([System.IO.File]::ReadAllLines((Resolve-Path -LiteralPath $KeyFile).Path) | Where-Object { -not [string]::IsNullOrWhiteSpace($_) -and -not $_.TrimStart().StartsWith('#') })
    if ($lines.Count -ne 1) { throw 'Replace the placeholder with one copied Tavily API key, on its own line. Key contents were not displayed.' }
    $key = $lines[0].Trim()
    if ($key -notmatch '^tvly-[A-Za-z0-9_-]{10,200}$') { throw 'Paste the Tavily API key only. Key contents were not displayed.' }
    if ($ValidateOnly) { Write-Host 'Tavily key format validated. No upload or server changes.'; return }
    scp -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes deploy/configure-tavily.py ubuntu@65.0.63.234:/home/ubuntu/configure-tavily.py
    if ($LASTEXITCODE -ne 0) { throw 'Could not upload provisioning helper.' }
    @{ apiKey = $key } | ConvertTo-Json -Compress | ssh -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes ubuntu@65.0.63.234 'sudo python3 /home/ubuntu/configure-tavily.py'
    if ($LASTEXITCODE -ne 0) { throw 'Tavily setup did not complete. No keys were displayed.' }
} finally { $key = $null; $lines = $null }
