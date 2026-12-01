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
$tables = @('ReservationAutomationSettings', 'ReservationAutomationRules', 'ReservationAutomationFacts', 'ReservationAutomationCases', 'ReservationAutomationDeliveries')

function Get-AutomationReceipt {
    param([Data.SqlClient.SqlConnection]$DatabaseConnection)
    $receipt = [ordered]@{ recordedAtUtc = [DateTime]::UtcNow.ToString('o'); counts = [ordered]@{} }
    foreach ($table in $tables) {
        $command = $DatabaseConnection.CreateCommand()
        try {
            # Names come exclusively from the fixed list above. Dynamic SQL permits absent tables before deployment.
            $command.CommandText = "IF OBJECT_ID(N'dbo.$table',N'U') IS NULL SELECT CAST(NULL AS bigint); ELSE EXEC(N'SELECT COUNT_BIG(*) FROM dbo.[$table]');"
            $value = $command.ExecuteScalar()
            $receipt.counts[$table] = $(if ($value -is [DBNull]) { $null } else { $value })
        } finally { $command.Dispose() }
    }
    return $receipt
}

try {
    $connection.Open()
    $auditDirectory = Join-Path (Split-Path -Parent $backendRoot) ('backups/reservation-automation/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    $before = Get-AutomationReceipt $connection
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'before.json'), ($before | ConvertTo-Json -Depth 6))
    $command = $connection.CreateCommand()
    try {
        $command.CommandTimeout = 120
        $deploymentSql = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ReservationAutomation.sql') -Raw -Encoding UTF8
        # EF normally records this after Up(). The standalone runner records it inside the schema transaction.
        $historySql = @'
    IF OBJECT_ID(N'dbo.__EFMigrationsHistory',N'U') IS NULL
        THROW 51000, 'EF migration history is missing; target database must already be initialized.', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261126120000_ReservationAutomation')
        INSERT dbo.__EFMigrationsHistory (MigrationId,ProductVersion)
        VALUES (N'20261126120000_ReservationAutomation',N'9.0.0');
    COMMIT TRANSACTION;
'@
        $command.CommandText = $deploymentSql.Replace('    COMMIT TRANSACTION;', $historySql)
        [void]$command.ExecuteNonQuery()
    } finally { $command.Dispose() }
    $after = Get-AutomationReceipt $connection
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'after.json'), ($after | ConvertTo-Json -Depth 6))
    if ($after.counts.ReservationAutomationSettings -ne 1 -or $after.counts.ReservationAutomationRules -lt 98) {
        throw 'Postcommit automation catalog validation failed.'
    }
    foreach ($table in $tables) {
        if ($null -ne $before.counts[$table] -and $after.counts[$table] -lt $before.counts[$table]) {
            throw 'Postcommit automation record preservation validation failed.'
        }
    }
    Write-Output ('Reservation automation schema and 98 required rules committed. Receipt: ' + $auditDirectory)
    Write-Output 'Existing records and settings preserved. New settings are disabled until configured. No notifications sent.'
} catch {
    # Exception text can contain server or connection details. Output only the type.
    throw ('Reservation automation deployment failed (' + $_.Exception.GetType().Name + '). Inspect the local receipt; connection details suppressed.')
} finally { $connection.Dispose() }
