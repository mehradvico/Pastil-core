$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') {
            $connectionValue = $matches[1].Trim().Trim('"').Trim("'")
            break
        }
    }
}
if (-not $connectionValue) { throw 'Database connection is not configured.' }
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    try {
        $command.CommandTimeout = 90
        $auditDirectory = Join-Path (Split-Path -Parent $backendRoot) ('backups/reservation-sms/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
        [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
        $command.CommandText = @'
SELECT JSON_QUERY((SELECT * FROM MessageTypes WHERE Label LIKE N'ReserveFlow%' FOR JSON PATH)) sms,
JSON_QUERY((SELECT s.* FROM SmsSettings s JOIN MessageTypes m ON m.Id=s.SmsTypeId WHERE m.Label LIKE N'ReserveFlow%' FOR JSON PATH)) smsSettings,
JSON_QUERY((SELECT * FROM PushTypes WHERE Label LIKE N'PushReserveFlow%' FOR JSON PATH)) pushTypes,
JSON_QUERY((SELECT p.* FROM PushPatterns p JOIN PushTypes t ON t.Id=p.PushTypeId WHERE t.Label LIKE N'PushReserveFlow%' FOR JSON PATH)) pushPatterns,
JSON_QUERY((SELECT s.* FROM PushSettings s JOIN PushPatterns p ON p.Id=s.PushPatternId JOIN PushTypes t ON t.Id=p.PushTypeId WHERE t.Label LIKE N'PushReserveFlow%' FOR JSON PATH)) pushSettings
FOR JSON PATH,WITHOUT_ARRAY_WRAPPER;
'@
        $reader = $command.ExecuteReader()
        $buffer = [Text.StringBuilder]::new()
        try { while ($reader.Read()) { [void]$buffer.Append($reader.GetString(0)) } } finally { $reader.Close() }
        [IO.File]::WriteAllText((Join-Path $auditDirectory 'before.json'), $buffer.ToString())
        $command.CommandText = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ReservationSmsSpec.sql') -Raw -Encoding UTF8
        [void]$command.ExecuteNonQuery()
        $command.CommandText = @'
SELECT
 (SELECT COUNT(DISTINCT m.Label) FROM MessageTypes m JOIN SmsSettings s ON s.SmsTypeId=m.Id WHERE m.Label LIKE N'ReserveFlow%') sms,
 (SELECT COUNT(DISTINCT t.Label) FROM PushTypes t JOIN PushPatterns p ON p.PushTypeId=t.Id JOIN PushSettings s ON s.PushPatternId=p.Id WHERE t.Label LIKE N'PushReserveFlow%') push
FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
'@
        $verified = [string]$command.ExecuteScalar()
        $state = $verified | ConvertFrom-Json
        $manifest = Get-Content -LiteralPath (Join-Path $backendRoot 'Docs/RESERVATION_NOTIFICATION_MATCHES.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        [IO.File]::WriteAllText((Join-Path $auditDirectory 'verified.json'), $verified)
        if ($state.sms -ne $manifest.newSmsCount -or $state.push -ne $manifest.newPushCount) { throw 'Postcommit catalog count mismatch.' }
        Write-Output "Committed and verified: $verified. Existing records preserved. No notifications sent."
    } finally { $command.Dispose() }
} catch {
    # Connection exceptions may include infrastructure details; do not print credentials.
    throw ('Reservation catalog import failed: ' + $_.Exception.GetType().Name + '. ' + ($_.Exception.Message -replace [regex]::Escape($connectionValue), '[redacted]'))
} finally { $connection.Dispose() }
