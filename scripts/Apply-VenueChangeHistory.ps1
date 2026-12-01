[CmdletBinding()]
param([switch]$Apply)
$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$workspaceRoot = Split-Path -Parent $backendRoot
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') {
            $connectionValue = $matches[1].Trim().Trim('"').Trim("'"); break
        }
    }
}
if (-not $connectionValue) { throw 'Database connection is not configured.' }
$builder = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$builder['Connect Timeout'] = 15
$connection = [Data.SqlClient.SqlConnection]::new($builder.ConnectionString)
$transaction = $null
function Query([string]$sql) {
    $command = $connection.CreateCommand()
    $command.Transaction = $script:transaction
    $command.CommandTimeout = 60
    $command.CommandText = $sql
    try { $command.ExecuteScalar() } finally { $command.Dispose() }
}
function Snapshot {
    Query @'
SELECT DB_NAME() databaseName,GETUTCDATE() atUtc,
(SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'20261125120000_VenueChangeHistory') migrationCount,
(SELECT COUNT(*) FROM sys.tables WHERE object_id=OBJECT_ID(N'dbo.VenueChangeLogs')) tableCount,
(SELECT COUNT(*) FROM sys.columns WHERE object_id=OBJECT_ID(N'dbo.VenueChangeLogs')) columnCount,
(SELECT COUNT(*) FROM sys.indexes WHERE object_id=OBJECT_ID(N'dbo.VenueChangeLogs') AND name=N'IX_VenueChangeLogs_ScopeKind_ScopeId_OccurredAtUtc_Id' AND is_disabled=0) indexCount,
JSON_QUERY((SELECT c.name,TYPE_NAME(c.user_type_id) type,c.max_length,c.is_nullable,c.is_identity
 FROM sys.columns c WHERE c.object_id=OBJECT_ID(N'dbo.VenueChangeLogs') ORDER BY c.column_id FOR JSON PATH)) columns,
JSON_QUERY((SELECT MigrationId,ProductVersion FROM dbo.__EFMigrationsHistory
 WHERE MigrationId=N'20261125120000_VenueChangeHistory' FOR JSON PATH)) migration
FOR JSON PATH,WITHOUT_ARRAY_WRAPPER;
'@
}
try {
    $connection.Open()
    if (-not $Apply) { [string](Snapshot); return }
    $sqlPath = Join-Path $PSScriptRoot 'VenueChangeHistory.sql'
    $auditPath = Join-Path $workspaceRoot ('backups/venue-change-history/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
    [void](New-Item -ItemType Directory -Path $auditPath -Force)
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    [string](Snapshot) | Set-Content -LiteralPath (Join-Path $auditPath 'before.json') -Encoding utf8
    [void](Query (Get-Content -LiteralPath $sqlPath -Raw))
    [string](Snapshot) | Set-Content -LiteralPath (Join-Path $auditPath 'after.json') -Encoding utf8
    $transaction.Commit(); $transaction.Dispose(); $transaction = $null
    $connection.Close(); $connection.Open()
    $verified = [string](Snapshot)
    $verified | Set-Content -LiteralPath (Join-Path $auditPath 'verified.json') -Encoding utf8
    $state = $verified | ConvertFrom-Json
    if ($state.migrationCount -ne 1 -or $state.tableCount -ne 1 -or $state.columnCount -ne 11 -or $state.indexCount -ne 1) {
        throw 'Postcommit verification requires review; consult snapshots.'
    }
    $receipt = [pscustomobject]@{
        status='AppliedAndVerified'; migration='20261125120000_VenueChangeHistory'
        database=$state.databaseName; columns=$state.columnCount; table='dbo.VenueChangeLogs'
        atUtc=[DateTime]::UtcNow; auditDirectory=$auditPath
        sqlSha256=(Get-FileHash -LiteralPath $sqlPath -Algorithm SHA256).Hash
        migrationSha256=(Get-FileHash -LiteralPath (Join-Path $backendRoot 'Persistence/Migrations/20261125120000_VenueChangeHistory.cs') -Algorithm SHA256).Hash
    }
    $receipt | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $auditPath 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    $err = $_.Exception
    while ($err.InnerException -and -not ($err -is [Data.SqlClient.SqlException])) { $err = $err.InnerException }
    if ($err -is [Data.SqlClient.SqlException]) { throw ('Venue history migration SQL error ' + $err.Number + ' at line ' + $err.LineNumber + '; credentials suppressed. ' + $err.Message) }
    throw 'Venue history migration did not finish; consult saved snapshots. Credentials suppressed.'
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
