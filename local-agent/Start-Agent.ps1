param([int]$Port = 8001, [string]$PythonExe = '')
. (Join-Path $PSScriptRoot 'scripts/Common.ps1')
$context = Initialize-LocalAgent $PythonExe
Assert-FreeAgentPort $Port
$previous = $env:LOCAL_AGENT_API_KEY
try {
    $env:LOCAL_AGENT_API_KEY = $context.Key
    Push-Location $PSScriptRoot
    & $context.Python -m uvicorn agent.app:create_app --factory --host 127.0.0.1 --port $Port --no-proxy-headers --limit-concurrency 8
    if ($LASTEXITCODE -ne 0) { throw 'Agent exited unsuccessfully.' }
} finally {
    Pop-Location
    $env:LOCAL_AGENT_API_KEY = $previous
}
