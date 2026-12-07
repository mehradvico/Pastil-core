[CmdletBinding()]
param(
    [switch]$Apply,
    [string]$ExpectedDatabase = 'pastil_db'
)

$ErrorActionPreference = 'Stop'
$backendRoot = Split-Path -Parent $PSScriptRoot
$settingsPath = Join-Path $backendRoot '.env'

function Get-PastilConnectionBuilder([string]$Name) {
    $value = [Environment]::GetEnvironmentVariable($Name)
    if (-not $value -and (Test-Path -LiteralPath $settingsPath)) {
        foreach ($line in Get-Content -LiteralPath $settingsPath) {
            if ($line -match ('^\s*(?:export\s+)?' + $Name + '\s*=(.*)$')) {
                $value = $Matches[1].Trim().Trim('"').Trim("'")
                break
            }
        }
    }
    if (-not $value) { throw "Missing connection setting $Name." }
    try {
        $builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($value)
        $builder['Connect Timeout'] = 15
        return $builder
    } catch {
        throw "Invalid connection setting $Name."
    }
}

function Invoke-PastilQuery([System.Data.SqlClient.SqlConnection]$Connection, [string]$Sql) {
    $command = $Connection.CreateCommand()
    try {
        $command.CommandText = $Sql
        $command.CommandTimeout = 60
        $result = [System.Data.DataSet]::new()
        $adapter = [System.Data.SqlClient.SqlDataAdapter]::new($command)
        try { [void]$adapter.Fill($result) } finally { $adapter.Dispose() }
        foreach ($table in $result.Tables) {
            Write-Output -NoEnumerate $table
        }
    } finally {
        $command.Dispose()
    }
}

$api = Get-PastilConnectionBuilder 'PASTIL_API_CONNECTION'
$payment = Get-PastilConnectionBuilder 'PASTIL_PAYMENT_CONNECTION'
if ($api.InitialCatalog -ne $ExpectedDatabase -or $payment.InitialCatalog -ne $ExpectedDatabase) {
    throw "API and Payment must both select database '$ExpectedDatabase'."
}
if ($api.DataSource -ne $payment.DataSource) {
    throw 'API and Payment point at different SQL endpoints.'
}

$connection = [System.Data.SqlClient.SqlConnection]::new($api.ConnectionString)
$sqlPhase = 'Preflight'
try {
    $connection.Open()
    $identity = Invoke-PastilQuery $connection 'SELECT DB_NAME() AS DatabaseName, @@SERVERNAME AS InstanceName;'
    if ($identity.Rows[0].DatabaseName -ne $ExpectedDatabase) {
        throw "SQL Server did not select database '$ExpectedDatabase'."
    }

    if ($Apply) {
        $sqlPhase = 'Apply'
        $script = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'AutomaticVenueServiceDiscount.sql') -Raw
        (Invoke-PastilQuery $connection $script).Rows | Select-Object DatabaseName, MigrationId, Result
    }

    $sqlPhase = 'Verify'
    $result = Invoke-PastilQuery $connection @'
SELECT DB_NAME() AS DatabaseName, @@SERVERNAME AS InstanceName,
    DATABASEPROPERTYEX(DB_NAME(), N'Updateability') AS Updateability;

WITH ExpectedMigration(MigrationId) AS (
    SELECT MigrationId FROM (VALUES
        (N'20261114120000_RebateTarget'),
        (N'20261118120000_VenueRebateFunding'),
        (N'20261118160000_VenueRebateScope'),
        (N'20261205153000_AddVenuePetResanDraftToPayment'),
        (N'20261206120000_AutomaticVenueServiceDiscount')) AS m(MigrationId)
)
SELECT e.MigrationId, h.ProductVersion, CAST(IIF(h.MigrationId IS NULL, 0, 1) AS bit) AS Recorded
FROM ExpectedMigration AS e
LEFT JOIN dbo.__EFMigrationsHistory AS h ON h.MigrationId = e.MigrationId
ORDER BY e.MigrationId;

WITH ExpectedColumn(TableName, ColumnName) AS (
    SELECT TableName, ColumnName FROM (VALUES
        (N'Rebate', N'IsAutomatic'), (N'ClinicReserves', N'ServiceRebateQuoted'),
        (N'CoachReserves', N'ServiceRebateQuoted'), (N'GroomerReserves', N'ServiceRebateQuoted')) AS c(TableName, ColumnName)
)
SELECT e.TableName, e.ColumnName, TYPE_NAME(c.user_type_id) AS SqlType, c.is_nullable AS IsNullable, d.definition AS DefaultValue
FROM ExpectedColumn AS e
LEFT JOIN sys.columns AS c ON c.object_id = OBJECT_ID(N'dbo.' + e.TableName) AND c.name = e.ColumnName
LEFT JOIN sys.default_constraints AS d ON d.object_id = c.default_object_id
ORDER BY e.TableName;
'@
    foreach ($table in $result) {
        $table.Rows | Format-Table -AutoSize | Out-String | Write-Output
    }
    $migration = $result[1].Rows | Where-Object MigrationId -eq '20261206120000_AutomaticVenueServiceDiscount'
    if ($Apply -and (-not $migration.Recorded -or
        @($result[2].Rows | Where-Object {
            $_.SqlType -ne 'bit' -or $_.IsNullable -ne $false -or ([string]$_.DefaultValue -replace '[()\s]', '') -ne '0'
        }).Count -ne 0)) {
        throw 'The committed migration could not be verified.'
    }
} catch {
    $failure = $_.Exception
    while ($failure -and $failure -isnot [System.Data.SqlClient.SqlException]) {
        $failure = $failure.InnerException
    }
    if ($failure) {
        if ($failure.Number -ge 51000 -and $failure.Number -le 51005) {
            throw "$sqlPhase failed with SQL error $($failure.Number): $($failure.Message)"
        }
        throw "$sqlPhase failed with SQL error $($failure.Number) (class $($failure.Class))."
    }
    throw
} finally {
    $connection.Dispose()
}
