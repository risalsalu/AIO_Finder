$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
$files = git ls-files --cached --others --exclude-standard
if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate repository source.' }
$releaseFiles = $files | Where-Object {
    $_ -match '^(backend/|frontend/|local-agent/|business-discovery/|deploy/|\.dockerignore$|(DEPLOYMENT|PROSPECTS|DISCOVERY|README|SALES_RELEASE|SALES_ASSISTANCE_RELEASE|CRM_UPGRADE_RELEASE|TRAINING_GUIDE_RELEASE)\.md$)' -and
    # Case-sensitive: Infrastructure/Data contains application code.
    $_ -cnotmatch '(^|/)(bin|obj|node_modules|dist|\.venv|__pycache__|\.pytest_cache|logs|data|exports|reports|state|\.local-mail)(/|$)' -and
    ($_ -eq 'frontend/public/training-assets/test-data.csv' -or $_ -eq 'deploy/.env.example' -or $_ -notmatch '(^|/)\.env($|\.)|\.(pem|key|bak|db|mdf|ldf|log|xlsx|xls|csv|pdf)$')
}
foreach ($required in @('backend/src/LocalLeadAi.Infrastructure/Data/AppDbContext.cs', 'frontend/package-lock.json', 'local-agent/agent/app.py', 'deploy/compose.yml')) {
    if ($releaseFiles -notcontains $required) { throw "Missing required source: $required" }
}
New-Item -ItemType Directory -Force '.local-agent/deployment' | Out-Null
[System.IO.File]::WriteAllLines((Join-Path $PWD '.local-agent/deployment/source-files.txt'), [string[]]$releaseFiles, (New-Object System.Text.UTF8Encoding $false))
tar -czf '.local-agent/deployment/release.tar.gz' -T '.local-agent/deployment/source-files.txt'
if ($LASTEXITCODE -ne 0) { throw 'Release archive creation failed.' }
Write-Output "Packaged $($releaseFiles.Count) source files into .local-agent/deployment/release.tar.gz"
