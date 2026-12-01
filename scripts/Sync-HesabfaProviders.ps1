<#
.SYNOPSIS
Preview or import the production provider roster into Hesabfa Contacts without building/deploying API.
.DESCRIPTION
Uses scripts/.env.deploy and the existing DPAPI-encrypted SSH credential. Reads provider names through
the configured SQL connection; the remote script verifies that its database matches the running API.
Hesabfa credentials are read on the server; no database password or API token is printed.
Default mode is read-only. -Apply creates missing tagged contacts, then reads them back for verification.
-Enrich includes owner contact details and approved/agreeing business data; with -Apply it fills only blank fields.
#>
[CmdletBinding()]
param([switch]$Apply, [switch]$Enrich, [switch]$IncludeSettlement, [switch]$Catalog)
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
$pythonPath = Join-Path $PSScriptRoot $(if($Catalog){'hesabfa/sync_catalog.py'}else{'hesabfa/sync_providers.py'})
$passwordPath = Join-Path ([IO.Path]::GetTempPath()) ('pastil-hesabfa-provider-password-' + [Guid]::NewGuid().ToString('N') + '.tmp')
$commandPath = Join-Path ([IO.Path]::GetTempPath()) ('pastil-hesabfa-provider-command-' + [Guid]::NewGuid().ToString('N') + '.tmp')
try {
    $pointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    try { [IO.File]::WriteAllText($passwordPath, [Runtime.InteropServices.Marshal]::PtrToStringBSTR($pointer), [Text.UTF8Encoding]::new($false)) }
    finally { [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($pointer) }
    if ($IncludeSettlement -and -not $Enrich) { throw '-IncludeSettlement requires -Enrich.' }
    if($Catalog -and ($Enrich -or $IncludeSettlement)){throw '-Catalog cannot be combined with contact enrichment.'}
    $source = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'hesabfa/bootstrap_common.py')) + [Environment]::NewLine + [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'hesabfa/provider_details.py')) + [Environment]::NewLine + [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'hesabfa/provider_secure_fields.py')) + [Environment]::NewLine + [IO.File]::ReadAllText($pythonPath)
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
        if ($Catalog) { $query.CommandText = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'hesabfa/sellable_catalog.sql')) }
        $reader = $query.ExecuteReader()
        $roster = [Collections.Generic.List[object]]::new()
        try {
            while ($reader.Read()) {
                if($Catalog){
                    $roster.Add([pscustomobject]@{RowKey=[string]$reader['RowKey'];ProviderId=[long]$reader['ProviderId'];
                        VenueKind=[string]$reader['VenueKind'];VenueId=[long]$reader['VenueId'];VenueName=[string]$reader['VenueName'];
                        Name=[string]$reader['Name'];ItemType=[int]$reader['ItemType'];Unit=[string]$reader['Unit'];
                        Price=([decimal]$reader['Price']).ToString([Globalization.CultureInfo]::InvariantCulture)})
                    continue
                }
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
                        'BusinessPhone','ApprovedCity','ApprovedState','ApprovedCountry','BusinessesJson','ApprovedCardNumber','ApprovedIban','CardsJson')) {
                        $record[$field] = if ($reader[$field] -is [DBNull]) { '' } else { [string]$reader[$field] }
                    }
                }
                $roster.Add([pscustomobject]$record)
            }
        }
        finally { $reader.Dispose() }
    }
    catch {
        $sourceError=$_.Exception
        while($sourceError.InnerException){$sourceError=$sourceError.InnerException}
        $sqlNumber = if ($sourceError -is [Data.SqlClient.SqlException]) { $sourceError.Number } else { 'n/a' }
        throw ('Provider roster read failed at ' + $rosterStage + ' (' + $sourceError.GetType().Name + ', SQL=' + $sqlNumber + '); credentials suppressed.')
    }
    finally { $databaseConnection.Dispose() }
    # Coordinate with the API's Hangfire account lock while the remote write runs.
    $accountKey=$null
    foreach($line in Get-Content -LiteralPath (Join-Path $backendRoot '.env')){
        if($line -match '^Hesabfa__ApiKey=(.*)$'){$accountKey=$matches[1].Trim().Trim('"').Trim("'");break}
    }
    if(-not $accountKey){throw 'A local account identity is required to coordinate the production lock.'}
    $hasher=[Security.Cryptography.SHA256]::Create()
    try{$accountId=([BitConverter]::ToString($hasher.ComputeHash([Text.Encoding]::UTF8.GetBytes($accountKey))).Replace('-','')).Substring(0,16)}finally{$hasher.Dispose()}
    if($Apply){
        $lockConnection=[Data.SqlClient.SqlConnection]::new($databaseSettings.ConnectionString)
        $lockConnection.Open()
        $lockCommand=$lockConnection.CreateCommand()
        $lockCommand.CommandText="DECLARE @r int; EXEC @r=sys.sp_getapplock @Resource=@resource,@LockMode=N'Exclusive',@LockOwner=N'Session',@LockTimeout=10000; SELECT @r;"
        [void]$lockCommand.Parameters.AddWithValue('@resource',('HangFire:hesabfa-lock:'+$accountId))
        if([int]$lockCommand.ExecuteScalar() -lt 0){throw 'Another API/catalog synchronization holds the production lock.'}
    }
    $payload = @{
        apply = [bool]$Apply
        enrich = [bool]$Enrich
        includeSettlement = [bool]$IncludeSettlement
        accountId = $accountId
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
    if($lockConnection){$lockConnection.Dispose()}
    if (Test-Path -LiteralPath $passwordPath) {
        [IO.File]::WriteAllText($passwordPath, ('0' * 256))
        Remove-Item -LiteralPath $passwordPath -Force
    }
    if (Test-Path -LiteralPath $commandPath) { Remove-Item -LiteralPath $commandPath -Force }
}
