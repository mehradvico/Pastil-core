$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') { $connectionValue = $matches[1].Trim().Trim('"').Trim("'"); break }
    }
}
if (-not $connectionValue) { throw 'Database connection is not configured.' }
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
function Rows([string]$sql) {
    $q = $connection.CreateCommand(); $q.CommandTimeout = 120; $q.CommandText = $sql
    $reader = $null
    try {
        $reader = $q.ExecuteReader()
        while ($reader.Read()) {
            $record = [ordered]@{}
            for ($i=0; $i -lt $reader.FieldCount; $i++) { $record[$reader.GetName($i)] = $(if ($reader.IsDBNull($i)) { $null } else { $reader.GetValue($i) }) }
            [pscustomobject]$record
        }
    } finally { if ($reader) { $reader.Dispose() }; $q.Dispose() }
}
try {
    $connection.Open()
    $orders = @(Rows @'
SELECT o.Id,o.OrderCode,o.CreateDate,o.IsPaid,o.Deleted,o.Permitted,o.ProductOrderStatusId,o.ProductOrderStateId,
 o.Price,o.BasePrice,o.DiscountPrice,o.PaymentPrice,o.SiteShare,o.StoreShare,o.PastilFundedAmount,o.DeliveryPrice,
 o.ClubDeliveryDiscount,o.RebatePrice,o.RebateId,o.SiteFundedDiscount,o.ProviderFundedDiscount,o.RebateSiteFundedPercent,o.UserReceived,
 CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.SettlementStores l WHERE l.ProductOrderId=o.Id) THEN 1 ELSE 0 END AS bit) HasSettlement
FROM dbo.ProductOrders o ORDER BY o.CreateDate,o.Id;
'@)
    $stores = @(Rows @'
SELECT s.Id,s.ProductOrderId,s.StoreId,s.Price,s.BasePrice,s.PaymentPrice,s.DeliveryPrice,s.CommissionPercent,s.Deleted,s.Edited,st.ProviderId
FROM dbo.ProductOrderStores s LEFT JOIN dbo.Stores st ON st.Id=s.StoreId ORDER BY s.ProductOrderId,s.Id;
'@)
    $items = @(Rows @'
SELECT i.Id,i.ProductOrderStoreId,i.ProductItemId,i.Count,i.Price,i.BasePrice,i.DiscountPrice,i.PastilDiscountUnit,i.Deleted,i.Edited
FROM dbo.ProductOrderItems i ORDER BY i.ProductOrderStoreId,i.Id;
'@)
    $snapshots = @(Rows @'
SELECT Id,SourceKey,Gross,Commission,DiscountTotal,PaidItems,CommissionSnapshotJson,Reversed,Awarded,PaidAtUtc
FROM dbo.ClubOrderPointSnapshots WHERE SourceType=1 ORDER BY SourceKey;
'@)
    $settlements = @(Rows @'
SELECT l.Id,l.SettlementId,l.ProductOrderId,s.ProviderId,s.Kind,s.PaidPrice,s.ItemCount,s.CreateDate
FROM dbo.SettlementStores l JOIN dbo.Settlements s ON s.Id=l.SettlementId ORDER BY l.Id;
'@)
    $costs = @(Rows @'
SELECT OrderId,RewardType,GrossValue,PastilFundedValue,CreateDate
FROM dbo.ClubRewardCostTransactions WHERE OrderId IS NOT NULL ORDER BY OrderId;
'@)
    $auditPath = Join-Path (Split-Path -Parent $backendRoot) ('backups/product-order-accounting/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditPath -Force)
    $data = [ordered]@{ capturedAtUtc=[DateTime]::UtcNow; orders=$orders; stores=$stores; items=$items; snapshots=$snapshots; settlements=$settlements; rewardCosts=$costs }
    $data | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $auditPath 'financial-audit.json') -Encoding utf8
    $shipping = @($stores | Where-Object { -not $_.Deleted } | Group-Object ProductOrderId | ForEach-Object { [pscustomobject]@{id=$_.Name; value=($_.Group | Measure-Object DeliveryPrice -Sum).Sum} })
    $delivery = @{}; foreach ($row in $shipping) { $delivery[$row.id] = $row.value }
    $summary = [pscustomobject]@{
        orders=$orders.Count; paidOrders=@($orders | Where-Object IsPaid).Count
        completedPaidOrders=@($orders | Where-Object { $_.IsPaid -and -not $_.Deleted -and $_.ProductOrderStatusId -eq 18 -and $_.ProductOrderStateId -ne 21 -and $_.UserReceived -ne $false }).Count
        settledOrders=@($orders | Where-Object { $_.Permitted -or $_.HasSettlement }).Count
        settlementLinks=$settlements.Count
        paidUnsettled=@($orders | Where-Object { $_.IsPaid -and -not $_.Deleted -and -not $_.Permitted -and -not $_.HasSettlement }).Count
        paidUnsettledWithShipping=@($orders | Where-Object { $_.IsPaid -and -not $_.Deleted -and -not $_.Permitted -and -not $_.HasSettlement -and $delivery[$_.Id] -gt 0 }).Count
        paidUnsettledOutOfBalance=@($orders | Where-Object { $_.IsPaid -and -not $_.Deleted -and -not $_.Permitted -and -not $_.HasSettlement -and [Math]::Abs($_.PaymentPrice-$_.StoreShare-$_.SiteShare) -gt 0.01 }).Count
        rateSnapshots=$snapshots.Count; capturedItemRates=@($snapshots | Where-Object { $_.CommissionSnapshotJson }).Count
        auditDirectory=$auditPath
    }
    $summary | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $auditPath 'summary.json') -Encoding utf8
    $summary | ConvertTo-Json -Compress
} catch {
    $errorValue=$_.Exception
    while ($errorValue.InnerException -and -not ($errorValue -is [Data.SqlClient.SqlException])) { $errorValue=$errorValue.InnerException }
    if ($errorValue -is [Data.SqlClient.SqlException]) { throw ('Order accounting audit SQL error '+$errorValue.Number+' at line '+$errorValue.LineNumber+'; credentials suppressed.') }
    throw
} finally { $connection.Dispose() }
