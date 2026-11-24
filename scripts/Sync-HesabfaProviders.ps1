<#
.SYNOPSIS
Preview or import the production provider roster into Hesabfa Contacts without building/deploying API.
.DESCRIPTION
Uses scripts/.env.deploy and the existing DPAPI-encrypted SSH credential. Reads provider names through
the configured SQL connection; the remote script verifies that its database matches the running API.
Hesabfa credentials are read on the server; no database password or API token is printed.
Default mode is read-only. -Apply creates missing tagged contacts, then reads them back for verification.
#>
[CmdletBinding()]
param([switch]$Apply, [switch]$Enrich)
$ErrorActionPreference = 'Stop'

$settings = @{}
foreach ($line in Get-Content -LiteralPath (Join-Path $PSScriptRoot '.env.deploy')) {
    if ($line -match '^\s*([A-Za-z_][A-Za-z0-9_]*)\s*=(.*)$') {
        $settings[$matches[1]] = $matches[2].Trim().Trim('"').Trim("'")
    }
}
$serverAddress = $settings['PASTIL_DEPLOY_HOST']
$serverLogin = $settings['PASTIL_DEPLOY_USER']
if (-not $serverLogin) { $serverLogin = 'root' }
if (-not $serverAddress) { throw 'Deployment server address is not configured.' }
$plink = (Get-Command plink.exe -ErrorAction SilentlyContinue).Source
if (-not $plink) { $plink = 'C:\Program Files\PuTTY\plink.exe' }
if (-not (Test-Path -LiteralPath $plink)) { throw 'PuTTY plink.exe is not available.' }
$securePassword = (Get-Content -LiteralPath (Join-Path $PSScriptRoot '.deploy-credential.xml') -Raw).Trim() | ConvertTo-SecureString
$pythonPath = Join-Path $PSScriptRoot 'hesabfa/sync_providers.py'
$passwordPath = Join-Path ([IO.Path]::GetTempPath()) ('pastil-hesabfa-provider-password-' + [Guid]::NewGuid().ToString('N') + '.tmp')
$commandPath = Join-Path ([IO.Path]::GetTempPath()) ('pastil-hesabfa-provider-command-' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    try { [IO.File]::WriteAllText($passwordPath, [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer), [Text.UTF8Encoding]::new($false)) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
    $source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'hesabfa/provider_details.py')) + [Environment]::NewLine + [IO.File]::ReadAllText($pythonPath)
    $encodedSource = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($source))
    $command = "python3 -c 'import base64;exec(base64.b64decode(""$encodedSource""))'"
    [IO.File]::WriteAllText($commandPath, $command, [Text.UTF8Encoding]::new($false))
    $backendRoot = Split-Path -Parent $PSScriptRoot
    $connectionValue = [Environment]::GetEnvironmentVariable('PASTIL_API_CONNECTION')
    if (-not $connectionValue) {
        foreach ($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')) {
            if ($line -match '^\s*PASTIL_API_CONNECTION\s*=(.*)$') { $connectionValue = $matches[1].Trim().Trim('"').Trim("'"); break }
        }
    }
    if (-not $connectionValue) { throw 'The configured production database connection is missing.' }
    $databaseSettings = [Data.SqlClient.SqlConnectionStringBuilder]::new($connectionValue)
    $databaseSettings['Connect Timeout'] = 15
    $databaseConnection = [Data.SqlClient.SqlConnection]::new($databaseSettings.ConnectionString)
    $rosterStage = 'connect'
    try {
        $databaseConnection.Open()
        $rosterStage = 'read-roster'
        $query = $databaseConnection.CreateCommand()
        $query.CommandTimeout = 60
        $query.CommandText = @'
SET NOCOUNT ON;
SELECT p.Id ProviderId,p.UserId,
LTRIM(RTRIM(CONCAT(u.FirstName,N' ',u.LastName))) Name,p.Active,p.Approved
FROM dbo.Providers p LEFT JOIN dbo.Users u ON u.Id=p.UserId
WHERE p.Deleted=0 ORDER BY p.Id;
'@
        if ($Enrich) { $query.CommandText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'hesabfa/provider_profiles.sql')) }
        $reader = $query.ExecuteReader()
        $roster = [Collections.Generic.List[object]]::new()
        try {
            while ($reader.Read()) {
                $record = [ordered]@{
                    ProviderId = [long]$reader['ProviderId']
                    UserId = [long]$reader['UserId']
                    Name = [string]$reader['Name']
                    Active = [bool]$reader['Active']
                    Approved = [bool]$reader['Approved']
                }
                if ($Enrich) {
                    foreach ($field in @('FirstName','LastName','Mobile','Email','NaturalCode','ApprovedFirstName','ApprovedLastName',
                        'ApprovedNationalCode','ApplicantType','CompanyName','CompanyNationalId','BusinessName','BusinessAddress',
                        'BusinessPhone','ApprovedCity','ApprovedState','ApprovedCountry','BusinessesJson')) {
                        $record[$field] = if ($reader[$field] -is [DBNull]) { '' } else { [string]$reader[$field] }
                    }
                }
                $roster.Add([pscustomobject]$record)
            }
        }
        finally { $reader.Dispose() }
    }
    catch {
        $sqlNumber = if ($_.Exception -is [Data.SqlClient.SqlException]) { $_.Exception.Number } else { 'n/a' }
        throw ('Provider roster read failed at ' + $rosterStage + ' (' + $_.Exception.GetType().Name + ', SQL=' + $sqlNumber + '); credentials suppressed.')
    }
    finally { $databaseConnection.Dispose() }
    $payload = @{
        apply = [bool]$Apply
        enrich = [bool]$Enrich
        providers = $roster.ToArray()
        sourceDataSource = $databaseSettings.DataSource
        sourceDatabase = $databaseSettings.InitialCatalog
        sourceReadAtUtc = [DateTime]::UtcNow.ToString('O')
    } | ConvertTo-Json -Compress -Depth 8
    $encodedPayload = [Convert]::ToBase64String([Text.Encoding]::UTF8.GetBytes($payload))
    $encodedPayload | & $plink -batch -ssh -l $serverLogin -pwfile $passwordPath -m $commandPath $serverAddress
    if ($LASTEXITCODE -ne 0) { throw ('Hesabfa provider synchronization did not complete (exit ' + $LASTEXITCODE + ').') }
}
finally {
    if (Test-Path -LiteralPath $passwordPath) {
        [IO.File]::WriteAllText($passwordPath, ('0' * 256))
        Remove-Item -LiteralPath $passwordPath -Force
    }
    if (Test-Path -LiteralPath $commandPath) { Remove-Item -LiteralPath $commandPath -Force }
}
