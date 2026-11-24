param([switch]$Apply)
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
$transaction = $null
$migration = '20261122160000_ReservationTimeChanges'
function Scalar([string]$sql) {
    $command = $connection.CreateCommand()
    $command.Transaction = $transaction
    $command.CommandTimeout = 90
    $command.CommandText = $sql
    try { $command.ExecuteScalar() } finally { $command.Dispose() }
}
function Execute([string]$sql) {
    $command = $connection.CreateCommand()
    $command.Transaction = $transaction
    $command.CommandTimeout = 90
    $command.CommandText = $sql
    try { [void]$command.ExecuteNonQuery() } finally { $command.Dispose() }
}
function Verify {
    [pscustomobject]@{
        history = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration'")
        columns = [int](Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.ReservationTimeChanges')")
        indexes = [int](Scalar "SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationTimeChanges') AND is_disabled=0 AND name IN (N'PK_ReservationTimeChanges',N'IX_ReservationTimeChanges_Kind_ReserveId',N'IX_ReservationTimeChanges_Kind_ReserveId_RequestedAt',N'IX_ReservationTimeChanges_CompanionHistoryId')")
        pendingUniqueIndex = [int](Scalar "SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.ReservationTimeChanges') AND name=N'IX_ReservationTimeChanges_Kind_ReserveId' AND is_unique=1 AND has_filter=1")
        nullableStart = [int](Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.ReservationTimeChanges') AND name=N'CurrentStart' AND is_nullable=1")
        historyForeignKey = [int](Scalar "SELECT COUNT(*) FROM sys.foreign_keys WHERE parent_object_id=OBJECT_ID(N'dbo.ReservationTimeChanges') AND name=N'FK_ReservationTimeChanges_CompanionReserveReschedules_CompanionHistoryId' AND delete_referential_action=2 AND is_disabled=0")
        pushType = [int](Scalar "SELECT COUNT(*) FROM dbo.PushTypes WHERE Id=262 AND Label=N'PushReserveTimeChange'")
        pushPattern = [int](Scalar "SELECT COUNT(*) FROM dbo.PushPatterns WHERE PushTypeId=262 AND Title=N'تغییر زمان رزرو' AND Body=N'{0}، {1}' AND Url=N'{2}' AND Tag=N'reserve-time-change' AND IsActive=1")
    }
}
function AssertSchema($state) {
    if ($state.history -ne 1 -or $state.columns -ne 12 -or $state.indexes -ne 4 -or
        $state.pendingUniqueIndex -ne 1 -or $state.nullableStart -ne 1 -or
        $state.historyForeignKey -ne 1 -or $state.pushType -ne 1 -or $state.pushPattern -lt 1) {
        throw 'Reservation time schema verification failed.'
    }
}
try {
    $connection.Open()
    $before = Verify
    $before | ConvertTo-Json -Compress
    if (-not $Apply) { return }
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    Execute "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilReservationTimeChangesMigration',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Migration lock unavailable',1;"
    $locked = Verify
    $auditPath = Join-Path (Split-Path -Parent $backendRoot) ('backups/reservation-time-changes/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditPath -Force)
    $locked | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $auditPath 'before.json') -Encoding utf8
    $sqlPath = Join-Path $PSScriptRoot 'ReservationTimeChanges.sql'
    if ($locked.history -eq 0) {
        if ($locked.columns -ne 0) { throw 'Partial schema found without migration history.' }
        Execute (Get-Content -LiteralPath $sqlPath -Raw)
    }
    $verified = Verify
    AssertSchema $verified
    $transaction.Commit()
    $transaction.Dispose()
    $transaction = $null
    $connection.Close()
    $connection.Open()
    $after = Verify
    AssertSchema $after
    $receipt = [pscustomobject]@{
        status = 'AppliedAndVerified'
        migration = $migration
        schema = $after
        appliedAtUtc = [DateTime]::UtcNow
        scriptSha256 = (Get-FileHash -LiteralPath $sqlPath -Algorithm SHA256).Hash
        auditDirectory = $auditPath
    }
    $receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $auditPath 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Depth 4 -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    $failure = $_.Exception
    while ($failure.InnerException -and -not ($failure -is [Data.SqlClient.SqlException])) {
        $failure = $failure.InnerException
    }
    if ($failure -is [Data.SqlClient.SqlException]) {
        throw ('Reservation time migration SQL error ' + $failure.Number + ' at line ' + $failure.LineNumber + '. Credentials suppressed.')
    }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
