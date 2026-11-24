#Requires -Version 7
param(
    [Parameter(Mandatory)] [string] $BaseUrl,
    [Parameter(Mandatory)] [string] $AdminEmail,
    [Parameter(Mandatory)] [string] $AdminPassword
)

# Run against a disposable database. The test creates accounts and clinical records.
$ErrorActionPreference = 'Stop'
$suffix = [guid]::NewGuid().ToString('N')
$password = "Smoke!9-$suffix"

function Invoke-Api($Method, $Path, $Expected, $Body = $null, $Token = '') {
    $request = @{ Uri = "$BaseUrl$Path"; Method = $Method; SkipHttpErrorCheck = $true }
    if ($null -ne $Body) {
        $request.ContentType = 'application/json'
        $request.Body = ConvertTo-Json -InputObject $Body -Depth 8 -Compress
    }
    if ($Token) { $request.Headers = @{ Authorization = "Bearer $Token" } }
    $response = Invoke-WebRequest @request
    if ([int]$response.StatusCode -ne $Expected) {
        throw "$Method $Path returned $($response.StatusCode), expected $Expected. $($response.Content)"
    }
    if ($Expected -in @(200, 201) -and $response.RawContentStream.Length -gt 0) {
        $json = [Text.Encoding]::UTF8.GetString($response.RawContentStream.ToArray())
        ConvertFrom-Json -InputObject $json -NoEnumerate
    }
}

function Assert-True($Condition, $Message) {
    if (-not $Condition) { throw $Message }
}

$admin = (Invoke-Api Post '/api/auth/login' 200 @{
    email = $AdminEmail; password = $AdminPassword
}).token
Invoke-Api Get '/api/admin/users' 401
$patientEmail = "patient-$suffix@example.test"
Invoke-Api Post '/api/auth/register' 201 @{
    fullName = 'Workflow Patient'; email = $patientEmail; password = $password; dateOfBirth = '2000-01-01'
}
$patient = (Invoke-Api Post '/api/auth/login' 200 @{ email = $patientEmail; password = $password }).token
$patientProfile = Invoke-Api Get '/api/patients/me' 200 $null $patient
Invoke-Api Get '/api/admin/users' 403 $null $patient
Invoke-Api Get '/api/admin/appointments' 403 $null $patient
Invoke-Api Get '/api/admin/users?pageSize=101' 400 $null $admin
$accounts = Invoke-Api Get '/api/admin/users?pageSize=100' 200 $null $admin
$patientAccount = $accounts.items | Where-Object email -eq $patientEmail
$adminAccount = $accounts.items | Where-Object email -eq $AdminEmail
Assert-True ($patientAccount.roles -contains 'Patient') 'The user list lost the Patient role.'
Invoke-Api Get "/api/admin/users/$($patientAccount.id)" 200 $null $admin | Out-Null
Invoke-Api Get '/api/admin/users/missing-account' 404 $null $admin
Invoke-Api Patch "/api/admin/users/$($adminAccount.id)/status" 409 @{ isActive = $false } $admin
Invoke-Api Patch "/api/admin/users/$($patientAccount.id)/status" 400 @{} $admin
Invoke-Api Patch "/api/admin/users/$($patientAccount.id)/status" 204 @{ isActive = $false } $admin
Invoke-Api Get '/api/patients/me' 401 $null $patient
Invoke-Api Post '/api/auth/login' 401 @{ email = $patientEmail; password = $password }
Invoke-Api Patch "/api/admin/users/$($patientAccount.id)/status" 204 @{ isActive = $true } $admin
Invoke-Api Get '/api/patients/me' 401 $null $patient
$patient = (Invoke-Api Post '/api/auth/login' 200 @{ email = $patientEmail; password = $password }).token
Invoke-Api Get '/api/patients/me' 200 $null $patient | Out-Null

$department = Invoke-Api Post '/api/departments' 201 @{
    name = "Smoke $suffix"; description = 'Workflow testing'; isBookingEnabled = $true
} $admin
$doctorEmail = "doctor-$suffix@example.test"
$doctor = Invoke-Api Post '/api/doctors' 201 @{
    fullName = 'Workflow Doctor'; email = $doctorEmail; password = $password
    specialty = 'General'; appointmentDurationMinutes = 30; departmentId = $department.id
} $admin
$otherDoctor = Invoke-Api Post '/api/doctors' 201 @{
    fullName = 'Other Doctor'; email = "other-$suffix@example.test"; password = $password
    specialty = 'General'; appointmentDurationMinutes = 30; departmentId = $department.id
} $admin
$doctorToken = (Invoke-Api Post '/api/auth/login' 200 @{ email = $doctorEmail; password = $password }).token
$otherToken = (Invoke-Api Post '/api/auth/login' 200 @{
    email = "other-$suffix@example.test"; password = $password
}).token
Invoke-Api Get '/api/admin/users' 403 $null $doctorToken
Invoke-Api Get '/api/doctors/me' 200 $null $doctorToken | Out-Null
Invoke-Api Put '/api/doctors/me' 204 @{ fullName = 'Updated Doctor'; phoneNumber = '0791234567' } $doctorToken
$profile = Invoke-Api Get '/api/doctors/me' 200 $null $doctorToken
Assert-True ($profile.fullName -eq 'Updated Doctor') 'Doctor profile was not updated.'

$timezone = [TimeZoneInfo]::FindSystemTimeZoneById('Asia/Amman')
$date = [TimeZoneInfo]::ConvertTime([DateTimeOffset]::UtcNow, $timezone).Date.AddDays(2)
$doctorPath = "/api/doctors/$($doctor.id)"
Invoke-Api Patch "$doctorPath/booking-status" 204 @{ isBookingEnabled = $true } $admin
Invoke-Api Put "$doctorPath/working-hours" 204 @{
    hours = @(@{ dayOfWeek = [int]$date.DayOfWeek; startTime = '09:00:00'; endTime = '10:00:00' })
} $admin
$startsAt = $date.ToString('yyyy-MM-dd') + 'T09:00:00+03:00'
$booking = @{ doctorId = $doctor.id; startsAt = $startsAt }
$appointment = Invoke-Api Post '/api/appointments' 201 $booking $patient
$appointmentPath = "/api/admin/appointments/$($appointment.id)"
$adminDetails = Invoke-Api Get $appointmentPath 200 $null $admin
Assert-True (-not ($adminDetails.PSObject.Properties.Name -contains 'diagnosis')) 'Clinical details leaked to admin.'
$filtered = Invoke-Api Get "/api/admin/appointments?doctorId=$($doctor.id)&date=$($date.ToString('yyyy-MM-dd'))" 200 $null $admin
Assert-True ($filtered.totalCount -eq 1) 'Appointment filters failed.'
Invoke-Api Delete $appointmentPath 204 $null $admin
Invoke-Api Delete $appointmentPath 204 $null $admin
$doctorAppointments = Invoke-Api Get '/api/doctors/me/appointments' 200 $null $doctorToken
Assert-True ($null -ne $doctorAppointments[0].cancelledAt) 'Doctor cannot see cancellation.'
$appointment = Invoke-Api Post '/api/appointments' 201 $booking $patient
$patients = Invoke-Api Get '/api/doctors/me/patients' 200 $null $doctorToken
Assert-True ($patients.Count -eq 1) 'Patient list contains duplicates.'
$patientPath = "/api/doctors/me/patients/$($patientProfile.id)"
Invoke-Api Get $patientPath 200 $null $doctorToken | Out-Null
Invoke-Api Get $patientPath 404 $null $otherToken
Assert-True ((Invoke-Api Get "$patientPath/visits" 200 $null $otherToken).Count -eq 0) 'Another doctor saw visits.'

$visit = Invoke-Api Post '/api/visits/start' 201 @{ appointmentId = $appointment.id } $doctorToken
Invoke-Api Delete "/api/admin/appointments/$($appointment.id)" 409 $null $admin
Invoke-Api Delete "/api/appointments/$($appointment.id)" 409 $null $patient
Invoke-Api Put "/api/visits/$($visit.id)/complete" 204 @{
    complaint = 'Test complaint'; diagnosis = 'Test diagnosis'
    patientInstructions = 'Test instructions'; privateNotes = 'Private workflow note'
} $doctorToken
$prescription = Invoke-Api Post '/api/prescriptions' 201 @{
    visitId = $visit.id
    items = @(@{
        medicationName = 'Test medicine'; dose = 'Test dose'; frequency = 'Test frequency'
        duration = 'Test duration'; quantity = 1; unit = 'tablet'
    })
} $doctorToken
$visits = Invoke-Api Get "$patientPath/visits" 200 $null $doctorToken
Assert-True ($visits[0].privateNotes -eq 'Private workflow note') 'Doctor notes were lost.'
$patientVisits = Invoke-Api Get '/api/patients/me/visits' 200 $null $patient
Assert-True (-not ($patientVisits[0].PSObject.Properties.Name -contains 'privateNotes')) 'Private notes leaked to patient.'
Assert-True ((Invoke-Api Get "$patientPath/prescriptions" 200 $null $doctorToken).Count -eq 1) 'Doctor prescriptions missing.'
Assert-True ((Invoke-Api Get "$patientPath/prescriptions" 200 $null $otherToken).Count -eq 0) 'Another doctor saw prescriptions.'
Invoke-Api Get "/api/prescriptions/$($prescription.id)" 403 $null $admin
Invoke-Api Get "/api/prescriptions/$($prescription.id)" 404 $null $otherToken
Invoke-Api Get "/api/prescriptions/$($prescription.id)" 200 $null $patient | Out-Null

$raceAppointment = Invoke-Api Post '/api/appointments' 201 @{
    doctorId = $doctor.id; startsAt = $date.ToString('yyyy-MM-dd') + 'T09:30:00+03:00'
} $patient
$client = [Net.Http.HttpClient]::new()
$startRequest = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Post, "$BaseUrl/api/visits/start")
$cancelRequest = [Net.Http.HttpRequestMessage]::new(
    [Net.Http.HttpMethod]::Delete, "$BaseUrl/api/admin/appointments/$($raceAppointment.id)")
try {
    $startRequest.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $doctorToken)
    $cancelRequest.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $admin)
    $startRequest.Content = [Net.Http.StringContent]::new(
        (ConvertTo-Json -Compress @{ appointmentId = $raceAppointment.id }), [Text.Encoding]::UTF8, 'application/json')
    $starting = $client.SendAsync($startRequest)
    $cancelling = $client.SendAsync($cancelRequest)
    $started = $starting.GetAwaiter().GetResult()
    $cancelled = $cancelling.GetAwaiter().GetResult()
    $codes = "$([int]$started.StatusCode),$([int]$cancelled.StatusCode)"
    Assert-True ($codes -in @('201,409', '409,204')) "Concurrent visit and cancellation returned $codes."
}
finally {
    $startRequest.Dispose()
    $cancelRequest.Dispose()
    $client.Dispose()
}

$accounts = Invoke-Api Get '/api/admin/users?pageSize=100' 200 $null $admin
$doctorAccount = $accounts.items | Where-Object email -eq $doctorEmail
Invoke-Api Patch "/api/admin/users/$($doctorAccount.id)/status" 204 @{ isActive = $false } $admin
Invoke-Api Get '/api/doctors/me' 401 $null $doctorToken
Assert-True ((Invoke-Api Get "$doctorPath/availability?date=$($date.ToString('yyyy-MM-dd'))" 200).Count -eq 0) 'Inactive doctor exposed availability.'
Invoke-Api Post '/api/appointments' 409 @{
    doctorId = $doctor.id; startsAt = $date.ToString('yyyy-MM-dd') + 'T09:30:00+03:00'
} $patient
Invoke-Api Patch "/api/admin/users/$($doctorAccount.id)/status" 204 @{ isActive = $true } $admin
Invoke-Api Get '/api/doctors/me' 401 $null $doctorToken
$doctorToken = (Invoke-Api Post '/api/auth/login' 200 @{ email = $doctorEmail; password = $password }).token
Invoke-Api Delete $doctorPath 204 $null $admin
Invoke-Api Get '/api/doctors/me' 401 $null $doctorToken
Invoke-Api Post '/api/auth/login' 401 @{ email = $doctorEmail; password = $password }
Invoke-Api Get "/api/admin/appointments/$($appointment.id)" 200 $null $admin | Out-Null
Invoke-Api Get "/api/prescriptions/$($prescription.id)" 200 $null $patient | Out-Null
Invoke-Api Get '/api/patients/me/visits' 200 $null $patient | Out-Null
Invoke-Api Get $doctorPath 200 | Out-Null
Write-Output 'Admin account lifecycle, appointment management, doctor ownership, and clinical history preservation passed.'
