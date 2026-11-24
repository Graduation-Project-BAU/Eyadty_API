#Requires -Version 7
param(
    [Parameter(Mandatory)] [string] $BaseUrl,
    [Parameter(Mandatory)] [string] $AdminEmail,
    [Parameter(Mandatory)] [string] $AdminPassword,
    [Parameter(Mandatory)] [string] $DatabaseName
)

# Use a disposable local SQL Server database. The expiry check advances the test account's lockout time.
$ErrorActionPreference = 'Stop'
if ($DatabaseName -notmatch '^EyadtyAdminSmoke_[a-f0-9]{32}$') {
    throw 'This test requires a disposable EyadtyAdminSmoke database.'
}
$suffix = [guid]::NewGuid().ToString('N')
$email = "lockout-$suffix@example.test"
$password = "Lockout!9-$suffix"

function Invoke-Api($Method, $Path, $Expected, $Body = $null, $Token = '') {
    $request = @{ Uri = "$BaseUrl$Path"; Method = $Method; SkipHttpErrorCheck = $true }
    if ($null -ne $Body) {
        $request.ContentType = 'application/json'
        $request.Body = ConvertTo-Json -InputObject $Body -Depth 5 -Compress
    }
    if ($Token) { $request.Headers = @{ Authorization = "Bearer $Token" } }
    $response = Invoke-WebRequest @request
    if ([int]$response.StatusCode -ne $Expected) {
        throw "$Method $Path returned $($response.StatusCode), expected $Expected."
    }
    if ($Expected -eq 200 -and $response.RawContentStream.Length -gt 0) {
        [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray()) | ConvertFrom-Json
    }
}

function Invoke-TestSql([string] $Query) {
    sqlcmd -S 'lpc:.' -E -No -C -I -b -d $DatabaseName -Q "SET NOCOUNT ON; $Query"
    if ($LASTEXITCODE -ne 0) { throw 'SQL lockout assertion failed.' }
}

Invoke-Api Post '/api/auth/register' 201 @{
    fullName = 'Lockout Patient'; email = $email; password = $password; dateOfBirth = '2000-01-01'
}
$credentials = @{ email = $email; password = $password }
$incorrect = @{ email = $email; password = 'Incorrect!9' }
1..3 | ForEach-Object { Invoke-Api Post '/api/auth/login' 401 $incorrect }
Invoke-TestSql @"
IF NOT EXISTS (SELECT 1 FROM AspNetUsers WHERE Email = N'$email' AND AccessFailedCount = 3 AND LockoutEnabled = 1)
    THROW 51001, 'Failures were not counted.', 1;
"@
Invoke-Api Post '/api/auth/login' 200 $credentials | Out-Null
Invoke-TestSql @"
IF NOT EXISTS (SELECT 1 FROM AspNetUsers WHERE Email = N'$email' AND AccessFailedCount = 0)
    THROW 51001, 'Successful login did not reset failures.', 1;
"@
1..5 | ForEach-Object { Invoke-Api Post '/api/auth/login' 401 $incorrect }
Invoke-TestSql @"
IF NOT EXISTS (SELECT 1 FROM AspNetUsers WHERE Email = N'$email' AND IsActive = 1 AND AccessFailedCount = 0
    AND LockoutEnd BETWEEN DATEADD(minute, 14, SYSUTCDATETIME()) AND DATEADD(minute, 16, SYSUTCDATETIME()))
    THROW 51001, 'The fifth failure did not lock the active account for 15 minutes.', 1;
"@
Invoke-Api Post '/api/auth/login' 401 $credentials
$admin = (Invoke-Api Post '/api/auth/login' 200 @{ email = $AdminEmail; password = $AdminPassword }).token
$accounts = Invoke-Api Get '/api/admin/users?pageSize=100' 200 $null $admin
$account = $accounts.items | Where-Object email -eq $email
$lockedUntil = $account.lockoutEnd
Invoke-Api Post '/api/auth/login' 401 $incorrect
$account = Invoke-Api Get "/api/admin/users/$($account.id)" 200 $null $admin
if ($account.lockoutEnd -ne $lockedUntil) { throw 'A blocked attempt extended the lockout.' }

Invoke-TestSql "UPDATE AspNetUsers SET LockoutEnd = DATEADD(minute, -1, SYSUTCDATETIME()) WHERE Email = N'$email';"
Invoke-Api Post '/api/auth/login' 200 $credentials | Out-Null

$client = [Net.Http.HttpClient]::new()
try {
    $json = ConvertTo-Json -Compress $incorrect
    $requests = 1..5 | ForEach-Object {
        $client.PostAsync("$BaseUrl/api/auth/login",
            [Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json'))
    }
    $responses = @($requests | ForEach-Object { $_.GetAwaiter().GetResult() })
    if (@($responses | Where-Object { [int]$_.StatusCode -ne 401 }).Count -gt 0) {
        throw 'A concurrent incorrect login returned an unexpected status.'
    }
}
finally {
    $client.Dispose()
}
Invoke-TestSql @"
IF NOT EXISTS (SELECT 1 FROM AspNetUsers WHERE Email = N'$email' AND AccessFailedCount = 0 AND LockoutEnd > SYSUTCDATETIME())
    THROW 51001, 'Concurrent failures did not produce a lockout.', 1;
"@
Invoke-Api Post '/api/auth/login' 401 $credentials
Invoke-Api Patch "/api/admin/users/$($account.id)/status" 204 @{ isActive = $false } $admin
Invoke-TestSql "UPDATE AspNetUsers SET LockoutEnd = NULL WHERE Email = N'$email';"
Invoke-Api Post '/api/auth/login' 401 $credentials
Invoke-TestSql @"
IF NOT EXISTS (SELECT 1 FROM AspNetUsers WHERE Email = N'$email' AND IsActive = 0 AND AccessFailedCount = 0)
    THROW 51001, 'Account deactivation was confused with lockout.', 1;
"@
Invoke-Api Patch "/api/admin/users/$($account.id)/status" 204 @{ isActive = $true } $admin
Invoke-Api Post '/api/auth/login' 200 $credentials | Out-Null
Write-Output 'Five-attempt lockout, 15-minute duration, success reset, expiry, concurrency, and account deactivation separation passed.'
