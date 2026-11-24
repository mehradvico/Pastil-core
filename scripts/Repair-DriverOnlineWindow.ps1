[CmdletBinding()]
param([switch]$Apply)

$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$workspaceRoot = Split-Path -Parent $backendRoot
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') {
            $connectionValue = $matches[1].Trim().Trim('"').Trim("'")
            break
        }
    }
}
if (-not $connectionValue) { throw 'PASTIL_API_CONNECTION is not configured.' }
$builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [System.Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$transaction = $null

function Invoke-Scalar([string]$Sql) {
    $command = $connection.CreateCommand()
    try {
        $command.Transaction = $script:transaction
        $command.CommandTimeout = 60
        $command.CommandText = $Sql
        return $command.ExecuteScalar()
    } finally { $command.Dispose() }
}
function Invoke-Sql([string]$Sql) {
    $command = $connection.CreateCommand()
    try {
        $command.Transaction = $script:transaction
        $command.CommandTimeout = 60
        $command.CommandText = $Sql
        [void]$command.ExecuteNonQuery()
    } finally { $command.Dispose() }
}
function Get-ExistingDriverHash([string]$Columns) {
    $command = $connection.CreateCommand()
    try {
        $command.Transaction = $script:transaction
        $command.CommandTimeout = 60
        $command.CommandText = "SELECT $Columns FROM dbo.Drivers ORDER BY Id FOR JSON PATH, INCLUDE_NULL_VALUES"
        $reader = $command.ExecuteReader()
        try {
            $json = [Text.StringBuilder]::new()
            while ($reader.Read()) { [void]$json.Append($reader.GetString(0)) }
            $sha = [Security.Cryptography.SHA256]::Create()
            try { return [Convert]::ToHexString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($json.ToString()))) }
            finally { $sha.Dispose() }
        } finally { $reader.Dispose() }
    } finally { $command.Dispose() }
}

try {
    $connection.Open()
    $columnPresent = [int](Invoke-Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Drivers') AND name=N'OnlineExpiresAtUtc'")
    $historyPresent = [int](Invoke-Scalar "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261118170000_DriverOnlineWindow'")
    [pscustomobject]@{ database=$builder.InitialCatalog; columnPresent=[bool]$columnPresent; migrationRecorded=[bool]$historyPresent; applying=[bool]$Apply } | ConvertTo-Json -Compress
    if (-not $Apply) { return }
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    Invoke-Sql "SET XACT_ABORT ON; SET LOCK_TIMEOUT 15000; DECLARE @r int; EXEC @r=sp_getapplock @Resource=N'PastilDriverOnlineWindowRepair',@LockMode=N'Exclusive',@LockOwner=N'Transaction',@LockTimeout=15000; IF @r<0 THROW 51000,'Repair lock unavailable',1;"
    $columns = [string](Invoke-Scalar "SELECT STRING_AGG(CAST(QUOTENAME(name) AS nvarchar(max)),N',') WITHIN GROUP(ORDER BY column_id) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Drivers') AND name<>N'OnlineExpiresAtUtc'")
    if (-not $columns) { throw 'Driver table metadata is unavailable; no change applied.' }
    $beforeCount = [long](Invoke-Scalar 'SELECT COUNT_BIG(*) FROM dbo.Drivers')
    $beforeHash = Get-ExistingDriverHash $columns
    $auditDirectory = Join-Path $workspaceRoot ('backups/api-500/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    [pscustomobject]@{ database=$builder.InitialCatalog; capturedAtUtc=[DateTime]::UtcNow; rows=$beforeCount; originalColumns=$columns; sha256=$beforeHash; columnPresentBefore=[bool]$columnPresent; migrationRecordedBefore=[bool]$historyPresent } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $auditDirectory 'before.json') -Encoding utf8
    Invoke-Sql @'
IF COL_LENGTH(N'dbo.Drivers',N'OnlineExpiresAtUtc') IS NULL
    ALTER TABLE dbo.Drivers ADD OnlineExpiresAtUtc datetime2 NULL;
IF NOT EXISTS(SELECT 1 FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261118170000_DriverOnlineWindow')
    INSERT dbo.__EFMigrationsHistory(MigrationId,ProductVersion) VALUES(N'20261118170000_DriverOnlineWindow',N'9.0.0');
'@
    $afterCount = [long](Invoke-Scalar 'SELECT COUNT_BIG(*) FROM dbo.Drivers')
    $afterHash = Get-ExistingDriverHash $columns
    $validColumn = [int](Invoke-Scalar "SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.Drivers') AND name=N'OnlineExpiresAtUtc' AND TYPE_NAME(user_type_id)=N'datetime2' AND is_nullable=1")
    if ($validColumn -ne 1 -or $beforeCount -ne $afterCount -or $beforeHash -ne $afterHash) {
        throw 'Repair verification failed; rolling back.'
    }
    $transaction.Commit()
    $transaction.Dispose(); $transaction = $null
    $receipt = [pscustomobject]@{ database=$builder.InitialCatalog; migration='20261118170000_DriverOnlineWindow'; appliedAtUtc=[DateTime]::UtcNow; rows=$afterCount; originalDriverDataUnchanged=$true; sha256=$afterHash; auditDirectory=$auditDirectory }
    $receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $auditDirectory 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    if ($_.Exception -is [System.Data.SqlClient.SqlException]) { throw ('Database repair failed with SQL error ' + $_.Exception.Number + '; credentials suppressed.') }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
