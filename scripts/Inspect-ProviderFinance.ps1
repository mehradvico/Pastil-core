param([switch]$Summary)
$ErrorActionPreference = 'Stop'
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) '.env')) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') { $connectionValue = $matches[1].Trim().Trim('"').Trim("'"); break }
    }
}
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    $command.CommandTimeout = 30
    $command.CommandText = @'
DECLARE @result nvarchar(max)=(SELECT r.Id,r.ClinicId,r.Status,r.IsReserved,r.IsCancel,r.Permitted,r.Price,r.FinalAmount,r.PaymentPrice,r.ProviderShare,r.SiteShare,r.CommissionPercent,r.FinalCommissionApplied,r.ReceivedAtVenue,r.DebtAmount,
 i.FinalAmount InvoiceFinalAmount,i.FinancialsConfirmedAt
FROM dbo.ClinicReserves r LEFT JOIN dbo.ReserveInvoices i ON i.Kind='clinic' AND i.ReserveId=r.Id
WHERE r.ClinicId IN (SELECT ClinicId FROM dbo.ClinicReserves WHERE Id=54)
ORDER BY r.Id DESC FOR JSON PATH);
SELECT @result;
'@
    if ($Summary) {
        $command.CommandText = @'
DECLARE @result nvarchar(max)=(SELECT Kind,COUNT(*) CompletedCount,
 SUM(CASE WHEN FinalCommissionApplied=0 THEN 1 ELSE 0 END) MissingFinalCommission,
 SUM(CASE WHEN FinalCommissionApplied=1 AND ABS(PaymentPrice-ProviderShare-SiteShare)>0.01 THEN 1 ELSE 0 END) InconsistentOnlineShares,
 SUM(CASE WHEN FinalAmount IS NULL THEN 1 ELSE 0 END) MissingFinalAmount
FROM (
 SELECT 'clinic' Kind,FinalCommissionApplied,PaymentPrice,ProviderShare,SiteShare,FinalAmount FROM dbo.ClinicReserves WHERE IsReserved=1 AND IsCancel=0 AND Status=2
 UNION ALL SELECT 'coach',FinalCommissionApplied,PaymentPrice,ProviderShare,SiteShare,FinalAmount FROM dbo.CoachReserves WHERE IsReserved=1 AND IsCancel=0 AND Status=2
 UNION ALL SELECT 'groomer',FinalCommissionApplied,PaymentPrice,ProviderShare,SiteShare,FinalAmount FROM dbo.GroomerReserves WHERE IsReserved=1 AND IsCancel=0 AND Status=2
) r GROUP BY Kind FOR JSON PATH);SELECT @result;
'@
    }
    [string]$command.ExecuteScalar()
} catch { throw 'Provider finance database inspection failed; credentials suppressed.' }
finally { $connection.Dispose() }
