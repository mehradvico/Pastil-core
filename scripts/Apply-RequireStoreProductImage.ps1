[CmdletBinding()]
param([switch]$Apply)

if ($Apply) {
    throw 'Superseded: store-specific images must not restrict sales. Use Apply-RemoveStoreProductImageRestriction.ps1 instead.'
}

$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$migrationId = '20261128140000_RequireStoreProductImage'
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
$auditDirectory = Join-Path (Split-Path -Parent $backendRoot) ('backups/store-product-image/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))

function Invoke-ImageSql([string]$Sql, [switch]$Scalar) {
    $command = $connection.CreateCommand()
    $command.Transaction = $script:transaction
    $command.CommandTimeout = 180
    $command.CommandText = $Sql
    try {
        if ($Scalar) { return $command.ExecuteScalar() }
        [void]$command.ExecuteNonQuery()
    } finally { $command.Dispose() }
}

function Get-ImageSnapshot {
    return [string](Invoke-ImageSql @'
SELECT CAST((SELECT DB_NAME() AS databaseName, SYSUTCDATETIME() AS atUtc,
 (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261128140000_RequireStoreProductImage') AS migrationCount,
 (SELECT COUNT(*) FROM sys.triggers WHERE name IN
  (N'TR_ProductItems_RequireStoreImage',N'TR_ProductImageSuggestions_RefreshAvailability',
   N'TR_MissingProducts_RefreshAvailability',N'TR_Products_RefreshStoreImageAvailability') AND is_disabled=0) AS enabledTriggers,
 (SELECT COUNT(*) FROM dbo.ProductItems WHERE Deleted=0 AND SystemActive=1) AS activeItems,
 (SELECT COUNT(*) FROM dbo.Products WHERE StatusId=8 AND Price>0 AND Deleted=0) AS availableProducts
FOR JSON PATH, WITHOUT_ARRAY_WRAPPER) AS nvarchar(max));
'@ -Scalar)
}

try {
    $connection.Open()
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    $before = Get-ImageSnapshot
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'before.json'), $before)
    foreach ($procedure in @('UpdateProductPrice', 'UpdateProductItemDiscount')) {
        $source = Invoke-ImageSql "SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.$procedure'));" -Scalar
        if (-not ($source -is [string]) -or [string]::IsNullOrWhiteSpace($source)) {
            throw ('Required procedure source is unavailable: ' + $procedure)
        }
        [IO.File]::WriteAllText((Join-Path $auditDirectory ($procedure + '.sql')), $source)
    }
    if (-not $Apply) {
        [pscustomobject]@{ status='Inspected'; snapshot=($before | ConvertFrom-Json); auditDirectory=$auditDirectory } | ConvertTo-Json -Depth 4
        return
    }

    $transaction = $connection.BeginTransaction()
    Invoke-ImageSql "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000;"
    $recorded = [int](Invoke-ImageSql "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migrationId';" -Scalar)
    if ($recorded -eq 0) {
        $sql = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RequireStoreProductImage.sql') -Raw -Encoding UTF8
        foreach ($batch in [regex]::Split($sql, '(?im)^\s*GO\s*\r?$')) {
            if (-not [string]::IsNullOrWhiteSpace($batch)) { Invoke-ImageSql $batch }
        }
        Invoke-ImageSql "INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'$migrationId',N'9.0.0');"
    }
    $invalid = [long](Invoke-ImageSql @'
SELECT COUNT_BIG(*) FROM dbo.ProductItems item
WHERE item.Deleted=0 AND item.SystemActive=1 AND NOT EXISTS (
 SELECT 1 FROM dbo.StoreProductImages image WHERE image.ProductId=item.ProductId AND image.StoreId=item.StoreId);
'@ -Scalar)
    if ($invalid -ne 0) { throw 'Availability verification failed: active offers without a store image remain.' }
    $prepared = (Get-ImageSnapshot) | ConvertFrom-Json
    if ($prepared.migrationCount -ne 1 -or $prepared.enabledTriggers -ne 4) {
        throw 'Migration history or availability triggers are incomplete.'
    }
    $transaction.Commit()
    $transaction.Dispose()
    $transaction = $null
    $connection.Close()
    $connection.Open()
    $verified = Get-ImageSnapshot
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'verified.json'), $verified)
    $receipt = [pscustomobject]@{ status='AppliedAndVerified'; migration=$migrationId; snapshot=($verified | ConvertFrom-Json); activeOffersWithoutStoreImage=$invalid; auditDirectory=$auditDirectory }
    $receiptJson = $receipt | ConvertTo-Json -Depth 4
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'receipt.json'), $receiptJson)
    $receiptJson
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    $errorObject = $_.Exception
    while ($errorObject.InnerException) { $errorObject = $errorObject.InnerException }
    if ($errorObject -is [Data.SqlClient.SqlException]) {
        throw ('Store image migration failed with SQL error ' + $errorObject.Number + ' at line ' + $errorObject.LineNumber + '. ' + $errorObject.Message)
    }
    throw ('Store image migration did not finish (' + $errorObject.GetType().Name + '). Audit directory: ' + $auditDirectory)
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
