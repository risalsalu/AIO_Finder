$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$geminiCredential = $env:GEMINI_API_KEY
if ([string]::IsNullOrWhiteSpace($geminiCredential)) {
    $secureCredential = Read-Host 'Enter Gemini API key (hidden; never paste it into chat)' -AsSecureString
    $geminiCredential = [System.Net.NetworkCredential]::new('', $secureCredential).Password
}
if ([string]::IsNullOrWhiteSpace($geminiCredential)) { throw 'No Gemini key supplied.' }
try {
    scp -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes deploy/configure-gemini.py ubuntu@65.0.63.234:/home/ubuntu/configure-gemini.py
    if ($LASTEXITCODE -ne 0) { throw 'Could not upload the provisioning helper.' }
    @{ apiKey = $geminiCredential } | ConvertTo-Json -Compress | ssh -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes ubuntu@65.0.63.234 'sudo python3 /home/ubuntu/configure-gemini.py'
    if ($LASTEXITCODE -ne 0) { throw 'Gemini credential provisioning failed.' }
} finally {
    $geminiCredential = $null
    $secureCredential = $null
}
