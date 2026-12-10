param([int]$AgentPort = 8001, [int]$ApiPort = 5000, [string]$PythonExe = '')
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'local-agent/scripts/Common.ps1')
if ($AgentPort -eq $ApiPort) { throw 'Agent and API ports must differ.' }
Assert-FreeAgentPort $ApiPort
$context = Initialize-LocalAgent $PythonExe
$agent = $null
$saved = @{}
$settings = @{
    ASPNETCORE_ENVIRONMENT = 'Development'
    LocalAgent__Enabled = 'true'
    LocalAgent__BaseUrl = "http://127.0.0.1:$AgentPort/"
    LocalAgent__ApiKey = $context.Key
}
try {
    $agent = Start-LocalAgentProcess $context $AgentPort
    foreach ($name in $settings.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $settings[$name], 'Process')
    }
    Write-Host "Agent ready on http://127.0.0.1:$AgentPort. Starting backend on http://localhost:$ApiPort."
    Write-Host 'Start the frontend in another terminal: npm --prefix frontend run dev'
    & dotnet run --project (Join-Path $PSScriptRoot 'backend/src/LocalLeadAi.Api/LocalLeadAi.Api.csproj') --no-launch-profile --urls "http://localhost:$ApiPort"
    if ($LASTEXITCODE -ne 0) { throw 'Backend exited unsuccessfully.' }
} finally {
    if ($agent -and !$agent.HasExited) { Stop-Process -Id $agent.Id; $agent.WaitForExit() }
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
}
