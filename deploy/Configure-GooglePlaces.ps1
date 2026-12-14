$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$placesCredential = $env:GOOGLE_PLACES_VERIFICATION_API_KEY
if ([string]::IsNullOrWhiteSpace($placesCredential)) {
    $placesSecureCredential = Read-Host 'Enter the Google Places API (New) key (hidden; do not paste into chat)' -AsSecureString
    $placesCredential = [System.Net.NetworkCredential]::new('', $placesSecureCredential).Password
}
if ([string]::IsNullOrWhiteSpace($placesCredential)) { throw 'No Google Places key supplied.' }
try {
    scp -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes deploy/configure-google-places.py ubuntu@65.0.63.234:/home/ubuntu/configure-google-places.py
    if ($LASTEXITCODE -ne 0) { throw 'Could not upload the Google Places setup helper.' }
    @{ apiKey = $placesCredential } | ConvertTo-Json -Compress | ssh -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes ubuntu@65.0.63.234 'sudo python3 /home/ubuntu/configure-google-places.py'
    if ($LASTEXITCODE -ne 0) { throw 'Google Places setup did not complete. Read the safe diagnostic above; the key was not displayed.' }
} finally {
    $placesCredential = $null
    $placesSecureCredential = $null
}
