[CmdletBinding()]
param(
    [switch]$Stage,
    [switch]$Apply
)

$ErrorActionPreference = 'Stop'
if ($Stage -and $Apply) { throw 'Choose Stage or Apply, not both.' }
$backendRoot = Split-Path -Parent $PSScriptRoot
$workspaceRoot = Split-Path -Parent $backendRoot
$migrationId = '20261128120000_ContentCacheUpdateDates'
$migrationPath = Join-Path $backendRoot ('Persistence/Migrations/' + $migrationId + '.cs')
$migrationSource = Get-Content -LiteralPath $migrationPath -Raw -Encoding UTF8
$upSource = ($migrationSource -split 'protected override void Down', 2)[0]
$columnMatches = [regex]::Matches($upSource, 'migrationBuilder\.(?:AddColumn|AlterColumn)<DateTime>\(name: "UpdateDate", table: "(?<table>[A-Za-z0-9_]+)", type: "datetime2", nullable: (?<nullable>true|false),')
$triggerMatches = [regex]::Matches($upSource, 'migrationBuilder\.Sql\(@"(?<sql>(?:[^"]|"")*)"\);')
if ($columnMatches.Count -ne 79 -or $triggerMatches.Count -ne 79) {
    throw 'Migration source does not match the reviewed 79-table deployment contract.'
}
$catalogTables = @($columnMatches | ForEach-Object {
    [pscustomobject]@{ table = $_.Groups['table'].Value; nullable = ($_.Groups['nullable'].Value -eq 'true') }
})
$tableValues = ($catalogTables | ForEach-Object { "(N'$($_.table)')" }) -join ','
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
$connectionBuilder = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$connectionBuilder['Connect Timeout'] = 15
$connection = [Data.SqlClient.SqlConnection]::new($connectionBuilder.ConnectionString)
$transaction = $null
$auditDirectory = $null

function Invoke-CacheDateSql([string]$Sql, [switch]$Scalar) {
    $command = $connection.CreateCommand()
    $command.Transaction = $script:transaction
    $command.CommandTimeout = 180
    $command.CommandText = $Sql
    try {
        if ($Scalar) { return $command.ExecuteScalar() }
        [void]$command.ExecuteNonQuery()
    } finally { $command.Dispose() }
}

function Get-CacheDateSnapshot {
    $sql = @"
SELECT DB_NAME() AS databaseName, SYSUTCDATETIME() AS atUtc,
 (SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId=N'$migrationId') AS migrationCount,
 JSON_QUERY((SELECT expected.name AS tableName,
   CONVERT(bit,CASE WHEN target.object_id IS NULL THEN 0 ELSE 1 END) AS tableExists,
   columnInfo.name AS columnName, TYPE_NAME(columnInfo.user_type_id) AS columnType,
   columnInfo.scale, columnInfo.is_nullable AS nullable,
   defaults.definition AS defaultDefinition,
   triggerInfo.name AS triggerName, triggerInfo.is_disabled AS triggerDisabled
  FROM (VALUES $tableValues) expected(name)
  LEFT JOIN sys.tables target ON target.name=expected.name AND target.schema_id=SCHEMA_ID(N'dbo')
  LEFT JOIN sys.columns columnInfo ON columnInfo.object_id=target.object_id AND columnInfo.name=N'UpdateDate'
  LEFT JOIN sys.default_constraints defaults ON defaults.object_id=columnInfo.default_object_id
  LEFT JOIN sys.triggers triggerInfo ON triggerInfo.parent_id=target.object_id AND triggerInfo.name=N'TR_'+expected.name+N'_CacheUpdateDate'
  ORDER BY expected.name FOR JSON PATH, INCLUDE_NULL_VALUES)) AS tables
FOR JSON PATH, WITHOUT_ARRAY_WRAPPER;
"@
    # FOR JSON streams large results over several rows unless embedded as a scalar.
    $scalarJsonSql = 'SELECT CAST((' + $sql.Trim().TrimEnd(';') + ') AS nvarchar(max));'
    return [string](Invoke-CacheDateSql $scalarJsonSql -Scalar)
}

function Save-CacheDateSnapshot([string]$Name, [string]$Snapshot) {
    [IO.File]::WriteAllText((Join-Path $script:auditDirectory $Name), $Snapshot)
}

function Assert-CacheDateSchema($Snapshot, [switch]$RequireTriggers) {
    if ($Snapshot.tables.Count -ne 79) { throw 'Unexpected catalog table count.' }
    foreach ($entry in $Snapshot.tables) {
        $expected = $catalogTables | Where-Object table -EQ $entry.tableName
        if (-not $entry.tableExists -or $entry.columnName -ne 'UpdateDate' -or
            $entry.columnType -ne 'datetime2' -or $entry.scale -ne 7 -or
            [bool]$entry.nullable -ne $expected.nullable -or
            $entry.defaultDefinition -notmatch 'sysdatetime\(\)') {
            throw ('Catalog schema requires review for table ' + $entry.tableName + '.')
        }
        if ($RequireTriggers -and (-not $entry.triggerName -or $entry.triggerDisabled)) {
            throw ('Catalog trigger requires review for table ' + $entry.tableName + '.')
        }
    }
}

try {
    $connection.Open()
    $beforeJson = Get-CacheDateSnapshot
    $before = $beforeJson | ConvertFrom-Json
    if (-not $Stage -and -not $Apply) {
        [pscustomobject]@{
            status = 'Inspected'; database = $before.databaseName; expectedTables = 79
            existingTables = @($before.tables | Where-Object tableExists).Count
            existingDateColumns = @($before.tables | Where-Object columnName).Count
            existingTriggers = @($before.tables | Where-Object triggerName).Count
            enabledTriggers = @($before.tables | Where-Object { $_.triggerName -and -not $_.triggerDisabled }).Count
            migrationCount = $before.migrationCount
        } | ConvertTo-Json -Compress
        return
    }
    $auditDirectory = Join-Path $workspaceRoot ('backups/content-cache-update-dates/' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff'))
    [void](New-Item -ItemType Directory -Path $auditDirectory -Force)
    Save-CacheDateSnapshot 'before.json' $beforeJson
    $transaction = $connection.BeginTransaction([Data.IsolationLevel]::Serializable)
    Invoke-CacheDateSql @"
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 15000;
DECLARE @result int;
EXEC @result = sys.sp_getapplock @Resource=N'Pastil.ContentCacheUpdateDates', @LockMode=N'Exclusive', @LockOwner=N'Transaction', @LockTimeout=15000;
IF @result < 0 THROW 51000, 'Could not acquire catalog migration lock.', 1;
"@
    # Re-read under the deployment lock to detect concurrent migration attempts.
    $lockedBefore = (Get-CacheDateSnapshot) | ConvertFrom-Json
    if ($lockedBefore.migrationCount -gt 0) {
        Assert-CacheDateSchema $lockedBefore -RequireTriggers
    } else {
        foreach ($entry in $catalogTables) {
            $tableName = $entry.table
            $nullableSql = if ($entry.nullable) { 'NULL' } else { 'NOT NULL' }
            # Keep old writers compatible: Stage installs only additive schema/defaults.
            # No triggers are created or enabled and EF history is not marked complete yet.
            Invoke-CacheDateSql @"
IF OBJECT_ID(N'dbo.[$tableName]',N'U') IS NULL
    THROW 51000, 'Expected catalog table is missing: $tableName.', 1;
IF COL_LENGTH(N'dbo.[$tableName]',N'UpdateDate') IS NULL
    EXEC(N'ALTER TABLE [dbo].[$tableName] ADD [UpdateDate] datetime2(7) $nullableSql CONSTRAINT [DF_${tableName}_CacheUpdateDate] DEFAULT (SYSDATETIME());');
IF NOT EXISTS (SELECT 1 FROM sys.default_constraints d
    INNER JOIN sys.columns c ON c.object_id=d.parent_object_id AND c.column_id=d.parent_column_id
    WHERE d.parent_object_id=OBJECT_ID(N'dbo.[$tableName]') AND c.name=N'UpdateDate')
    EXEC(N'ALTER TABLE [dbo].[$tableName] ADD CONSTRAINT [DF_${tableName}_CacheUpdateDate] DEFAULT (SYSDATETIME()) FOR [UpdateDate];');
"@
        }
        if ($Apply) {
            foreach ($trigger in $triggerMatches) {
                Invoke-CacheDateSql ($trigger.Groups['sql'].Value.Replace('""', '"'))
            }
            Invoke-CacheDateSql @"
INSERT dbo.__EFMigrationsHistory (MigrationId,ProductVersion)
VALUES (N'$migrationId',N'9.0.0');
"@
        }
        $prepared = (Get-CacheDateSnapshot) | ConvertFrom-Json
        Assert-CacheDateSchema $prepared -RequireTriggers:$Apply
        if ($Stage -and @($prepared.tables | Where-Object { $_.triggerName -and -not $_.triggerDisabled }).Count -gt 0) {
            throw 'Enabled catalog triggers found during preparation; existing writer compatibility needs review.'
        }
    }
    Save-CacheDateSnapshot 'before-commit.json' (Get-CacheDateSnapshot)
    $transaction.Commit()
    $transaction.Dispose()
    $transaction = $null
    $connection.Close()
    $connection.Open()
    $verifiedJson = Get-CacheDateSnapshot
    Save-CacheDateSnapshot 'verified.json' $verifiedJson
    $verified = $verifiedJson | ConvertFrom-Json
    Assert-CacheDateSchema $verified -RequireTriggers:($Apply -or $verified.migrationCount -gt 0)
    $receipt = [pscustomobject]@{
        status = if ($verified.migrationCount -gt 0) { 'AppliedAndVerified' } else { 'SchemaPreparedForUpload' }
        migration = $migrationId; database = $verified.databaseName
        dateColumns = @($verified.tables | Where-Object columnName).Count
        enabledTriggers = @($verified.tables | Where-Object { $_.triggerName -and -not $_.triggerDisabled }).Count
        migrationRecorded = ($verified.migrationCount -eq 1)
        atUtc = [DateTime]::UtcNow.ToString('o'); auditDirectory = $auditDirectory
        migrationSha256 = (Get-FileHash -LiteralPath $migrationPath -Algorithm SHA256).Hash
    }
    Save-CacheDateSnapshot 'receipt.json' ($receipt | ConvertTo-Json)
    $receipt | ConvertTo-Json -Compress
} catch {
    if ($transaction) { try { $transaction.Rollback() } catch {} }
    $errorObject = $_.Exception
    while ($errorObject.InnerException -and -not ($errorObject -is [Data.SqlClient.SqlException])) {
        $errorObject = $errorObject.InnerException
    }
    if ($errorObject -is [Data.SqlClient.SqlException]) {
        throw ('Content cache migration SQL error ' + $errorObject.Number + ' at line ' + $errorObject.LineNumber + '; connection details suppressed. ' + $errorObject.Message)
    }
    throw ('Content cache deployment did not finish. Audit directory: ' + $auditDirectory + '. ' + $errorObject.Message)
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
