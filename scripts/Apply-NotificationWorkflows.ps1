[CmdletBinding()]
param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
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
    try { $command.Transaction = $script:transaction; $command.CommandTimeout = 60; $command.CommandText = $Sql; return $command.ExecuteScalar() }
    finally { $command.Dispose() }
}
function Execute([string]$Sql) {
    $command = $connection.CreateCommand()
    try { $command.Transaction = $script:transaction; $command.CommandTimeout = 60; $command.CommandText = $Sql; [void]$command.ExecuteNonQuery() }
    finally { $command.Dispose() }
}
$migration = '20261119102143_NotificationWorkflows'
$tableFilter = "'CoachTrainingSessions','NotificationCampaigns','OrderDeliveryResolutions','PansionStayEvents'"
try {
    $connection.Open()
    $baseline = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261118180000_ClubLoyaltyPolicy'")
    $recorded = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration'")
    $tables = [int](Scalar "SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND name IN ($tableFilter)")
    [pscustomobject]@{ database=$builder.InitialCatalog; baselinePresent=[bool]$baseline; migrationRecorded=[bool]$recorded; workflowTables=$tables; applying=[bool]$Apply } | ConvertTo-Json -Compress
    if (-not $Apply) { return }
    if ($baseline -ne 1) { throw 'Required ClubLoyaltyPolicy baseline is missing; no migration applied.' }
    $sql = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'NotificationWorkflows.sql') -Raw
    # The reviewed EF script has one transaction; the runner owns it to verify before commit.
    $sql = $sql -replace '(?m)^BEGIN TRANSACTION;\s*$', '' -replace '(?m)^COMMIT;\s*$', '' -replace '(?m)^GO\s*$', ''
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    Execute "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilNotificationWorkflowsMigration',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Migration lock unavailable',1;"
    $recorded = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration'")
    $tables = [int](Scalar "SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND name IN ($tableFilter)")
    if ($recorded -eq 0 -and $tables -ne 0) { throw 'Partial workflow schema exists without migration history; no changes applied.' }
    $auditDirectory = Join-Path (Split-Path -Parent $backendRoot) ('backups/notification-workflows/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    $schemaBefore = [string](Scalar "DECLARE @schema nvarchar(max)=(SELECT t.name [table],c.name [column],TYPE_NAME(c.user_type_id) [type],c.max_length,c.is_nullable FROM sys.tables t JOIN sys.columns c ON c.object_id=t.object_id ORDER BY t.name,c.column_id FOR JSON PATH); SELECT @schema;")
    [pscustomobject]@{ database=$builder.InitialCatalog; migration=$migration; migrationRecordedBefore=[bool]$recorded; workflowTablesBefore=$tables; schemaBefore=($schemaBefore | ConvertFrom-Json); scriptSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'NotificationWorkflows.sql') -Algorithm SHA256).Hash } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $auditDirectory 'before.json') -Encoding utf8
    Execute $sql
    $verifiedTables = [int](Scalar "SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo') AND name IN ($tableFilter)")
    $verifiedHistory = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration'")
    $checks = [int](Scalar "SELECT COUNT(*) FROM sys.check_constraints WHERE parent_object_id IN(SELECT object_id FROM sys.tables WHERE name IN ($tableFilter)) AND is_disabled=0 AND is_not_trusted=0")
    if ($verifiedTables -ne 4 -or $verifiedHistory -ne 1 -or $checks -ne 5) { throw 'Migration verification failed; rolling back.' }
    $transaction.Commit(); $transaction.Dispose(); $transaction=$null
    $receipt = [pscustomobject]@{ database=$builder.InitialCatalog; migration=$migration; status=$(if($recorded){'AlreadyAppliedVerified'}else{'Applied'}); workflowTables=$verifiedTables; enabledTrustedChecks=$checks; appliedAtUtc=[DateTime]::UtcNow; auditDirectory=$auditDirectory }
    $receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $auditDirectory 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    if ($_.Exception -is [System.Data.SqlClient.SqlException]) { throw ('Notification migration failed with SQL error ' + $_.Exception.Number + '; credentials suppressed.') }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
