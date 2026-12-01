[CmdletBinding()]
param([long]$PrimaryAdminId=1,[long]$BackupAdminId=2)
$ErrorActionPreference='Stop'
$backendRoot=Split-Path -Parent $PSScriptRoot
$connectionValue=[Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if(-not $connectionValue){foreach($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')){if($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$'){$connectionValue=$matches[1].Trim().Trim('"').Trim("'");break}}}
if(-not $connectionValue){throw 'Database connection is not configured.'}
$builder=[Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout']=15
$connection=[Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
try {
 $connection.Open()
 $cmd=$connection.CreateCommand()
 $cmd.CommandTimeout=90
 try {
  foreach($filename in @('ReservationAutomationTemplateDependencies.sql','ReservationAutomationPermissions.sql')){
   $cmd.CommandText=Get-Content -LiteralPath (Join-Path $PSScriptRoot $filename) -Raw -Encoding UTF8
   [void]$cmd.ExecuteNonQuery()
  }
  $cmd.CommandText=@'
SET XACT_ABORT ON;
BEGIN TRY
 BEGIN TRANSACTION;
 IF @primary=@backup OR (SELECT COUNT(*) FROM Users WHERE Id IN (@primary,@backup) AND RoleId=2 AND Deleted=0 AND Locked=0 AND Mobile IS NOT NULL AND LEN(Mobile)>=10)<>2
  THROW 51000,'Configured administrators must be distinct active Admin users with mobiles',1;
 DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'reservation-automation:settings',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000;
 IF @r<0 THROW 51000,'Settings lock unavailable',1;
 UPDATE ReservationAutomationSettings SET PrimaryAdminId=@primary,BackupAdminId=@backup,ActivatedAt=CASE WHEN Enabled=0 THEN GETDATE() ELSE ActivatedAt END,Enabled=1;
 IF @@ROWCOUNT<>1 THROW 51000,'Exactly one settings row required',1;
 COMMIT;
END TRY
BEGIN CATCH
 IF @@TRANCOUNT>0 ROLLBACK;
 THROW;
END CATCH;
SELECT s.Enabled,s.PrimaryAdminId,s.BackupAdminId,s.ActivatedAt,
 (SELECT COUNT(*) FROM ReservationAutomationRules WHERE Enabled=1) RuleCount,
 (SELECT COUNT(*) FROM ReservationAutomationDeliveries) QueuedDeliveries
FROM ReservationAutomationSettings s FOR JSON PATH,WITHOUT_ARRAY_WRAPPER;
'@
  [void]$cmd.Parameters.AddWithValue('@primary',$PrimaryAdminId)
  [void]$cmd.Parameters.AddWithValue('@backup',$BackupAdminId)
  $receipt=[string]$cmd.ExecuteScalar()
  $directory=Join-Path (Split-Path -Parent $backendRoot) ('backups/reservation-automation/configure-'+[DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
  [void](New-Item -ItemType Directory -Path $directory -Force)
  [IO.File]::WriteAllText((Join-Path $directory 'configured.json'),$receipt)
  Write-Output $receipt
  Write-Output 'Configuration persisted. Worker starts after API publication. No notifications enqueued by this script.'
 } finally {$cmd.Dispose()}
} catch {
 throw ('Automation configuration failed ('+$_.Exception.GetType().Name+'); connection details suppressed.')
} finally {$connection.Dispose()}
