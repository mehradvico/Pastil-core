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
if (-not $connectionValue) { throw 'Database connection is not configured.' }
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$transaction = $null
$migration = '20261122210000_ProductOrderDiscountFundingSnapshot'
function Scalar([string]$sql) {
    $q = $connection.CreateCommand(); $q.Transaction = $script:transaction; $q.CommandTimeout = 90; $q.CommandText = $sql
    try { $q.ExecuteScalar() } finally { $q.Dispose() }
}
function Execute([string]$sql) {
    $q = $connection.CreateCommand(); $q.Transaction = $script:transaction; $q.CommandTimeout = 90; $q.CommandText = $sql
    try { [void]$q.ExecuteNonQuery() } finally { $q.Dispose() }
}
function Verify {
    $history = [int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration'")
    $columns = [int](Scalar @'
SELECT COUNT(*) FROM sys.columns c JOIN sys.tables t ON t.object_id=c.object_id
WHERE t.schema_id=SCHEMA_ID('dbo') AND c.is_nullable=1 AND (
 (t.name='ProductOrders' AND c.name IN ('SiteFundedDiscount','ProviderFundedDiscount') AND TYPE_NAME(c.user_type_id)='float') OR
 (t.name='ProductOrders' AND c.name='RebateSiteFundedPercent' AND TYPE_NAME(c.user_type_id)='decimal' AND c.precision=5 AND c.scale=2) OR
 (t.name='ProductOrderStores' AND c.name='CommissionPercent' AND TYPE_NAME(c.user_type_id)='decimal' AND c.precision=18 AND c.scale=2))
'@)
    [pscustomobject]@{ history=$history; verifiedColumns=$columns }
}
try {
    $connection.Open()
    $before = Verify
    if (-not $Apply) { $before | ConvertTo-Json -Compress; return }
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    Execute "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilProductOrderDiscountFundingSchema',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Migration lock unavailable',1;"
    $locked = Verify
    $auditPath = Join-Path (Split-Path -Parent $backendRoot) ('backups/product-order-funding-schema/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditPath -Force)
    $locked | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $auditPath 'before.json') -Encoding utf8
    if ($locked.history -eq 0) {
        Execute @'
IF COL_LENGTH('dbo.ProductOrders','SiteFundedDiscount') IS NULL ALTER TABLE dbo.ProductOrders ADD SiteFundedDiscount float NULL;
IF COL_LENGTH('dbo.ProductOrders','ProviderFundedDiscount') IS NULL ALTER TABLE dbo.ProductOrders ADD ProviderFundedDiscount float NULL;
IF COL_LENGTH('dbo.ProductOrders','RebateSiteFundedPercent') IS NULL ALTER TABLE dbo.ProductOrders ADD RebateSiteFundedPercent decimal(5,2) NULL;
IF COL_LENGTH('dbo.ProductOrderStores','CommissionPercent') IS NULL ALTER TABLE dbo.ProductOrderStores ADD CommissionPercent decimal(18,2) NULL;
'@
        if ((Verify).verifiedColumns -ne 4) { throw 'Existing schema does not match the migration; rolling back.' }
        Execute "INSERT INTO dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'$migration',N'9.0.0');"
    }
    $verified = Verify
    if ($verified.history -ne 1 -or $verified.verifiedColumns -ne 4) { throw 'Migration verification failed; rolling back.' }
    $transaction.Commit(); $transaction.Dispose(); $transaction = $null
    $connection.Close(); $connection.Open()
    $after = Verify
    if ($after.history -ne 1 -or $after.verifiedColumns -ne 4) { throw 'Postcommit migration verification failed.' }
    $receipt = [pscustomobject]@{ status=$(if($locked.history){'AlreadyAppliedVerified'}else{'AppliedAndVerified'}); migration=$migration; schema=$after; appliedAtUtc=[DateTime]::UtcNow; auditDirectory=$auditPath }
    $receipt | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $auditPath 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Depth 5 -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    $errorValue = $_.Exception
    while ($errorValue.InnerException -and -not ($errorValue -is [Data.SqlClient.SqlException])) { $errorValue = $errorValue.InnerException }
    if ($errorValue -is [Data.SqlClient.SqlException]) { throw ('Product-order funding migration SQL error ' + $errorValue.Number + ' at line ' + $errorValue.LineNumber + '; credentials suppressed.') }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
