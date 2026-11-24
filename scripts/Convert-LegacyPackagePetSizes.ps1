[CmdletBinding()]
param([switch]$Apply)

$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$catalogTables = @('ClinicServicePackages', 'CoachServicePackages', 'CompanionAssistancePackages', 'GroomerServicePackages')
$legacyCodes = @{ Small = 'S'; Medium = 'M'; Large = 'L'; 'کوچک' = 'S'; 'متوسط' = 'M'; 'بزرگ' = 'L' }
$connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
if (-not $connectionValue) {
    foreach ($line in [IO.File]::ReadLines((Join-Path $backendRoot '.env'))) {
        if ($line -match '^\s*(?:export\s+)?PASTIL_API_CONNECTION\s*=(.*)$') {
            $connectionValue = $matches[1].Trim().Trim('"').Trim("'")
            break
        }
    }
}
if (-not $connectionValue) { throw 'The API database is not configured.' }
$options = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
$options['Connect Timeout'] = 15
$connection = [System.Data.SqlClient.SqlConnection]::new($options.ConnectionString)
$transaction = $null

function Invoke-SizeScalar([string]$Sql, [string]$RowsJson) {
    $command = $connection.CreateCommand()
    try {
        $command.Transaction = $transaction
        $command.CommandTimeout = 30
        $command.CommandText = $Sql
        if ($RowsJson) { $command.Parameters.Add('@rows', [Data.SqlDbType]::NVarChar, -1).Value = $RowsJson }
        return $command.ExecuteScalar()
    } finally { $command.Dispose() }
}

$changes = [Collections.Generic.List[object]]::new()
$receipts = [Collections.Generic.List[object]]::new()
$committed = $false
# Each command joins only the IDs from the captured plan. Table names come from the fixed list above.
$planRows = 'OPENJSON(@rows) WITH (id bigint, oldSize nvarchar(max), newSize nvarchar(20))'
$matchesNew = '((p.PetSize IS NULL AND r.newSize IS NULL) OR (p.PetSize COLLATE Latin1_General_100_BIN2 = r.newSize AND DATALENGTH(p.PetSize) = DATALENGTH(r.newSize)))'
try {
    $connection.Open()
    foreach ($table in $catalogTables) {
        $sql = "DECLARE @data nvarchar(max) = (SELECT Id AS id, PetSize AS oldSize FROM dbo.[$table] WHERE Deleted = 0 AND PetSize IS NOT NULL ORDER BY Id FOR JSON PATH); SELECT @data;"
        foreach ($row in ((Invoke-SizeScalar $sql) | ConvertFrom-Json)) {
            $tokens = @($row.oldSize -split '[,،]' | ForEach-Object { $_.Trim() })
            if (@($tokens | Where-Object { -not $legacyCodes.ContainsKey($_) }).Count) { continue }
            $picked = @($tokens | ForEach-Object { $legacyCodes[$_] })
            $codes = @('S', 'M', 'L') | Where-Object { $_ -in $picked }
            # All three English names meant unrestricted in the old app.
            $isOldAll = @($codes).Count -eq 3 -and @($tokens | Where-Object { $_ -notin @('Small','Medium','Large') }).Count -eq 0
            $newSize = if ($isOldAll) { $null } else { $codes -join ',' }
            $changes.Add([pscustomobject]@{ table = $table; id = [long]$row.id; oldSize = $row.oldSize; newSize = $newSize })
        }
    }
    if (-not $Apply -or -not $changes.Count) {
        [pscustomobject]@{ mode = 'Preview'; namedPackagesToConvert = $changes.Count; unrestrictedPackagesUpdated = 0 } | ConvertTo-Json -Compress
        return
    }
    $auditRoot = Join-Path (Split-Path -Parent $backendRoot) 'backups/package-pet-sizes'
    $auditDirectory = Join-Path $auditRoot ([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmssfff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0,8))
    [void](New-Item -Path $auditDirectory -ItemType Directory -Force)
    $beforePath = Join-Path $auditDirectory 'before.json'
    ConvertTo-Json -InputObject $changes.ToArray() -Depth 4 | Set-Content -LiteralPath $beforePath -Encoding utf8

    $transaction = $connection.BeginTransaction()
    foreach ($table in $catalogTables) {
        $rows = @($changes | Where-Object table -eq $table)
        if (-not $rows.Count) { continue }
        $data = ConvertTo-Json -InputObject $rows -Depth 3 -Compress
        $sql = @"
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 10000;
UPDATE p SET PetSize = r.newSize
FROM dbo.[$table] p INNER JOIN $planRows r ON p.Id = r.id
WHERE p.Deleted = 0 AND p.PetSize IS NOT NULL
  AND p.PetSize COLLATE Latin1_General_100_BIN2 = r.oldSize AND DATALENGTH(p.PetSize) = DATALENGTH(r.oldSize);
SELECT @@ROWCOUNT;
"@
        $changed = [int](Invoke-SizeScalar $sql $data)
        if ($changed -ne $rows.Count) { throw "A captured size changed in $table. The transaction was cancelled." }
        $receipts.Add([pscustomobject]@{ table = $table; converted = $changed })
    }
    $transaction.Commit()
    $committed = $true
    $transaction.Dispose()
    $transaction = $null

    # Re-read the committed values on a new connection, leaving future representative edits independent.
    $connection.Close()
    $connection.Open()
    foreach ($result in $receipts) {
        $table = $result.table
        $rows = @($changes | Where-Object table -eq $table)
        $data = ConvertTo-Json -InputObject $rows -Depth 3 -Compress
        $checked = [int](Invoke-SizeScalar "SELECT COUNT(*) FROM dbo.[$table] p JOIN $planRows r ON p.Id = r.id WHERE p.Deleted = 0 AND $matchesNew;" $data)
        if ($checked -ne $result.converted) { throw "Committed values in $table require review against before.json." }
    }
    $receipt = [pscustomobject]@{
        status = 'AppliedAndReadBack'; atUtc = [DateTime]::UtcNow.ToString('o')
        converted = $changes.Count; unrestrictedPackagesUpdated = 0; tables = $receipts.ToArray()
        beforeSha256 = (Get-FileHash -LiteralPath $beforePath -Algorithm SHA256).Hash
        auditDirectory = $auditDirectory
    }
    $receipt | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $auditDirectory 'receipt.json') -Encoding utf8
    $receipt | ConvertTo-Json -Depth 5 -Compress
} catch {
    if ($transaction -and -not $committed) { try { $transaction.Rollback() } catch {} }
    $cause = $_.Exception.GetBaseException()
    if ($cause -is [System.Data.SqlClient.SqlException]) { throw ('Package size operation failed with SQL error ' + $cause.Number + '. Committed=' + $committed) }
    throw
} finally {
    if ($transaction) { $transaction.Dispose() }
    $connection.Dispose()
}
