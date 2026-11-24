param([Parameter(Mandatory=$true)][string]$PlanPath, [switch]$Apply)
$ErrorActionPreference='Stop'
$backendRoot=Split-Path -Parent $PSScriptRoot
$resolvedPlan=(Resolve-Path -LiteralPath $PlanPath).Path
$plan=Get-Content -LiteralPath $resolvedPlan -Raw | ConvertFrom-Json
$connectionValue=[Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if(-not $connectionValue){foreach($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')){if($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$'){$connectionValue=$matches[1].Trim().Trim('"').Trim("'");break}}}
if(-not $connectionValue){throw 'Database connection is not configured.'}
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue);$builder['Connect Timeout']=15
$connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString);$transaction=$null
$culture=[Globalization.CultureInfo]::InvariantCulture
function Command([string]$sql,[hashtable]$parameters=@{}){
 $q=$connection.CreateCommand();$q.Transaction=$script:transaction;$q.CommandTimeout=120;$q.CommandText=$sql
 foreach($name in $parameters.Keys){
  $entry=$parameters[$name]
  $p=$q.Parameters.Add($name,$entry.type)
  if($entry.ContainsKey('precision')){$p.Precision=$entry.precision;$p.Scale=$entry.scale}
  $p.Value=$(if($null -eq $entry.value){[DBNull]::Value}else{$entry.value})
 }
 return $q
}
function Scalar([string]$sql,[hashtable]$parameters=@{}){$q=Command $sql $parameters;try{$q.ExecuteScalar()}finally{$q.Dispose()}}
function Rows([string]$sql,[hashtable]$parameters=@{}){
 $q=Command $sql $parameters;$reader=$null
 try{$reader=$q.ExecuteReader();while($reader.Read()){$record=[ordered]@{};for($i=0;$i -lt $reader.FieldCount;$i++){$record[$reader.GetName($i)]=$(if($reader.IsDBNull($i)){$null}else{$reader.GetValue($i)})};[pscustomobject]$record}}
 finally{if($reader){$reader.Dispose()};$q.Dispose()}
}
function StringParameter($value){@{type=[Data.SqlDbType]::VarChar;value=[string]$value}}
function NumberParameter($value){@{type=[Data.SqlDbType]::Float;value=[double]::Parse([string]$value,$culture)}}
function DecimalParameter($value,[byte]$precision){@{type=[Data.SqlDbType]::Decimal;value=[decimal]::Parse([string]$value,$culture);precision=$precision;scale=[byte]2}}
function Equal($actual,$expected){
 if($null -eq $actual -or $null -eq $expected){return ($null -eq $actual -and $null -eq $expected)}
 if($actual -is [bool]){return $actual -eq $expected}
 if($actual -is [DateTime]){
  $expectedDate=$(if($expected -is [DateTime]){$expected}else{[DateTime]::Parse([string]$expected,$culture,[Globalization.DateTimeStyles]::RoundtripKind)})
  return $actual.Ticks -eq $expectedDate.Ticks
 }
 if($actual -is [ValueType]){return [decimal]$actual -eq [decimal]::Parse([string]$expected,$culture)}
 return [string]$actual -ceq [string]$expected
}
function AssertRecord($actual,$expected,[string]$label){
 foreach($field in $expected.PSObject.Properties){
  if(-not (Equal $actual.($field.Name) $field.Value)){throw "Financial evidence changed ($label/$($field.Name)); no changes committed."}
 }
}
function ProtectedState {
 $flags=Scalar @'
SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',(SELECT Id,Permitted FROM dbo.ProductOrders ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES)),2);
'@
 $orders=Scalar @'
SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',(SELECT o.* FROM dbo.ProductOrders o WHERE o.Permitted=1 OR EXISTS(SELECT 1 FROM dbo.SettlementStores l WHERE l.ProductOrderId=o.Id) ORDER BY o.Id FOR JSON PATH,INCLUDE_NULL_VALUES)),2);
'@
 $settlements=Scalar @'
SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',(SELECT * FROM dbo.Settlements ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES)),2);
'@
 $links=Scalar @'
SELECT CONVERT(varchar(64),HASHBYTES('SHA2_256',(SELECT * FROM dbo.SettlementStores ORDER BY Id FOR JSON PATH,INCLUDE_NULL_VALUES)),2);
'@
 [pscustomobject]@{flags=$flags;settledOrders=$orders;settlements=$settlements;links=$links}
}
try{
 $connection.Open()
 $transaction=$connection.BeginTransaction([Data.IsolationLevel]::Serializable)
 [void](Scalar "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilHistoricalOrderAccountingRepair',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Financial repair lock unavailable',1; SELECT 1;")
 $stateBefore=ProtectedState
 $verified=[Collections.Generic.List[object]]::new();$skipped=[Collections.Generic.List[string]]::new()
 foreach($repair in $plan.repairs){
  $idParams=@{'@id'=(StringParameter $repair.id)}
  $current=@(Rows @'
SELECT o.Id,o.OrderCode,o.CreateDate,o.IsPaid,o.Deleted,o.Permitted,o.ProductOrderStatusId,o.ProductOrderStateId,
 o.Price,o.BasePrice,o.DiscountPrice,o.PaymentPrice,o.SiteShare,o.StoreShare,o.PastilFundedAmount,o.DeliveryPrice,
 o.ClubDeliveryDiscount,o.RebatePrice,o.RebateId,o.SiteFundedDiscount,o.ProviderFundedDiscount,o.RebateSiteFundedPercent,o.UserReceived,
 CAST(CASE WHEN EXISTS(SELECT 1 FROM dbo.SettlementStores l WHERE l.ProductOrderId=o.Id) THEN 1 ELSE 0 END AS bit) HasSettlement
FROM dbo.ProductOrders o WITH(UPDLOCK,HOLDLOCK) WHERE o.Id=@id;
'@ $idParams)
  if($current.Count -ne 1){throw 'A planned order no longer exists; no changes committed.'}
  if($current[0].Permitted -or $current[0].HasSettlement){$skipped.Add([string]$repair.id);continue}
  AssertRecord $current[0] $repair.order 'order'
  $stores=@(Rows @'
SELECT s.Id,s.ProductOrderId,s.StoreId,s.Price,s.BasePrice,s.PaymentPrice,s.DeliveryPrice,s.CommissionPercent,s.Deleted,s.Edited,st.ProviderId
FROM dbo.ProductOrderStores s WITH(UPDLOCK,HOLDLOCK) LEFT JOIN dbo.Stores st WITH(HOLDLOCK) ON st.Id=s.StoreId
WHERE s.ProductOrderId=@id AND s.Deleted=0 ORDER BY s.Id;
'@ $idParams)
  if($stores.Count -ne 1){throw 'Order-store allocation changed; no changes committed.'}
  AssertRecord $stores[0] $repair.store 'order-store'
  $items=@(Rows @'
SELECT i.Id,i.ProductOrderStoreId,i.ProductItemId,i.Count,i.Price,i.BasePrice,i.DiscountPrice,i.PastilDiscountUnit,i.Deleted,i.Edited
FROM dbo.ProductOrderItems i WITH(UPDLOCK,HOLDLOCK) JOIN dbo.ProductOrderStores s WITH(HOLDLOCK) ON s.Id=i.ProductOrderStoreId
WHERE s.ProductOrderId=@id AND s.Deleted=0 AND i.Deleted=0 AND i.Count>0 ORDER BY i.Id;
'@ $idParams)
  if($items.Count -ne @($repair.items).Count){throw 'Order items changed; no changes committed.'}
  foreach($oldItem in $repair.items){$item=@($items|Where-Object Id -eq $oldItem.Id);if($item.Count -ne 1){throw 'An original order item is missing.'};AssertRecord $item[0] $oldItem 'item'}
  $after=$repair.after
  if([Math]::Abs([decimal]::Parse([string]$after.StoreShare,$culture)+[decimal]::Parse([string]$after.SiteShare,$culture)-[decimal]$current[0].PaymentPrice) -gt [decimal]0.01){throw 'Proposed shares do not conserve actual customer payment.'}
  $verified.Add([pscustomobject]@{repair=$repair;order=$current[0];store=$stores[0];items=$items})
 }
 $auditPath=Join-Path (Split-Path -Parent $backendRoot) ('backups/historical-order-accounting-repair/'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
 [void](New-Item -ItemType Directory -Path $auditPath -Force)
 [pscustomobject]@{capturedAtUtc=[DateTime]::UtcNow;planPath=$resolvedPlan;planSha256=(Get-FileHash -LiteralPath $resolvedPlan -Algorithm SHA256).Hash;protectedState=$stateBefore;beforeImages=$verified;skippedSettled=$skipped}|ConvertTo-Json -Depth 20|Set-Content -LiteralPath (Join-Path $auditPath 'before.json') -Encoding utf8
 if(-not $Apply){$transaction.Rollback();$transaction.Dispose();$transaction=$null;[pscustomobject]@{status='ReadOnlyValidated';validatedOrders=$verified.Count;skippedSettled=$skipped.Count;auditDirectory=$auditPath}|ConvertTo-Json -Compress;return}
 foreach($entry in $verified){
  $r=$entry.repair;$p=@{'@id'=(StringParameter $r.id)}
  foreach($field in @('StoreShare','SiteShare','PastilFundedAmount','SiteFundedDiscount','ProviderFundedDiscount')){$p['@'+$field]=NumberParameter $r.after.$field}
  $p['@RebateSiteFundedPercent']=DecimalParameter $r.after.RebateSiteFundedPercent 5
  $changed=[int](Scalar @'
UPDATE dbo.ProductOrders SET StoreShare=@StoreShare,SiteShare=@SiteShare,PastilFundedAmount=@PastilFundedAmount,
 SiteFundedDiscount=@SiteFundedDiscount,ProviderFundedDiscount=@ProviderFundedDiscount,RebateSiteFundedPercent=@RebateSiteFundedPercent
WHERE Id=@id AND Permitted=0 AND IsPaid=1 AND Deleted=0 AND ProductOrderStateId<>21
 AND NOT EXISTS(SELECT 1 FROM dbo.SettlementStores l WHERE l.ProductOrderId=dbo.ProductOrders.Id);
SELECT @@ROWCOUNT;
'@ $p)
  if($changed -ne 1){throw 'Order settlement/state changed; rolling back.'}
  $rateParams=@{'@id'=(StringParameter $r.id);'@rowId'=@{type=[Data.SqlDbType]::BigInt;value=[long]$r.storeId};'@storeId'=@{type=[Data.SqlDbType]::BigInt;value=[long]$r.store.StoreId};'@rate'=(DecimalParameter $r.rate 18)}
  $changed=[int](Scalar 'UPDATE dbo.ProductOrderStores SET CommissionPercent=@rate WHERE Id=@rowId AND ProductOrderId=@id AND StoreId=@storeId AND Deleted=0; SELECT @@ROWCOUNT;' $rateParams)
  if($changed -ne 1){throw 'Captured commission target changed; rolling back.'}
  $now=@(Rows 'SELECT StoreShare,SiteShare,PastilFundedAmount,SiteFundedDiscount,ProviderFundedDiscount,RebateSiteFundedPercent FROM dbo.ProductOrders WHERE Id=@id;' @{'@id'=(StringParameter $r.id)})
  AssertRecord $now[0] $r.after 'written-financials'
 }
 $stateAfter=ProtectedState
 if(($stateBefore|ConvertTo-Json -Compress) -cne ($stateAfter|ConvertTo-Json -Compress)){throw 'Protected settlement state changed; rolling back.'}
 $transaction.Commit();$transaction.Dispose();$transaction=$null
 $connection.Close();$connection.Open()
 foreach($entry in $verified){
  $r=$entry.repair
  $now=@(Rows 'SELECT StoreShare,SiteShare,PastilFundedAmount,SiteFundedDiscount,ProviderFundedDiscount,RebateSiteFundedPercent FROM dbo.ProductOrders WHERE Id=@id;' @{'@id'=(StringParameter $r.id)})
  AssertRecord $now[0] $r.after 'postcommit-financials'
  $savedRate=Scalar 'SELECT CommissionPercent FROM dbo.ProductOrderStores WHERE Id=@rowId AND ProductOrderId=@id;' @{'@id'=(StringParameter $r.id);'@rowId'=@{type=[Data.SqlDbType]::BigInt;value=[long]$r.storeId}}
  if(-not (Equal $savedRate $r.rate)){throw 'Postcommit rate snapshot differs from the approved financial evidence.'}
 }
 $receipt=[pscustomobject]@{status='AppliedAndReconnectedVerified';ordersUpdated=$verified.Count;monetaryCorrections=@($verified|Where-Object {$_.repair.moneyChanged}).Count;skippedNewlySettled=$skipped.Count;protectedSettledOrders=@($plan.protected).Count;originalSettlementLinks=@($plan.originalSettlementLinks).Count;settlementStateUnchanged=$true;customerPaymentUnchanged=$true;protectedState=$stateAfter;appliedAtUtc=[DateTime]::UtcNow;auditDirectory=$auditPath}
 $receipt|ConvertTo-Json -Depth 8|Set-Content -LiteralPath (Join-Path $auditPath 'receipt.json') -Encoding utf8
 $receipt|ConvertTo-Json -Depth 8 -Compress
}catch{
 if($transaction){try{$transaction.Rollback()}catch{}}
 $e=$_.Exception;while($e.InnerException -and -not($e -is [Data.SqlClient.SqlException])){$e=$e.InnerException}
 if($e -is [Data.SqlClient.SqlException]){throw ('Historical-order repair SQL error '+$e.Number+' at line '+$e.LineNumber+'; credentials suppressed.')};throw
}finally{if($transaction){$transaction.Dispose()};$connection.Dispose()}
