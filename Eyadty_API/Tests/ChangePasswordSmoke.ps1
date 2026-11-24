#Requires -Version 7
param(
    [Parameter(Mandatory)] [string] $BaseUrl,
    [Parameter(Mandatory)] [string] $AdminEmail,
    [Parameter(Mandatory)] [string] $AdminPassword
)

# Run against a disposable database. This test creates a patient and changes the test admin password.
$ErrorActionPreference = 'Stop'
$suffix = [guid]::NewGuid().ToString('N')
$email = "password-$suffix@example.test"
$password = "Original!9-$suffix"
$newPassword = "Changed!9-$suffix"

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

Invoke-Api Post '/api/auth/register' 201 @{
    fullName = 'Password Test'; email = $email; password = $password; dateOfBirth = '2000-01-01'
}
$token = (Invoke-Api Post '/api/auth/login' 200 @{ email = $email; password = $password }).token
$secondToken = (Invoke-Api Post '/api/auth/login' 200 @{ email = $email; password = $password }).token
$change = @{ currentPassword = $password; newPassword = $newPassword }
Invoke-Api Post '/api/auth/change-password' 401 $change
Invoke-Api Post '/api/auth/change-password' 400 @{ currentPassword = $password } $token
Invoke-Api Post '/api/auth/change-password' 400 @{
    currentPassword = 'Incorrect!9'; newPassword = $newPassword
} $token
Invoke-Api Post '/api/auth/change-password' 400 @{
    currentPassword = $password; newPassword = 'weak'
} $token
Invoke-Api Get '/api/patients/me' 200 $null $token | Out-Null
Invoke-Api Post '/api/auth/login' 200 @{ email = $email; password = $password } | Out-Null
Invoke-Api Post '/api/auth/change-password' 204 $change $token
Invoke-Api Get '/api/patients/me' 401 $null $token
Invoke-Api Get '/api/patients/me' 401 $null $secondToken
Invoke-Api Post '/api/auth/change-password' 401 $change $token
Invoke-Api Post '/api/auth/login' 401 @{ email = $email; password = $password }
$freshToken = (Invoke-Api Post '/api/auth/login' 200 @{ email = $email; password = $newPassword }).token
Invoke-Api Get '/api/patients/me' 200 $null $freshToken | Out-Null

$client = [Net.Http.HttpClient]::new()
$client.DefaultRequestHeaders.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $freshToken)
try {
    $requests = 1..2 | ForEach-Object {
        $json = ConvertTo-Json -Compress @{
            currentPassword = $newPassword; newPassword = "Concurrent!9-$_-$suffix"
        }
        $client.PostAsync(
            "$BaseUrl/api/auth/change-password",
            [Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json'))
    }
    $responses = @($requests | ForEach-Object { $_.GetAwaiter().GetResult() })
    $codes = @($responses | ForEach-Object { [int]$_.StatusCode })
    if (@($codes | Where-Object { $_ -eq 204 }).Count -ne 1 -or
        @($codes | Where-Object { $_ -in @(400, 401) }).Count -ne 1) {
        throw "Concurrent password changes returned $($codes -join ',')."
    }
    $winner = [Array]::IndexOf($codes, 204) + 1
    Invoke-Api Post '/api/auth/login' 200 @{
        email = $email; password = "Concurrent!9-$winner-$suffix"
    } | Out-Null
    Invoke-Api Get '/api/patients/me' 401 $null $freshToken
}
finally {
    $client.Dispose()
}

$admin = (Invoke-Api Post '/api/auth/login' 200 @{
    email = $AdminEmail; password = $AdminPassword
}).token
Invoke-Api Post '/api/auth/change-password' 204 @{
    currentPassword = $AdminPassword; newPassword = "AdminChanged!9-$suffix"
} $admin
Invoke-Api Get '/api/admin/users' 401 $null $admin
Invoke-Api Post '/api/auth/login' 401 @{ email = $AdminEmail; password = $AdminPassword }
$admin = (Invoke-Api Post '/api/auth/login' 200 @{
    email = $AdminEmail; password = "AdminChanged!9-$suffix"
}).token
Invoke-Api Get '/api/admin/users' 200 $null $admin | Out-Null
Write-Output 'Password validation, token revocation, concurrent changes, and administrator password change passed.'
