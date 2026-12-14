param([string]$KeysFile, [switch]$ValidateOnly)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
. (Join-Path $PSScriptRoot 'gemini-key-input.ps1')
Write-Host 'Adds authorized Gemini fallback keys using hidden prompts. Keys in the same Google project share quota.'
Write-Host 'This restarts the agent and queues contact checks for both company workspaces. It does not send messages or apply contact changes.'
$keyList = [System.Collections.Generic.List[string]]::new()
try {
    if (-not [string]::IsNullOrWhiteSpace($KeysFile)) {
        $keyFilePath = (Resolve-Path -LiteralPath $KeysFile).Path
        $fileLines = [System.IO.File]::ReadAllLines($keyFilePath)
        $lineNumber = 0
        foreach ($fileLine in $fileLines) {
            $lineNumber++
            if ([string]::IsNullOrWhiteSpace($fileLine) -or $fileLine.TrimStart().StartsWith('#')) { continue }
            $cleanKey = ConvertTo-GeminiKeyInput $fileLine
            if ([string]::IsNullOrWhiteSpace($cleanKey) -or $cleanKey -like 'PASTE_*') {
                throw "Line $lineNumber needs a valid key. Replace the placeholder with the copied API key; its contents were not displayed."
            }
            if (-not $keyList.Contains($cleanKey)) { $keyList.Add($cleanKey) }
        }
        if ($keyList.Count -gt 7) { throw 'Use at most seven distinct fallback keys.' }
        Write-Host "Loaded $($keyList.Count) keys from the local file. Key contents remain hidden."
    }
    while ([string]::IsNullOrWhiteSpace($KeysFile) -and $keyList.Count -lt 7) {
        $entryNumber = $keyList.Count + 1
        $secureKey = Read-Host "Enter fallback Gemini API key #$entryNumber (hidden; blank finishes)" -AsSecureString
        $plainKey = [System.Net.NetworkCredential]::new('', $secureKey).Password
        if ([string]::IsNullOrWhiteSpace($plainKey)) { break }
        $cleanKey = ConvertTo-GeminiKeyInput $plainKey
        if ([string]::IsNullOrWhiteSpace($cleanKey)) {
            Write-Host "Entry #$entryNumber has invalid formatting. Paste only the API key, not a URL, descriptive label, or masked asterisks. Re-enter this entry; earlier keys are retained." -ForegroundColor Yellow
            Write-Host (Get-GeminiKeyInputDiagnostic $plainKey) -ForegroundColor Yellow
            $plainKey = $null; $secureKey = $null
            continue
        }
        if ($keyList.Contains($cleanKey)) {
            Write-Host 'That key was already entered. It was not added twice.' -ForegroundColor Yellow
            continue
        }
        $keyList.Add($cleanKey)
        Write-Host "Accepted entry #$entryNumber locally. Key remains hidden."
    }
    if ($keyList.Count -eq 0) { throw 'No fallback keys provided.' }
    if ($ValidateOnly) {
        Write-Host "Validated $($keyList.Count) keys locally. No upload or server changes performed."
        return
    }
    scp -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes deploy/configure-gemini-fallbacks.py ubuntu@65.0.63.234:/home/ubuntu/configure-gemini-fallbacks.py
    if ($LASTEXITCODE -ne 0) { throw 'Could not upload the protected provisioning helper.' }
    @{ apiKeys = $keyList.ToArray() } | ConvertTo-Json -Compress | ssh -i .local-agent/deployment/lightsail_rsa -o BatchMode=yes -o UserKnownHostsFile=.local-agent/deployment/known_hosts -o StrictHostKeyChecking=yes ubuntu@65.0.63.234 'sudo python3 /home/ubuntu/configure-gemini-fallbacks.py'
    if ($LASTEXITCODE -ne 0) { throw 'Fallback key setup failed. No keys were printed.' }
} finally { $keyList.Clear(); $plainKey = $null; $secureKey = $null; $cleanKey = $null; $fileLines = $null; $fileLine = $null }
