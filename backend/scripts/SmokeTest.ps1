param([int]$Port = 5088, [switch]$UseLocalAgent)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$apiPath = Join-Path $repo 'backend/src/LocalLeadAi.Api'
$database = 'AIOFinder_Smoke_' + [Guid]::NewGuid().ToString('N')
if ($database -notmatch '^AIOFinder_Smoke_[a-f0-9]{32}$') { throw 'Invalid test database name' }
$connectionString = "Server=(localdb)\MSSQLLocalDB;Database=$database;Integrated Security=True;TrustServerCertificate=True"
$masterString = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=True;TrustServerCertificate=True'
$baseUrl = "http://127.0.0.1:$Port"
# Fail before creating any data if another application already owns the test port.
$portProbe = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $Port)
try { $portProbe.Start() } finally { $portProbe.Stop() }
$output = Join-Path $repo '.smoke'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$process = $null
$savedEnvironment = @{}
$environment = @{
    ASPNETCORE_ENVIRONMENT = 'Development'
    ASPNETCORE_URLS = $baseUrl
    ConnectionStrings__DefaultConnection = $connectionString
    DbProvider = 'SqlServer'
    Google__ApiKey = ''
    Redis__ConnectionString = ''
    LocalAgent__Enabled = $UseLocalAgent.IsPresent.ToString()
}
function Sql([string]$text, [string]$connection = $connectionString, [hashtable]$parameters = @{}) {
    $sqlConnection = [System.Data.SqlClient.SqlConnection]::new($connection)
    try {
        $sqlConnection.Open()
        $command = $sqlConnection.CreateCommand()
        $command.CommandText = $text
        foreach ($key in $parameters.Keys) { [void]$command.Parameters.AddWithValue($key, $parameters[$key]) }
        [void]$command.ExecuteNonQuery()
    } finally { $sqlConnection.Dispose() }
}
function Request([string]$method, [string]$path, $body = $null, [string]$token = '', [int]$expected = 200) {
    $headers = @{}
    if ($token) { $headers.Authorization = "Bearer $token" }
    $arguments = @{ Method = $method; Uri = "$baseUrl$path"; Headers = $headers; SkipHttpErrorCheck = $true; TimeoutSec = 20 }
    if ($null -ne $body) { $arguments.Body = ConvertTo-Json -InputObject $body -Depth 10 -Compress; $arguments.ContentType = 'application/json' }
    $response = Invoke-WebRequest @arguments
    if ([int]$response.StatusCode -ne $expected) { throw "$method $path returned $($response.StatusCode), expected $expected. $($response.Content)" }
    return $response
}
function Json($response) { return $response.Content | ConvertFrom-Json }
try {
    foreach ($key in $environment.Keys) {
        $savedEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $environment[$key], 'Process')
    }
    Sql "CREATE DATABASE [$database]" $masterString
    $dll = Join-Path $apiPath 'bin/Debug/net8.0/LocalLeadAi.Api.dll'
    $process = Start-Process dotnet -ArgumentList ('"' + $dll + '"') -WorkingDirectory $apiPath -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $output 'api.stdout.log') -RedirectStandardError (Join-Path $output 'api.stderr.log')
    $ready = $false
    for ($i = 0; $i -lt 120; $i++) {
        if ($process.HasExited) { throw 'API exited during startup. See .smoke/api.stdout.log' }
        try { $r = Invoke-WebRequest "$baseUrl/swagger/index.html" -TimeoutSec 1; if ($r.StatusCode -eq 200) { $ready = $true; break } } catch { }
        Start-Sleep -Milliseconds 500
    }
    if (!$ready) { throw 'API did not start within 60 seconds' }
    $suffix = [Guid]::NewGuid().ToString('N')
    $email = "owner-$suffix@example.test"
    $password = 'SmokePassword123!'
    $owner = Json (Request POST '/api/auth/register' @{ email=$email; password=$password; firstName='Smoke'; lastName='Owner' })
    $other = Json (Request POST '/api/auth/register' @{ email="other-$suffix@example.test"; password=$password; firstName='Smoke'; lastName='Other' })
    if ($owner.role -ne 'User' -or $other.role -ne 'User') { throw 'Public registration granted elevated privileges' }
    $owner = Json (Request POST '/api/auth/login' @{ email=$email; password=$password })
    [void](Request GET '/api/auth/me' -token $owner.accessToken)
    Write-Output 'PASS registration, login, authenticated profile'

    # Controlled discovery fixture: verifies the HTTP/cache/SQL path without depending on an external provider.
    $businessId = [Guid]::NewGuid()
    Sql 'INSERT INTO Businesses (Id, GooglePlaceId, Name, Category, Rating, ReviewCount, Latitude, Longitude, CreatedAt) VALUES (@id, @place, @name, @category, 0, 0, 10, 20, SYSUTCDATETIME())' -parameters @{ '@id'=$businessId; '@place'="smoke-$suffix"; '@name'='Smoke Fixture Cafe'; '@category'='cafe' }
    $cache = ConvertTo-Json -InputObject @(@{ Id=$businessId; GooglePlaceId="smoke-$suffix"; Name='Smoke Fixture Cafe'; Category='cafe'; Latitude=10; Longitude=20 }) -Compress
    Sql 'INSERT INTO ApiCaches (Id, CacheKey, ResponseJson, ExpiresAt, CreatedAt) VALUES (@id, @key, @json, DATEADD(hour, 1, SYSUTCDATETIME()), SYSUTCDATETIME())' -parameters @{ '@id'=[Guid]::NewGuid(); '@key'='nearby_search:cafe:10:20:5'; '@json'=$cache }
    $found = @(Json (Request GET '/api/search/nearby?category=cafe&latitude=10&longitude=20&radius=5' -token $owner.accessToken))
    if ($found.Count -ne 1 -or $found[0].id -ne $businessId) { throw 'Discovery fixture did not round-trip' }
    $lead = Json (Request POST '/api/lead' @{ businessId=$businessId } $owner.accessToken 201)
    [void](Request PUT "/api/lead/$($lead.id)/notes" @{ notes='Smoke follow-up' } $owner.accessToken)
    [void](Request PUT "/api/lead/$($lead.id)/status" @{ status=2 } $owner.accessToken)
    [void](Request PUT "/api/lead/$($lead.id)/tags" @{ tags='smoke' } $owner.accessToken)
    [void](Request PUT "/api/lead/$($lead.id)/reminder" @{ reminderDate=[DateTime]::UtcNow.AddDays(1).ToString('o') } $owner.accessToken)
    $audited = $false
    for ($i = 0; $i -lt 40; $i++) {
        $details = Json (Request GET "/api/lead/$($lead.id)" -token $owner.accessToken)
        if ($details.business.websiteAnalysis -and $details.business.leadScore) { $audited=$true; break }
        Start-Sleep -Milliseconds 500
    }
    if (!$audited) { throw 'Hangfire did not finish the website audit' }
    if ($UseLocalAgent -and $null -ne $details.business.websiteAnalysis.pageSpeedScore) { throw 'Audit did not use the Python contract' }
    $list = Request GET '/api/lead' -token $owner.accessToken
    if ($list.Content -match 'passwordHash|refreshTokens|assignedLeads') { throw 'Sensitive user graph in response' }
    [void](Request GET '/api/lead/summary' -token $owner.accessToken)
    foreach ($format in @('csv','json','xlsx','pdf')) { [void](Request GET "/api/lead/export?format=$format" -token $owner.accessToken) }
    Write-Output 'PASS cached discovery, SQL import, CRM updates, Hangfire audit, dashboard, all four exports'

    [void](Request GET "/api/lead/$($lead.id)" -token $other.accessToken -expected 404)
    [void](Request PUT "/api/lead/$($lead.id)/notes" @{ notes='unauthorized' } $other.accessToken 404)
    [void](Request PUT "/api/lead/$($lead.id)/assign" @{ assignedUserId=$other.id } $owner.accessToken 403)
    $otherList = @(Json (Request GET "/api/lead?assignedUserId=$($owner.id)" -token $other.accessToken))
    if ($otherList.Count -ne 0) { throw 'Other user can list owner leads' }
    $otherExport = Json (Request GET '/api/lead/export?format=json' -token $other.accessToken)
    if (@($otherExport).Count -ne 0) { throw 'Other user can export owner leads' }
    $admin = Json (Request POST '/api/auth/login' @{ email='admin@localleadai.com'; password='AdminPass123!' })
    if ($UseLocalAgent) {
        $health = Json (Request GET '/api/admin/health' -token $admin.accessToken)
        if (!$health.localAgent.enabled -or !$health.localAgent.available) { throw 'Backend cannot authenticate to the Python agent' }
        Write-Output 'PASS .NET -> authenticated FastAPI -> persisted audit and score'
    }
    [void](Request GET "/api/lead/$($lead.id)" -token $admin.accessToken)
    Write-Output 'PASS user isolation, admin access, restricted reassignment, no sensitive response fields'

    $rotated = Json (Request POST '/api/auth/refresh' @{ accessToken=$owner.accessToken; refreshToken=$owner.refreshToken })
    [void](Request POST '/api/auth/reset-password' @{ email=$email; token='RESET-TOKEN-123-ABC'; newPassword='NewSmokePassword123!' } -expected 400)
    [void](Request POST '/api/auth/forgot-password' @{ email=$email })
    $mail = Get-ChildItem (Join-Path $apiPath '.local-mail') -Filter '*.json' | Where-Object { (Get-Content $_.FullName -Raw | ConvertFrom-Json).email -eq $email } | Select-Object -Last 1
    if (!$mail) { throw 'No development recovery message was delivered' }
    $token = (Get-Content $mail.FullName -Raw | ConvertFrom-Json).token
    $reset = @{ email=$email; token=$token; newPassword='NewSmokePassword123!' }
    [void](Request POST '/api/auth/reset-password' $reset)
    [void](Request POST '/api/auth/reset-password' $reset -expected 400)
    [void](Request GET '/api/auth/me' -token $rotated.accessToken -expected 401)
    [void](Request POST '/api/auth/refresh' @{ accessToken=$rotated.accessToken; refreshToken=$rotated.refreshToken } -expected 401)
    $newLogin = Json (Request POST '/api/auth/login' @{ email=$email; password='NewSmokePassword123!' })
    [void](Request GET '/api/auth/me' -token $newLogin.accessToken)
    [void](Request POST '/api/auth/revoke' $newLogin.refreshToken $newLogin.accessToken 204)
    [void](Request POST '/api/auth/refresh' @{ accessToken=$newLogin.accessToken; refreshToken=$newLogin.refreshToken } -expected 401)
    Remove-Item -LiteralPath $mail.FullName
    Write-Output 'PASS refresh rotation, single-use password recovery, old-session invalidation, logout'
} finally {
    if ($process -and !$process.HasExited) { Stop-Process -Id $process.Id; $process.WaitForExit() }
    [System.Data.SqlClient.SqlConnection]::ClearAllPools()
    # The database name is generated and strictly validated above; production data is never used.
    Sql "IF DB_ID('$database') IS NOT NULL BEGIN ALTER DATABASE [$database] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$database]; END" $masterString
    foreach ($key in $savedEnvironment.Keys) { [Environment]::SetEnvironmentVariable($key, $savedEnvironment[$key], 'Process') }
}
