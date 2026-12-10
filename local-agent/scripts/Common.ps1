$ErrorActionPreference = 'Stop'
$script:AgentRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$script:RepoRoot = [IO.Path]::GetFullPath((Join-Path $script:AgentRoot '..'))

function Initialize-LocalAgent([string]$PythonExe = '') {
    $venvPython = Join-Path $script:AgentRoot '.venv/Scripts/python.exe'
    if (!(Test-Path -LiteralPath $venvPython)) {
        if (!$PythonExe) {
            $command = Get-Command python -ErrorAction SilentlyContinue
            if ($command -and $command.Source -notlike '*WindowsApps*') { $PythonExe = $command.Source }
        }
        if (!$PythonExe) {
            $programs = Join-Path $env:LOCALAPPDATA 'Programs/Python'
            $PythonExe = Get-ChildItem -LiteralPath $programs -Directory -Filter 'Python3*' -ErrorAction SilentlyContinue |
                Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName 'python.exe' } |
                Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
        }
        if (!$PythonExe) { throw 'Install Python 3.12+ or pass -PythonExe with the interpreter path.' }
        & $PythonExe -c 'import sys; assert sys.version_info >= (3,12), "Python 3.12+ is required"'
        if ($LASTEXITCODE -ne 0) { throw 'Python 3.12+ is required.' }
        & $PythonExe -m venv (Join-Path $script:AgentRoot '.venv')
        if ($LASTEXITCODE -ne 0) { throw 'Could not create the Python environment.' }
    }
    & $venvPython -c 'import fastapi, uvicorn' 2>$null
    if ($LASTEXITCODE -ne 0) {
        & $venvPython -m pip install --disable-pip-version-check --cache-dir (Join-Path $script:RepoRoot '.local-agent/pip-cache') -r (Join-Path $script:AgentRoot 'requirements.lock.txt') | Out-Host
        if ($LASTEXITCODE -ne 0) { throw 'Could not install agent dependencies.' }
    }
    $statePath = Join-Path $script:RepoRoot '.local-agent'
    New-Item -ItemType Directory -Path $statePath -Force | Out-Null
    $keyPath = Join-Path $statePath 'service.key'
    if (!(Test-Path -LiteralPath $keyPath)) {
        $bytes = [byte[]]::new(32)
        [Security.Cryptography.RandomNumberGenerator]::Fill($bytes)
        [IO.File]::WriteAllText($keyPath, [Convert]::ToHexString($bytes))
    }
    $key = [IO.File]::ReadAllText($keyPath).Trim()
    if ($key.Length -lt 32 -or $key -notmatch '^[!-~]+$') { throw 'The agent service key is invalid.' }
    return @{ Python = $venvPython; Key = $key; StatePath = $statePath }
}

function Assert-FreeAgentPort([int]$Port) {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, $Port)
    try { $listener.Start() } finally { $listener.Stop() }
}

function Start-LocalAgentProcess($Context, [int]$Port, [string]$LogPrefix = 'agent') {
    Assert-FreeAgentPort $Port
    $previous = $env:LOCAL_AGENT_API_KEY
    try {
        $env:LOCAL_AGENT_API_KEY = $Context.Key
        $process = Start-Process -FilePath $Context.Python -ArgumentList @('-m', 'uvicorn', 'agent.app:create_app', '--factory', '--host', '127.0.0.1', '--port', $Port, '--no-proxy-headers', '--limit-concurrency', '8') -WorkingDirectory $script:AgentRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $Context.StatePath "$LogPrefix.stdout.log") -RedirectStandardError (Join-Path $Context.StatePath "$LogPrefix.stderr.log")
        for ($i = 0; $i -lt 40; $i++) {
            if ($process.HasExited) { throw "Agent exited. Check .local-agent/$LogPrefix.stderr.log" }
            try {
                $health = Invoke-RestMethod "http://127.0.0.1:$Port/health" -TimeoutSec 1
                if ($health.service -eq 'local-lead-agent') { return $process }
            } catch { }
            Start-Sleep -Milliseconds 250
        }
        throw 'Local agent did not become ready.'
    } catch {
        if ($process -and !$process.HasExited) { Stop-Process -Id $process.Id }
        throw
    } finally { $env:LOCAL_AGENT_API_KEY = $previous }
}
