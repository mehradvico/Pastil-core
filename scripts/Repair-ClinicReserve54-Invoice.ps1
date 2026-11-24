param([switch]$Apply)
$ErrorActionPreference='Stop'
$backendRoot=Split-Path -Parent $PSScriptRoot
$workspaceRoot=Split-Path -Parent $backendRoot
$connectionValue=[Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if(-not $connectionValue){foreach($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')){if($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$'){$connectionValue=$matches[1].Trim().Trim('"').Trim("'");break}}}
if(-not $connectionValue){throw 'Database connection is not configured.'}
$builder=[System.Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout']=15
$connection=[System.Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$transaction=$null
function Scalar([string]$sql){$q=$connection.CreateCommand();$q.Transaction=$transaction;$q.CommandTimeout=60;$q.CommandText=$sql;try{$q.ExecuteScalar()}finally{$q.Dispose()}}
function Snapshot {
 Scalar @'
DECLARE @j nvarchar(max)=(SELECT
 JSON_QUERY((SELECT * FROM dbo.ClinicReserves WHERE Id=54 FOR JSON PATH,WITHOUT_ARRAY_WRAPPER)) reserve,
 JSON_QUERY((SELECT * FROM dbo.ClinicReserveItems WHERE ClinicReserveId=54 ORDER BY Id FOR JSON PATH)) items,
 JSON_QUERY((SELECT Id,Name,TransactionCode,Amount,IsIncrease,CreateDate,Painding,Deleted FROM dbo.Wallets WHERE UserId=20318 ORDER BY Id FOR JSON PATH)) wallet,
 (SELECT SUM(CASE WHEN IsIncrease=1 THEN Amount ELSE -Amount END) FROM dbo.Wallets WHERE UserId=20318 AND Deleted=0 AND Painding=0) cashBalance,
 JSON_QUERY((SELECT Id,Kind,ReserveId,FileName,DATALENGTH(Content) fileSize,InvoiceCurrency,Subtotal,TaxAmount,TaxPercent,DiscountAmount,FinalAmount,LineItemsJson,FinancialsConfirmedAt FROM dbo.ReserveInvoices WHERE Kind='clinic' AND ReserveId=54 FOR JSON PATH)) invoice
FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);SELECT @j;
'@
}
try{
 $connection.Open()
 if(-not $Apply){[string](Snapshot);return}
 $financial=Get-Content -LiteralPath (Join-Path $workspaceRoot 'tmp/clinic54-invoice-financials.json') -Raw|ConvertFrom-Json
 $expectedAmounts=@{165=1056000;212=317900;667=495000;197=770000;669=1760000;670=731500;671=1100000}
 if($financial.invoiceCurrency -ne 'IRR' -or $financial.amountsCurrency -ne 'IRT' -or $financial.subtotal -ne 5664000 -or
    $financial.taxAmount -ne 566400 -or $financial.taxPercent -ne 10 -or $financial.discountAmount -ne 0 -or
    $financial.finalAmount -ne 6230400 -or @($financial.items).Count -ne 7){throw 'Invoice financial draft changed; no repair applied.'}
 $seenPackageIds=[System.Collections.Generic.HashSet[long]]::new()
 foreach($item in $financial.items){
  $packageId=[int]$item.matchedPackageId
  if(-not $expectedAmounts.ContainsKey($packageId) -or -not $seenPackageIds.Add($packageId) -or
   $item.totalAmount -ne $expectedAmounts[$packageId] -or $item.quantity -ne 1 -or $item.taxPercent -ne 10 -or
   $item.unitPrice -ne $item.netAmount -or $item.discountAmount -ne 0 -or
   $item.netAmount+$item.taxAmount -ne $item.totalAmount -or $item.taxAmount -ne $item.netAmount/10){throw 'Invoice row draft changed; no repair applied.'}
 }
 $auditPath=Join-Path $workspaceRoot ('backups/clinic54-invoice-repair/'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
 [void](New-Item -ItemType Directory -Path $auditPath -Force)
 $transaction=$connection.BeginTransaction([Data.IsolationLevel]::Serializable)
 [string](Snapshot)|Set-Content -LiteralPath (Join-Path $auditPath 'before.json') -Encoding utf8
 $now=[DateTime]::Now;$utc=[DateTime]::UtcNow
 $sequence=[long](Scalar 'SELECT NEXT VALUE FOR dbo.BusinessCodeSequence')
 $calendar=[Globalization.PersianCalendar]::new();$year=$calendar.GetYear($now);$month=$calendar.GetMonth($now);$day=$calendar.GetDayOfMonth($now)
 $minuteKey=[long]$year*100000000+[long]$month*1000000+[long]$day*10000+$now.Hour*100+$now.Minute
 $exponent=(($sequence-1)%9000+($minuteKey*3571+1877)%9000)%9000
 $suffix=[int][Numerics.BigInteger]::ModPow(7,$exponent,9001)+999
 $walletCode='WLT-{0:D4}{1:D2}{2:D2}-{3}-{4}' -f $year,$month,$day,$now.ToString('HHmm'),$suffix
 $invoicePath='C:/Users/LAPTOP~1/AppData/Local/Temp/codex-clipboard-96985942-1b3f-4f7e-a0b9-e328a7309b02.png'
 $imageBytes=[IO.File]::ReadAllBytes($invoicePath)
 $lines=ConvertTo-Json -InputObject @($financial.items) -Depth 10 -Compress
 $command=$connection.CreateCommand();$command.Transaction=$transaction;$command.CommandTimeout=60
 $command.CommandText=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Repair-ClinicReserve54-Invoice.sql') -Raw
 [void]$command.Parameters.AddWithValue('@now',$now);[void]$command.Parameters.AddWithValue('@utc',$utc)
 [void]$command.Parameters.AddWithValue('@walletCode',$walletCode);[void]$command.Parameters.AddWithValue('@lines',$lines)
 [void]$command.Parameters.Add('@image',[Data.SqlDbType]::VarBinary,-1);$command.Parameters['@image'].Value=$imageBytes
 [void]$command.ExecuteNonQuery();$command.Dispose()
 $after=[string](Snapshot)
 $after|Set-Content -LiteralPath (Join-Path $auditPath 'after.json') -Encoding utf8
 $transaction.Commit();$transaction.Dispose();$transaction=$null
 # Independent connection read after commit, preserving evidence of the live result.
 $connection.Close();$connection.Open();$verified=[string](Snapshot);$verified|Set-Content -LiteralPath (Join-Path $auditPath 'verified.json') -Encoding utf8
 $state=$verified|ConvertFrom-Json
 if($state.cashBalance -ne 0 -or $state.reserve.PaymentPrice -ne 500000 -or $state.reserve.FinalAmount -ne 6230400 -or $null -ne $state.reserve.DoneDate -or $state.reserve.FinalCommissionApplied){throw 'Postcommit verification requires manual review; consult receipt files.'}
 $receipt=[pscustomobject]@{status='AppliedAndVerified';reserveCode='CLN-14050827-0020-4420';depositRestored=500000;cashBalance=0;subtotal=5664000;tax=566400;taxPercent=10;finalAmount=6230400;activePackages=7;completed=$false;walletTransactionCode=$walletCode;invoiceSha256=(Get-FileHash -LiteralPath $invoicePath -Algorithm SHA256).Hash;scriptSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'Repair-ClinicReserve54-Invoice.sql') -Algorithm SHA256).Hash;atUtc=[DateTime]::UtcNow;auditDirectory=$auditPath;actor='System maintenance under explicit user authorization; actor id 0'}
 $receipt|ConvertTo-Json -Depth 4|Set-Content -LiteralPath (Join-Path $auditPath 'receipt.json') -Encoding utf8
 $receipt|ConvertTo-Json -Depth 4 -Compress
}catch{
 if($transaction){try{$transaction.Rollback()}catch{}}
 $sqlError=$_.Exception;while($sqlError.InnerException -and -not($sqlError -is [Data.SqlClient.SqlException])){$sqlError=$sqlError.InnerException}
 if($sqlError -is [Data.SqlClient.SqlException]){throw ('Clinic54 repair SQL error '+$sqlError.Number+' at line '+$sqlError.LineNumber+'; credentials suppressed. '+$sqlError.Message)}
 throw
}finally{if($transaction){$transaction.Dispose()};$connection.Dispose()}
