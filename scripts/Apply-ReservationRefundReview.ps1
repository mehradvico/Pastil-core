param([switch]$Apply)
$ErrorActionPreference='Stop'
$backendRoot=Split-Path -Parent $PSScriptRoot
$connectionValue=[Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if(-not $connectionValue){foreach($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')){if($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$'){$connectionValue=$matches[1].Trim().Trim('"').Trim("'");break}}}
if(-not $connectionValue){throw 'Database connection is not configured.'}
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue);$builder['Connect Timeout']=15
$connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString);$transaction=$null
$migration='20261121194902_ReservationRefundReviewInvoiceFinancials'
function Scalar([string]$sql){$q=$connection.CreateCommand();$q.Transaction=$transaction;$q.CommandTimeout=90;$q.CommandText=$sql;try{$q.ExecuteScalar()}finally{$q.Dispose()}}
function Execute([string]$sql){$q=$connection.CreateCommand();$q.Transaction=$transaction;$q.CommandTimeout=90;$q.CommandText=$sql;try{[void]$q.ExecuteNonQuery()}finally{$q.Dispose()}}
function Verify {
 $history=[int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migration'")
 $columns=[int](Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ReserveInvoices') AND name IN ('Subtotal','TaxAmount','TaxPercent','DiscountAmount','FinalAmount','InvoiceCurrency','LineItemsJson','FinancialsConfirmedAt','FinancialsConfirmedByUserId')")
 $requestColumns=[int](Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ReservationRefundRequests')")
 $indexes=[int](Scalar "SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID('dbo.ReservationRefundRequests') AND name IN ('IX_ReservationRefundRequests_SourceKey','IX_ReservationRefundRequests_Kind_ReserveId_CreatedAt','IX_ReservationRefundRequests_Status_NoticeNotifiedAt') AND is_disabled=0")
 $notice=[int](Scalar "SELECT COUNT(*) FROM dbo.NoticeTypes WHERE Label=N'ReservationRefund.Pending' AND Importance=3 AND IsActive=1")
 $mimeLength=[int](Scalar "SELECT max_length FROM sys.columns WHERE object_id=OBJECT_ID('dbo.ReserveInvoices') AND name='ContentType'")
 [pscustomobject]@{history=$history;invoiceColumns=$columns;requestColumns=$requestColumns;indexes=$indexes;criticalNotice=$notice;mimeLengthBytes=$mimeLength}
}
try{
 $connection.Open();$before=Verify;$before|ConvertTo-Json -Compress
 if(-not $Apply){return}
 if([int](Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261121123000_StaySchoolCompletion'") -ne 1){throw 'Required reservation baseline is missing.'}
 $transaction=$connection.BeginTransaction([Data.IsolationLevel]::Serializable)
 Execute "SET XACT_ABORT ON;SET LOCK_TIMEOUT 15000;DECLARE @r int;EXEC @r=sp_getapplock @Resource=N'PastilReservationRefundReviewMigration',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000;IF @r<0 THROW 51000,'Migration lock unavailable',1;"
 $locked=Verify
 $sqlPath=Join-Path $PSScriptRoot 'ReservationRefundReview.sql'
 $auditPath=Join-Path (Split-Path -Parent $backendRoot) ('backups/reservation-refund-review/'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
 [void](New-Item -ItemType Directory -Path $auditPath -Force);$locked|ConvertTo-Json|Set-Content -LiteralPath (Join-Path $auditPath 'before.json') -Encoding utf8
 if($locked.history -eq 0){
  if($locked.invoiceColumns -ne 0 -or $locked.requestColumns -ne 0){throw 'Partial schema found without migration; no changes applied.'}
  $sql=Get-Content -LiteralPath $sqlPath -Raw
  $sql=$sql -replace '(?m)^BEGIN TRANSACTION;\s*$','' -replace '(?m)^COMMIT;\s*$','' -replace '(?m)^GO\s*$',''
  Execute $sql
 }
 $verified=Verify
 if($verified.history -ne 1 -or $verified.invoiceColumns -ne 9 -or $verified.requestColumns -ne 15 -or $verified.indexes -ne 3 -or $verified.criticalNotice -ne 1 -or $verified.mimeLengthBytes -ne 240){throw 'Schema verification failed; rolling back.'}
 $transaction.Commit();$transaction.Dispose();$transaction=$null
 $connection.Close();$connection.Open();$reconnected=Verify
 if(($reconnected|ConvertTo-Json -Compress) -ne ($verified|ConvertTo-Json -Compress)){throw 'Postcommit schema verification changed; inspect audit.'}
 $receipt=[pscustomobject]@{status='AppliedAndVerified';migration=$migration;schema=$reconnected;scriptSha256=(Get-FileHash -LiteralPath $sqlPath -Algorithm SHA256).Hash;appliedAtUtc=[DateTime]::UtcNow;auditDirectory=$auditPath}
 $receipt|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $auditPath 'receipt.json') -Encoding utf8
 $receipt|ConvertTo-Json -Depth 5 -Compress
}catch{
 if($transaction){try{$transaction.Rollback()}catch{}}
 $e=$_.Exception;while($e.InnerException -and -not($e -is [Data.SqlClient.SqlException])){$e=$e.InnerException}
 if($e -is [Data.SqlClient.SqlException]){throw ('Refund review schema SQL error '+$e.Number+' at line '+$e.LineNumber+'; credentials suppressed.')};throw
}finally{if($transaction){$transaction.Dispose()};$connection.Dispose()}
