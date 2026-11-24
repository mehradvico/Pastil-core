[CmdletBinding()]
param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$sqlPath = Join-Path $PSScriptRoot 'ReserveCompletionPackagesInvoice.sql'
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') {
            $connectionValue = $matches[1].Trim().Trim('"').Trim("'"); break
        }
    }
}
if (-not $connectionValue) { throw 'PASTIL_API_CONNECTION is not configured.' }
$builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [System.Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$transaction = $null
function Scalar([string]$Sql) {
    $command = $connection.CreateCommand()
    try { $command.Transaction = $script:transaction; $command.CommandTimeout = 120; $command.CommandText = $Sql; return $command.ExecuteScalar() }
    finally { $command.Dispose() }
}
function Execute([string]$Sql) {
    $command = $connection.CreateCommand()
    try { $command.Transaction = $script:transaction; $command.CommandTimeout = 120; $command.CommandText = $Sql; [void]$command.ExecuteNonQuery() }
    finally { $command.Dispose() }
}
$migrations = @('20261121120000_ReserveInvoices','20261121121000_ReservePackageAdjustments',
    '20261121122000_ReserveFinalCommission','20261121123000_StaySchoolCompletion')
$tableNames = "'ReserveInvoices','ReservePackageAdjustments','ReserveExtraPackages','ReserveExtraPackageItems'"
$migrationList = ($migrations | ForEach-Object { "N'$_'" }) -join ','
$auditDirectory = $null
try {
    $connection.Open()
    $baseline = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261119102143_NotificationWorkflows'")
    $recorded = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId IN ($migrationList)")
    $tables = [int](Scalar "SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND name IN ($tableNames)")
    $columns = [int](Scalar "SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id WHERE t.schema_id=SCHEMA_ID('dbo') AND (t.name IN ('ClinicReserves','CoachReserves','GroomerReserves','CompanionReserves') AND c.name='FinalCommissionApplied' OR t.name IN ('PansionReserves','SchoolReserves') AND c.name IN ('FinalAmount','ReceivedAtVenue','DebtAmount','NotReceived','FinalCommissionApplied','DebtPaidByWallet','CompleteDetail','CompletedByUserId','DoneDate','DebtPaidDate','CommissionPercent') OR t.name='SchoolReserves' AND c.name='ScheduledAt')")
    [pscustomobject]@{ database=$builder.InitialCatalog; baselinePresent=[bool]$baseline; recordedMigrations=$recorded; newTables=$tables; newColumns=$columns; applying=[bool]$Apply } | ConvertTo-Json -Compress
    if (-not $Apply) { return }
    if ($baseline -ne 1) { throw 'Required NotificationWorkflows baseline is missing; no changes applied.' }
    $sql = Get-Content -LiteralPath $sqlPath -Raw
    $sql = $sql -replace '(?m)^BEGIN TRANSACTION;\s*$', '' -replace '(?m)^COMMIT;\s*$', '' -replace '(?m)^GO\s*$', ''
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    Execute "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilReserveCompletionMigration',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Migration lock unavailable',1;"
    $recorded = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId IN ($migrationList)")
    # An all-or-nothing script may only start from a clean baseline or an already applied state.
    if ($recorded -ne 0 -and $recorded -ne 4) { throw 'Partial migration history found; no changes applied.' }
    $tables = [int](Scalar "SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND name IN ($tableNames)")
    if ($recorded -eq 0 -and ($tables -ne 0 -or $columns -ne 0)) { throw 'Partial schema exists without migration history; no changes applied.' }
    $auditDirectory = Join-Path (Split-Path -Parent $backendRoot) ('backups/reserve-completion/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    $schemaBefore = [string](Scalar "DECLARE @j nvarchar(max)=(SELECT t.name [table],c.name [column],TYPE_NAME(c.user_type_id) [type],c.max_length,c.is_nullable FROM sys.tables t JOIN sys.columns c ON c.object_id=t.object_id ORDER BY t.name,c.column_id FOR JSON PATH); SELECT @j;")
    [pscustomobject]@{ database=$builder.InitialCatalog; baseline='20261119102143_NotificationWorkflows'; recordedMigrationsBefore=$recorded; newTablesBefore=$tables; schemaBefore=($schemaBefore | ConvertFrom-Json); scriptSha256=(Get-FileHash -LiteralPath $sqlPath -Algorithm SHA256).Hash } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $auditDirectory 'before.json') -Encoding utf8
    if ($recorded -eq 0) { Execute $sql }
    $historyAfter = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId IN ($migrationList)")
    $tablesAfter = [int](Scalar "SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND name IN ($tableNames)")
    $columnsAfter = [int](Scalar "SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id WHERE t.schema_id=SCHEMA_ID('dbo') AND (t.name IN ('ClinicReserves','CoachReserves','GroomerReserves','CompanionReserves') AND c.name='FinalCommissionApplied' OR t.name IN ('PansionReserves','SchoolReserves') AND c.name IN ('FinalAmount','ReceivedAtVenue','DebtAmount','NotReceived','FinalCommissionApplied','DebtPaidByWallet','CompleteDetail','CompletedByUserId','DoneDate','DebtPaidDate','CommissionPercent') OR t.name='SchoolReserves' AND c.name='ScheduledAt')")
    $newTableColumns = [int](Scalar "SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id WHERE t.schema_id=SCHEMA_ID('dbo') AND t.name IN ($tableNames)")
    $indexes = [int](Scalar "SELECT COUNT(*) FROM sys.indexes WHERE name IN ('IX_ReserveInvoices_Kind_ReserveId','IX_ReservePackageAdjustments_Kind_ReserveId_CreatedAt','IX_ReserveExtraPackages_Kind_VenueId','IX_ReserveExtraPackageItems_Kind_ReserveId') AND is_disabled=0")
    if ($historyAfter -ne 4 -or $tablesAfter -ne 4 -or $columnsAfter -ne 27 -or $newTableColumns -ne 37 -or $indexes -ne 4) {
        throw "Schema verification failed (history=$historyAfter tables=$tablesAfter columns=$columnsAfter tableColumns=$newTableColumns indexes=$indexes); rolling back."
    }
    $transaction.Commit(); $transaction.Dispose(); $transaction=$null
    $receipt = [pscustomobject]@{ database=$builder.InitialCatalog; status=$(if($recorded){'AlreadyAppliedVerified'}else{'Applied'}); migrations=$migrations; verifiedTables=$tablesAfter; verifiedReserveColumns=$columnsAfter; verifiedNewTableColumns=$newTableColumns; verifiedIndexes=$indexes; appliedAtUtc=[DateTime]::UtcNow; auditDirectory=$auditDirectory; scriptSha256=(Get-FileHash -LiteralPath $sqlPath -Algorithm SHA256).Hash }
    $receipt | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $auditDirectory 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Depth 4 -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    $sqlError = $_.Exception
    while ($sqlError.InnerException -and -not ($sqlError -is [System.Data.SqlClient.SqlException])) { $sqlError=$sqlError.InnerException }
    if ($sqlError -is [System.Data.SqlClient.SqlException]) { throw ('Reserve completion migration failed with SQL error ' + $sqlError.Number + '; credentials suppressed.') }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
