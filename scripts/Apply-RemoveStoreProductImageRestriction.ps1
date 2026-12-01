[CmdletBinding()]
param([switch]$Apply, [string]$LocalServer)

$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$migrationId = '20261129080000_RemoveStoreProductImageRestriction'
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
if ($LocalServer) { $builder['Data Source'] = $LocalServer }
$builder['Connect Timeout'] = 15
$builder['Application Name'] = 'Pastil restore seller catalog availability'
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$transaction = $null
$auditDirectory = Join-Path (Split-Path -Parent $backendRoot) ('backups/store-image-restriction-removal/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))

function Invoke-RepairSql([string]$Sql, [switch]$Scalar) {
    $command = $connection.CreateCommand()
    $command.Transaction = $script:transaction
    $command.CommandTimeout = 180
    $command.CommandText = $Sql
    try {
        if ($Scalar) { return $command.ExecuteScalar() }
        [void]$command.ExecuteNonQuery()
    } finally { $command.Dispose() }
}

function Get-AvailabilitySnapshot {
    [string](Invoke-RepairSql @'
SELECT CAST((SELECT DB_NAME() AS databaseName,SYSUTCDATETIME() AS atUtc,
 (SELECT COUNT(*) FROM dbo.ProductItems WHERE Deleted=0 AND SystemActive=1) AS activeItems,
 (SELECT COUNT(*) FROM dbo.Products WHERE Deleted=0 AND Price>0 AND StatusId=(SELECT TOP(1) Id FROM dbo.Codes WHERE Label=N'ProductStatus_Available')) AS availableProducts,
 (SELECT COUNT(*) FROM sys.triggers WHERE name IN
 (N'TR_ProductItems_RequireStoreImage',N'TR_ProductImageSuggestions_RefreshAvailability',N'TR_MissingProducts_RefreshAvailability',N'TR_Products_RefreshStoreImageAvailability')) AS restrictionTriggers,
 JSON_QUERY((SELECT s.Id,s.Name,COUNT(*) AS items,
 SUM(CASE WHEN pi.Active=1 THEN 1 ELSE 0 END) AS manuallyActive,
 SUM(CASE WHEN pi.Quantity>0 THEN 1 ELSE 0 END) AS withStock,
 SUM(CASE WHEN pi.SystemActive=1 THEN 1 ELSE 0 END) AS availableItems
 FROM dbo.ProductItems pi JOIN dbo.Stores s ON s.Id=pi.StoreId WHERE pi.Deleted=0
 GROUP BY s.Id,s.Name ORDER BY s.Id FOR JSON PATH)) AS stores
 FOR JSON PATH,WITHOUT_ARRAY_WRAPPER) AS nvarchar(max));
'@ -Scalar)
}

try {
    $connection.Open()
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    $before = Get-AvailabilitySnapshot
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'before.json'),$before)
    foreach ($name in @('UpdateProductPrice','UpdateProductItemDiscount','TR_ProductItems_RequireStoreImage','TR_ProductImageSuggestions_RefreshAvailability','TR_MissingProducts_RefreshAvailability','TR_Products_RefreshStoreImageAvailability')) {
        $definition = Invoke-RepairSql "SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.$name'));" -Scalar
        if ($definition -is [string]) { [IO.File]::WriteAllText((Join-Path $auditDirectory ($name+'.sql')),$definition) }
        elseif ($name -in @('UpdateProductPrice','UpdateProductItemDiscount')) { throw ('Required procedure missing: '+$name) }
    }
    if (-not $Apply) {
        [pscustomobject]@{status='Inspected';snapshot=($before|ConvertFrom-Json);auditDirectory=$auditDirectory} | ConvertTo-Json -Depth 6
        return
    }
    $transaction = $connection.BeginTransaction()
    # Do not hold exclusive data locks across live cache triggers. The exact before/after
    # comparison below rolls back if any seller data changes during this transaction.
    Invoke-RepairSql @'
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;
DROP TRIGGER IF EXISTS dbo.TR_ProductItems_RequireStoreImage;
DROP TRIGGER IF EXISTS dbo.TR_ProductImageSuggestions_RefreshAvailability;
DROP TRIGGER IF EXISTS dbo.TR_MissingProducts_RefreshAvailability;
DROP TRIGGER IF EXISTS dbo.TR_Products_RefreshStoreImageAvailability;
SELECT * INTO #BeforeProducts FROM dbo.Products OPTION (MAXDOP 1);
SELECT * INTO #BeforeItems FROM dbo.ProductItems OPTION (MAXDOP 1);
'@
    $itemsBefore = [string](Invoke-RepairSql 'SELECT CAST((SELECT * FROM #BeforeItems ORDER BY Id FOR JSON PATH) AS nvarchar(max));' -Scalar)
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'product-items-before.json'),$itemsBefore)
    $productsBefore = [string](Invoke-RepairSql 'SELECT CAST((SELECT Id,Price,BasePrice,DiscountPercent,DiscountGroupId,DiscountEndDate,StatusId,UpdateDate FROM #BeforeProducts ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES) AS nvarchar(max));' -Scalar)
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'products-before.json'),$productsBefore)
    Invoke-RepairSql (Get-Content -LiteralPath (Join-Path $PSScriptRoot 'RemoveStoreProductImageRestriction.sql') -Raw)

    # Compare every seller column except the computed availability and cache timestamp.
    $changedSellerRows = [int](Invoke-RepairSql @'
DECLARE @columns nvarchar(max)=(SELECT STRING_AGG(CONVERT(nvarchar(max),QUOTENAME(name)),N',') WITHIN GROUP(ORDER BY column_id)
 FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.ProductItems') AND name NOT IN(N'SystemActive',N'UpdateDate'));
DECLARE @sql nvarchar(max)=N'SELECT (SELECT COUNT(*) FROM (SELECT '+@columns+N' FROM dbo.ProductItems EXCEPT SELECT '+@columns+N' FROM #BeforeItems) a)+(SELECT COUNT(*) FROM (SELECT '+@columns+N' FROM #BeforeItems EXCEPT SELECT '+@columns+N' FROM dbo.ProductItems) b);';
EXEC sys.sp_executesql @sql;
'@ -Scalar)
    if ($changedSellerRows -ne 0) { throw 'Seller data preservation failed; rolling back.' }
    $invalidItems = [int](Invoke-RepairSql @'
SELECT COUNT(*) FROM dbo.ProductItems pi
JOIN dbo.Products p ON p.Id=pi.ProductId JOIN dbo.Stores s ON s.Id=pi.StoreId
WHERE pi.Deleted=0 AND pi.SystemActive <> CASE WHEN pi.Active=1 AND pi.Price>0 AND pi.BasePrice>0 AND pi.Quantity>0
 AND p.Active=1 AND p.Deleted=0 AND s.Active=1 AND s.Deleted=0
 AND p.StatusId NOT IN(SELECT Id FROM dbo.Codes WHERE Label IN(N'ProductStatus_Draft',N'ProductStatus_NotSell',N'ProductStatus_Soon',N'ProductStatus_Soo')) THEN 1 ELSE 0 END;
'@ -Scalar)
    if ($invalidItems -ne 0) { throw 'Availability does not match seller stock and activation; rolling back.' }
    $invalidPrices = [int](Invoke-RepairSql @'
SELECT COUNT(*) FROM dbo.Products p
OUTER APPLY (SELECT TOP(1) pi.Price,pi.BasePrice FROM dbo.ProductItems pi JOIN dbo.Stores s ON s.Id=pi.StoreId
 WHERE pi.ProductId=p.Id AND pi.Active=1 AND pi.Deleted=0 AND pi.Price>0 AND pi.Quantity>0 AND pi.SystemActive=1 AND s.Active=1 AND s.Deleted=0 ORDER BY pi.Price,pi.Id) best
WHERE EXISTS(SELECT 1 FROM dbo.ProductItems pi WHERE pi.ProductId=p.Id AND pi.Deleted=0)
AND (p.Price<>ISNULL(best.Price,0) OR p.BasePrice<>ISNULL(best.BasePrice,0));
'@ -Scalar)
    if ($invalidPrices -ne 0) { throw 'Catalog prices do not match existing seller prices; rolling back.' }
    $prepared = (Get-AvailabilitySnapshot) | ConvertFrom-Json
    if ($prepared.restrictionTriggers -ne 0) { throw 'Image restriction triggers remain; rolling back.' }
    Invoke-RepairSql "IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migrationId') INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'$migrationId',N'9.0.0');"
    $transaction.Commit()
    $transaction.Dispose()
    $transaction=$null
    $connection.Close()
    $connection.Open()
    $after = Get-AvailabilitySnapshot
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'after.json'),$after)
    $receipt=[pscustomobject]@{status='AppliedAndVerified';migration=$migrationId;sellerDataChanges=$changedSellerRows;invalidAvailability=$invalidItems;invalidCatalogPrices=$invalidPrices;before=($before|ConvertFrom-Json);after=($after|ConvertFrom-Json);auditDirectory=$auditDirectory}
    $receiptJson=$receipt|ConvertTo-Json -Depth 7
    [IO.File]::WriteAllText((Join-Path $auditDirectory 'receipt.json'),$receiptJson)
    $receiptJson
} catch {
    if ($transaction) { try {$transaction.Rollback()} catch {} }
    $exception=$_.Exception
    while ($exception.InnerException -and $exception -isnot [Data.SqlClient.SqlException]) {$exception=$exception.InnerException}
    if ($exception -is [Data.SqlClient.SqlException]) { throw ('Repair failed; SQL error '+$exception.Number+' at line '+$exception.LineNumber+'. '+$exception.Message) }
    throw ('Repair did not finish. '+$exception.Message+' Audit: '+$auditDirectory)
} finally {
    if ($transaction) {$transaction.Dispose()}
    $connection.Dispose()
}
