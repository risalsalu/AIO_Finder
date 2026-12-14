param([int]$AgentPort = 18001, [int]$ApiPort = 5088, [string]$PythonExe = '', [switch]$KeepUi)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
$context = Initialize-LocalAgent $PythonExe
$agent = $null
$saved = @{}
$settings = @{ LocalAgent__BaseUrl = "http://127.0.0.1:$AgentPort/"; LocalAgent__ApiKey = $context.Key }
try {
    $agent = Start-LocalAgentProcess $context $AgentPort 'test-agent'
    foreach ($name in $settings.Keys) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
        [Environment]::SetEnvironmentVariable($name, $settings[$name], 'Process')
    }
    & (Join-Path $script:RepoRoot 'backend/scripts/SmokeTest.ps1') -Port $ApiPort -UseLocalAgent -KeepUi:$KeepUi
} finally {
    if ($agent -and !$agent.HasExited) { Stop-Process -Id $agent.Id; $agent.WaitForExit() }
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process') }
}
