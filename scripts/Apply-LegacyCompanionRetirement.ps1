[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [switch] $OldWritersStopped,
    [switch] $BackupVerified
)

$ErrorActionPreference = 'Stop'
if (-not $OldWritersStopped -or -not $BackupVerified) {
    throw 'Stop every old API/payment/background writer and verify a restorable backup. Both -OldWritersStopped and -BackupVerified are required.'
}
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if ([string]::IsNullOrWhiteSpace($connectionValue)) {
    throw 'Set PASTIL_API_CONNECTION in this process; connection secrets are never printed or accepted on the command line.'
}
$payload = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'database/RetireLegacyCompanion.sql'))
if (-not $PSCmdlet.ShouldProcess('Configured Pastil database', 'Archive all legacy data, transfer modern relationships, retire legacy schema, and record EF migration')) { return }

$connection = [Data.SqlClient.SqlConnection]::new($connectionValue)
$transaction = $null
$batchIndex = 0
try {
    $connection.Open()
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    $command = $connection.CreateCommand()
    $command.Transaction = $transaction
    $command.CommandTimeout = 600
    $command.CommandText = "EXEC sys.sp_set_session_context @key=N'Pastil.LegacyCompanionRetirementReady', @value=1;"
    [void] $command.ExecuteNonQuery()
    foreach ($batch in [regex]::Split($payload, '(?m)^\s*GO\s*$')) {
        if ([string]::IsNullOrWhiteSpace($batch)) { continue }
        $batchIndex++
        $command.CommandText = $batch
        [void] $command.ExecuteNonQuery()
    }
    $command.CommandText = @'
IF NOT EXISTS (SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261123140000_RetireLegacyCompanion')
    INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'20261123140000_RetireLegacyCompanion',N'9.0.0');
'@
    [void] $command.ExecuteNonQuery()
    $transaction.Commit()
    Write-Output 'Retirement committed. Keep LegacyCompanionArchive and the pre-release backup; execute the documented reconciliation queries before opening traffic.'
} catch {
    if ($transaction) {
        try { $transaction.Rollback() } catch { }
    }
    $sqlError = $_.Exception.InnerException
    if ($sqlError -is [Data.SqlClient.SqlException]) {
        throw "Retirement rolled back: batch $batchIndex, SQL line $($sqlError.LineNumber), error $($sqlError.Number): $($sqlError.Message)"
    }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
