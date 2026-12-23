<#
.SYNOPSIS
    One-command deploy of the Pastil backend services (api / file / payment /
    monitor-agent).
    The default transfer path uses a full-image SCP upload because it is the
    proven, production-safe path. The private registry mode is opt-in while
    its host-specific SSH forwarding is being validated.

.DESCRIPTION
    For each requested service, automates the full manual pipeline:
        1. dotnet restore  <Service>/<Service>.csproj
        2. dotnet publish  -c Release -o publish-<service>
        3. docker build    -f <Service>/Dockerfile.runtime -t pastil-new-pastil-<service>:latest .
        4. docker save     -> pastil-<service>.tar in a unique temporary directory
        5. scp             pastil-<service>.tar -> <remote>/<service>/
        6. ssh             docker load + docker compose up -d --no-deps --force-recreate <service>

    Registry mode is retained as an opt-in experimental path. It can transfer
    only changed layers, but must not block an ordinary production release.

    Shared work (prerequisites, SSH credential, connectivity, secret scan)
    runs once, then each service is built and deployed in turn.

    The API image uses the runtime-only build. Run EF commands against the
    regular projects, which include migrations and the model snapshot.

    Connection settings live in scripts/.env.deploy (gitignored). The SSH
    password is prompted for each run unless -SaveCredential was used, in
    which case it is stored DPAPI-encrypted (per Windows user + machine) in
    scripts/.deploy-credential.xml, also gitignored.

.PARAMETER Service
    One or more of: api, file, payment, monitor-agent. Defaults to api.

.PARAMETER All
    Deploy all three services (api, file, payment).

.PARAMETER SkipSecretScan
    Skip the Test-NoTrackedSecrets.ps1 pre-flight check. Not recommended.

.PARAMETER SaveCredential
    Prompt for the SSH password and store it DPAPI-encrypted for future runs.

.PARAMETER ClearCredential
    Delete any stored credential and exit.

.PARAMETER TransferMode
    Scp (default) uses the reliable full-image tar upload. Registry is an
    opt-in changed-layer transfer mode that requires SSH forwarding to work.

.PARAMETER RefreshMonitorAgent
    Also build and deploy monitor-agent before API. This is only needed after
    changing MonitorAgent itself; ordinary API deploys leave the healthy
    sidecar running.

.PARAMETER SkipBuild
    Reuse the existing local Docker image instead of rebuilding. SCP exports
    that image again, or reuses a legacy tar when only the archive is available.

.EXAMPLE
    .\scripts\Deploy-Backend.ps1
    Deploys api only.

.EXAMPLE
    .\scripts\Deploy-Backend.ps1 -Service file

.EXAMPLE
    .\scripts\Deploy-Backend.ps1 -Service api,payment

.EXAMPLE
    .\scripts\Deploy-Backend.ps1 -Service api -RefreshMonitorAgent
    Deploys API and explicitly refreshes monitor-agent.

.EXAMPLE
    .\scripts\Deploy-Backend.ps1 -Service api -TransferMode Scp
    Uses the legacy full-image transfer only if the private registry needs
    emergency recovery.
#>

[CmdletBinding()]
param(
    # Not [ValidateSet]: when this script is launched via `powershell -File`,
    # every argument arrives as a raw string, so "-Service api,file" comes in
    # as the single value "api,file" rather than an array. Splitting and
    # validating by hand below makes both invocation styles work.
    [string[]]$Service = @('api'),

    [switch]$All,
    [string]$ServerHost,
    [string]$ServerUser,
    [string]$RemoteDir,
    [switch]$SkipSecretScan,
    [switch]$SkipBuild,
    [ValidateSet('Registry', 'Scp')]
    [string]$TransferMode = 'Scp',
    [switch]$RefreshMonitorAgent,
    [ValidateRange(1024, 65535)]
    [int]$RegistryLocalPort = 5001,
    [switch]$SaveCredential,
    [switch]$ClearCredential
)

$ErrorActionPreference = 'Stop'

$BackendRoot = Split-Path -Parent $PSScriptRoot
$ScriptsDir  = $PSScriptRoot
$ConfigPath  = Join-Path $ScriptsDir '.env.deploy'
$CredPath    = Join-Path $ScriptsDir '.deploy-credential.xml'

# Per-service build and deploy metadata. Keys match the docker compose
# service names in /root/pastil_app/docker-compose.yml.
$ServiceMap = [ordered]@{
    'monitor-agent' = @{
        Project    = 'MonitorAgent/MonitorAgent.csproj'
        PublishDir = 'publish-monitor-agent'
        Dockerfile = 'MonitorAgent/Dockerfile.runtime'
        Image      = 'pastil-monitor-agent:latest'
        Tar        = 'pastil-monitor-agent.tar'
        RemoteSub  = 'monitor-agent'
        Container  = 'pastil-monitor-agent'
    }
    'api' = @{
        Project    = 'Api/Api.csproj'
        PublishDir = 'publish-api'
        Dockerfile = 'Api/Dockerfile.runtime'
        Image      = 'pastil-new-pastil-api:latest'
        Tar        = 'pastil-api.tar'
        RemoteSub  = 'api'
        Container  = 'pastil-api-container'
    }
    'file' = @{
        Project    = 'File/File.csproj'
        PublishDir = 'publish-file'
        Dockerfile = 'File/Dockerfile.runtime'
        Image      = 'pastil-new-pastil-file:latest'
        Tar        = 'pastil-file.tar'
        RemoteSub  = 'file'
        Container  = 'pastil-file-container'
    }
    'payment' = @{
        Project    = 'Payment/Payment.csproj'
        PublishDir = 'publish-payment'
        Dockerfile = 'Payment/Dockerfile.runtime'
        Image      = 'pastil-new-pastil-payment:latest'
        Tar        = 'pastil-payment.tar'
        RemoteSub  = 'payment'
        Container  = 'pastil-payment-container'
    }
}

if ($All) {
    $Service = @('api', 'file', 'payment')
}

# Accept "api,file" as one string (the `powershell -File` case) as well as a
# real array, and normalise case.
$requested = @(
    $Service |
        ForEach-Object { $_ -split ',' } |
        ForEach-Object { $_.Trim().ToLowerInvariant() } |
        Where-Object { $_ }
)

$unknown = @($requested | Where-Object { -not $ServiceMap.Contains($_) })
if ($unknown.Count -gt 0) {
    Write-Host ''
    Write-Host ("  Unknown service(s): {0}" -f ($unknown -join ', ')) -ForegroundColor Red
    Write-Host ("  Valid values are: {0}" -f (($ServiceMap.Keys) -join ', ')) -ForegroundColor Gray
    Write-Host ''
    exit 1
}

# Preserve canonical order (api, file, payment) and drop duplicates.
$targets = @($ServiceMap.Keys | Where-Object { $requested -contains $_ })

# API only needs the already-running private monitor agent. Rebuilding and
# copying its 90 MB image on every API deploy was unnecessary. Refresh it only
# when MonitorAgent changed, using the explicit switch above.
if ($RefreshMonitorAgent -and $targets -contains 'api' -and $targets -notcontains 'monitor-agent') {
    $targets = @('monitor-agent') + @($targets | Where-Object { $_ -ne 'monitor-agent' })
}

if ($targets.Count -eq 0) {
    Write-Host ''
    Write-Host '  No services selected.' -ForegroundColor Red
    Write-Host ''
    exit 1
}

$script:StepIndex = 0
$script:StartTime = Get-Date

function Write-Step {
    param([string]$Message)
    $script:StepIndex++
    Write-Host ''
    Write-Host ("  [{0}] {1}" -f $script:StepIndex, $Message) -ForegroundColor Cyan
}

function Write-Ok {
    param([string]$Message)
    Write-Host ("      OK  {0}" -f $Message) -ForegroundColor Green
}

function Write-Warn {
    param([string]$Message)
    Write-Host ("      !   {0}" -f $Message) -ForegroundColor Yellow
}

function Stop-WithError {
    param([string]$Message)
    Write-Host ''
    Write-Host ("  FAILED: {0}" -f $Message) -ForegroundColor Red
    Write-Host ''
    exit 1
}

function Invoke-NativeCapture {
    <#
        Runs a native executable and returns its combined output plus exit
        code. $ErrorActionPreference is deliberately set to SilentlyContinue
        inside this function: in Windows PowerShell 5.1, redirecting a native
        command's stderr wraps every line in a NativeCommandError, which
        would otherwise terminate under the script's global 'Stop' setting
        even when the command succeeded, or echo raw noise ahead of the
        caller's own message. Everything is captured in the returned Text,
        so the caller decides what to display.
    #>
    param([string]$Exe, [string[]]$Arguments)

    $ErrorActionPreference = 'SilentlyContinue'
    $output = & $Exe @Arguments 2>&1
    return [pscustomobject]@{
        ExitCode = $LASTEXITCODE
        Text     = ($output | Out-String)
    }
}

function Invoke-NativeStreaming {
    <#
        Runs a native executable, streaming its output live to the console,
        and returns the exit code.

        dotnet and docker both write ordinary progress to stderr. Under the
        script's global $ErrorActionPreference = 'Stop', Windows PowerShell
        5.1 turns that into a terminating NativeCommandError even when the
        command is succeeding, so this runs with 'Continue' in function
        scope and merges stderr into the display stream. Success is judged
        by the exit code alone, which is what the caller checks.
    #>
    param([string]$Exe, [string[]]$Arguments)

    $ErrorActionPreference = 'Continue'
    & $Exe @Arguments 2>&1 | ForEach-Object {
        # Merged stderr arrives as ErrorRecord objects whose ToString() is the
        # useless type name, so print the wrapped message instead.
        if ($_ -is [System.Management.Automation.ErrorRecord]) {
            Write-Host $_.Exception.Message
        } else {
            Write-Host $_
        }
    }
    return $LASTEXITCODE
}

function Resolve-Executable {
    param([string]$Name, [string[]]$Fallbacks)

    $command = Get-Command $Name -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }

    foreach ($candidate in $Fallbacks) {
        if (Test-Path -LiteralPath $candidate) { return $candidate }
    }

    return $null
}

# ---------------------------------------------------------------------------
# Credential housekeeping
# ---------------------------------------------------------------------------

if ($ClearCredential) {
    if (Test-Path -LiteralPath $CredPath) {
        Remove-Item -LiteralPath $CredPath -Force
        Write-Host 'Stored deploy credential removed.' -ForegroundColor Green
    } else {
        Write-Host 'No stored credential to remove.' -ForegroundColor Yellow
    }
    exit 0
}

# ---------------------------------------------------------------------------
# Configuration
# ---------------------------------------------------------------------------

$config = @{}
if (Test-Path -LiteralPath $ConfigPath) {
    foreach ($line in (Get-Content -LiteralPath $ConfigPath)) {
        $trimmed = $line.Trim()
        if (-not $trimmed -or $trimmed.StartsWith('#')) { continue }
        $separator = $trimmed.IndexOf('=')
        if ($separator -le 0) { continue }
        $key = $trimmed.Substring(0, $separator).Trim()
        $value = $trimmed.Substring($separator + 1).Trim().Trim('"').Trim("'")
        $config[$key] = $value
    }
}

if (-not $ServerHost) { $ServerHost = $config['PASTIL_DEPLOY_HOST'] }
if (-not $ServerUser) { $ServerUser = $config['PASTIL_DEPLOY_USER'] }
if (-not $RemoteDir)  { $RemoteDir  = $config['PASTIL_DEPLOY_REMOTE_DIR'] }

if (-not $ServerUser) { $ServerUser = 'root' }
if (-not $RemoteDir)  { $RemoteDir  = '/root/pastil_app' }

if (-not $ServerHost) {
    Write-Host ''
    Write-Host '  No server host configured.' -ForegroundColor Yellow
    Write-Host ''
    Write-Host "  Create $ConfigPath with:" -ForegroundColor Gray
    Write-Host ''
    Write-Host '      PASTIL_DEPLOY_HOST=<server ip or hostname>' -ForegroundColor Gray
    Write-Host '      PASTIL_DEPLOY_USER=root' -ForegroundColor Gray
    Write-Host '      PASTIL_DEPLOY_REMOTE_DIR=/root/pastil_app' -ForegroundColor Gray
    Write-Host ''
    Write-Host '  (that file is gitignored), or pass -ServerHost <ip>.' -ForegroundColor Gray
    Write-Host ''
    exit 1
}

# ---------------------------------------------------------------------------
# Prerequisites
# ---------------------------------------------------------------------------

Write-Host ''
Write-Host '  Pastil backend deploy' -ForegroundColor White
Write-Host ("  services: {0}" -f ($targets -join ', ')) -ForegroundColor DarkGray
Write-Host ("  target:   {0}@{1}:{2}" -f $ServerUser, $ServerHost, $RemoteDir) -ForegroundColor DarkGray

Write-Step 'Checking prerequisites'

$dotnetExe = Resolve-Executable -Name 'dotnet' -Fallbacks @('C:\Program Files\dotnet\dotnet.exe')
$dockerExe = Resolve-Executable -Name 'docker' -Fallbacks @('C:\Program Files\Docker\Docker\resources\bin\docker.exe')
$pscpExe   = Resolve-Executable -Name 'pscp'   -Fallbacks @('C:\Program Files\PuTTY\pscp.exe')
$plinkExe  = Resolve-Executable -Name 'plink'  -Fallbacks @('C:\Program Files\PuTTY\plink.exe')

if (-not $dotnetExe) { Stop-WithError 'dotnet not found on PATH.' }
if (-not $dockerExe) { Stop-WithError 'docker not found on PATH.' }
if (-not $pscpExe)   { Stop-WithError 'pscp not found. Install PuTTY (https://www.putty.org).' }
if (-not $plinkExe)  { Stop-WithError 'plink not found. Install PuTTY (https://www.putty.org).' }

$dockerProbe = Invoke-NativeCapture -Exe $dockerExe -Arguments @('info', '--format', '{{.ServerVersion}}')
if ($dockerProbe.ExitCode -ne 0) {
    Stop-WithError 'Docker daemon is not responding. Is Docker Desktop running?'
}

foreach ($name in $targets) {
    $meta = $ServiceMap[$name]
    foreach ($required in @($meta.Project, $meta.Dockerfile)) {
        $path = Join-Path $BackendRoot $required
        if (-not (Test-Path -LiteralPath $path)) {
            Stop-WithError "Missing $required (needed for service '$name')."
        }
    }
}

Write-Ok 'dotnet, docker, pscp, plink and all service files present'

# ---------------------------------------------------------------------------
# Credential
# ---------------------------------------------------------------------------

Write-Step 'Resolving SSH credential'

$securePassword = $null

if ($SaveCredential) {
    $securePassword = Read-Host -Prompt "  SSH password for $ServerUser@$ServerHost" -AsSecureString
    $securePassword | ConvertFrom-SecureString | Set-Content -LiteralPath $CredPath -Encoding utf8
    Write-Ok "Credential saved (DPAPI-encrypted) to $CredPath"
} elseif (Test-Path -LiteralPath $CredPath) {
    try {
        $securePassword = (Get-Content -LiteralPath $CredPath -Raw).Trim() | ConvertTo-SecureString -ErrorAction Stop
        Write-Ok 'Using stored credential'
    } catch {
        Write-Warn 'Stored credential could not be decrypted (different user or machine). Prompting instead.'
        $securePassword = $null
    }
}

if (-not $securePassword) {
    # Launched from Pastil Deploy (stdin is a pipe nobody writes to): Read-Host would wait forever.
    # Fail with a clear message instead; the key icon on the card opens a real console with -SaveCredential.
    if ([Console]::IsInputRedirected) {
        Stop-WithError 'No usable stored SSH credential, and no console to type the password in. Click the key icon on this card in Pastil Deploy to save the password, then run again.'
    }
    $securePassword = Read-Host -Prompt "  SSH password for $ServerUser@$ServerHost" -AsSecureString
}

# Write the password to a temp file for plink/pscp -pwfile. This keeps it out
# of the process command line (where -pw would expose it to any process list).
$pwFile = Join-Path ([System.IO.Path]::GetTempPath()) ("pastil-deploy-{0}.tmp" -f ([guid]::NewGuid().ToString('N')))
$bstr = [System.Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
try {
    $plainPassword = [System.Runtime.InteropServices.Marshal]::PtrToStringBSTR($bstr)
    # No trailing newline: plink reads the whole first line as the password.
    [System.IO.File]::WriteAllText($pwFile, $plainPassword, (New-Object System.Text.UTF8Encoding($false)))
    $plainPassword = $null
} finally {
    [System.Runtime.InteropServices.Marshal]::ZeroFreeBSTR($bstr)
}

function Remove-PasswordFile {
    if (Test-Path -LiteralPath $pwFile) {
        try {
            # Overwrite before deleting so the plaintext does not linger on disk.
            [System.IO.File]::WriteAllText($pwFile, ('0' * 256))
        } catch { }
        Remove-Item -LiteralPath $pwFile -Force -ErrorAction SilentlyContinue
    }
}

$script:RegistryTunnel = $null
$script:RegistryTunnelLogPaths = @()
$RegistryName = 'pastil-deploy-registry'
$RegistryRemoteAddress = '127.0.0.1:5000'
$RegistryLocalAddress = "127.0.0.1:$RegistryLocalPort"

function Test-PrivateRegistryTunnel {
    # A successful TCP connect only proves that plink opened a local listener.
    # It can happen before SSH authentication/remote port forwarding is ready.
    # Verify the registry's V2 endpoint through the tunnel before Docker tries
    # to push, otherwise Docker reports a misleading connection-refused error.
    $client = New-Object System.Net.WebClient
    $client.Proxy = $null
    try {
        [void]$client.DownloadString("http://$RegistryLocalAddress/v2/")
        return $true
    } catch {
        return $false
    } finally {
        $client.Dispose()
    }
}

function Get-RegistryTunnelDiagnostics {
    $details = @()
    foreach ($path in $script:RegistryTunnelLogPaths) {
        if (Test-Path -LiteralPath $path) {
            $content = (Get-Content -LiteralPath $path -Raw -ErrorAction SilentlyContinue).Trim()
            if ($content) { $details += $content }
        }
    }
    return ($details -join ' ')
}

function Start-PrivateRegistryTunnel {
    # The registry itself is bound to 127.0.0.1 on the server. Docker reaches
    # it over this authenticated SSH tunnel only; the registry is never
    # exposed on the public network.
    $forward = "127.0.0.1:$RegistryLocalPort`:$RegistryRemoteAddress"
    # Keep a harmless remote command running for the lifetime of the
    # forwarding session. On this Windows/PuTTY setup, -N could exit after
    # the readiness probe, leaving Docker with a closed localhost port. The
    # command is terminated locally in finally as soon as deployment ends.
    $arguments = @(
        '-batch', '-ssh', '-T', '-L', $forward,
        '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost,
        'while :; do sleep 3600; done')

    foreach ($path in $script:RegistryTunnelLogPaths) {
        Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    }
    $logBase = Join-Path ([System.IO.Path]::GetTempPath()) ("pastil-registry-tunnel-{0}" -f [guid]::NewGuid().ToString('N'))
    $stdoutPath = "$logBase.out"
    $stderrPath = "$logBase.err"
    $script:RegistryTunnelLogPaths = @($stdoutPath, $stderrPath)
    $process = Start-Process -FilePath $plinkExe -ArgumentList $arguments -PassThru -WindowStyle Hidden `
        -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath

    for ($attempt = 1; $attempt -le 60; $attempt++) {
        if ($process.HasExited) {
            $diagnostics = Get-RegistryTunnelDiagnostics
            if (-not $diagnostics) { $diagnostics = 'No diagnostic output was written by plink.' }
            Stop-WithError "The private registry SSH tunnel exited before it became ready: $diagnostics"
        }
        if (Test-PrivateRegistryTunnel) {
            return $process
        }
        Start-Sleep -Milliseconds 250
    }

    try { Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue } catch { }
    $diagnostics = Get-RegistryTunnelDiagnostics
    if (-not $diagnostics) { $diagnostics = 'No diagnostic output was written by plink.' }
    Stop-WithError "Timed out waiting for a registry response through localhost:$RegistryLocalPort. $diagnostics"
}

function Ensure-PrivateRegistryTunnel {
    # A build can take minutes. Do not assume the SSH forward that was ready
    # before the build is still alive when Docker actually starts a push.
    if ($script:RegistryTunnel -and -not $script:RegistryTunnel.HasExited -and (Test-PrivateRegistryTunnel)) {
        return
    }

    if ($script:RegistryTunnel -and -not $script:RegistryTunnel.HasExited) {
        try { Stop-Process -Id $script:RegistryTunnel.Id -Force -ErrorAction SilentlyContinue } catch { }
    }
    $script:RegistryTunnel = Start-PrivateRegistryTunnel
}

try {

    # -----------------------------------------------------------------------
    # Connectivity check (also surfaces an uncached host key early)
    # -----------------------------------------------------------------------

    Write-Step 'Testing SSH connection'

    $probe = Invoke-NativeCapture -Exe $plinkExe -Arguments @(
        '-batch', '-ssh', '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost, 'echo pastil-ssh-ok')
    if ($probe.ExitCode -ne 0) {
        $probeText = $probe.Text
        if ($probeText -match 'host key is not cached|server''s host key') {
            Write-Host ''
            Write-Host '  The server host key is not cached yet.' -ForegroundColor Yellow
            Write-Host '  Accept it once by running this and answering y:' -ForegroundColor Gray
            Write-Host ''
            Write-Host ("      plink -ssh {0}@{1}" -f $ServerUser, $ServerHost) -ForegroundColor Gray
            Write-Host ''
            Write-Host '  Then re-run this script.' -ForegroundColor Gray
            Stop-WithError 'Host key not cached.'
        }
        Write-Host $probeText -ForegroundColor DarkGray
        Stop-WithError 'SSH connection failed. Check host, user and password.'
    }

    Write-Ok "Connected to $ServerUser@$ServerHost"

# -----------------------------------------------------------------------
# Private monitoring-agent bootstrap
    # -----------------------------------------------------------------------

    if ($targets -contains 'monitor-agent' -or $targets -contains 'api') {
        $monitoringComposePath = Join-Path $BackendRoot 'MonitorAgent\docker-compose.monitoring.yml'
        $remoteMonitoringCompose = "{0}@{1}:{2}/pastil-monitoring.compose.yml" -f $ServerUser, $ServerHost, $RemoteDir

        Write-Step 'Preparing secure monitoring agent'
        $code = Invoke-NativeStreaming -Exe $pscpExe -Arguments @(
            '-batch', '-pwfile', $pwFile, $monitoringComposePath, $remoteMonitoringCompose)
        if ($code -ne 0) { Stop-WithError 'Uploading the monitoring compose override failed.' }

        # The token is generated remotely once, stored mode 600, and shared
        # only by the API container and the internal-only monitor agent. It
        # never passes through the desktop app, logs, or a mobile client.
        $remoteMonitoringSetup = @(
            'set -e',
            "mkdir -p '$RemoteDir/monitor-agent'",
            "cd '$RemoteDir'",
            "if [ ! -s monitor-agent.env ]; then umask 077; token=`$(openssl rand -hex 32 2>/dev/null || head -c 32 /dev/urandom | od -An -tx1 | tr -d ' ' | tr -d '\n'); printf 'PASTIL_MONITOR_AGENT_TOKEN=%s\n' `"`$token`" > monitor-agent.env; fi",
            'chmod 600 monitor-agent.env'
        ) -join ' && '
        $code = Invoke-NativeStreaming -Exe $plinkExe -Arguments @(
            '-batch', '-ssh', '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost, $remoteMonitoringSetup)
        if ($code -ne 0) { Stop-WithError 'Preparing the monitoring agent on the server failed.' }
        Write-Ok 'Private monitoring token is ready on the server'
    }

    # -----------------------------------------------------------------------
    # Pre-flight: tracked secrets
    # -----------------------------------------------------------------------

    if ($SkipSecretScan) {
        Write-Step 'Secret scan (skipped)'
        Write-Warn '-SkipSecretScan was passed.'
    } else {
        Write-Step 'Scanning for tracked secrets'
        $scanScript = Join-Path $ScriptsDir 'Test-NoTrackedSecrets.ps1'
        if (Test-Path -LiteralPath $scanScript) {
            try {
                & $scanScript -RepositoryRoot $BackendRoot | Out-Null
                Write-Ok 'No tracked secrets found'
            } catch {
                Write-Host ''
                Write-Host ($_.Exception.Message) -ForegroundColor Red
                Stop-WithError 'Secret scan failed. Fix the findings, or re-run with -SkipSecretScan if they are false positives.'
            }
        } else {
            Write-Warn 'Test-NoTrackedSecrets.ps1 not found, skipping.'
        }
    }

    # -----------------------------------------------------------------------
    # Per-service build + deploy
    # -----------------------------------------------------------------------

    if ($TransferMode -eq 'Registry') {
        Write-Step 'Preparing private deploy registry'

        # Keep the registry private: it is bound solely to the server's
        # loopback interface and is reached from this machine via plink's
        # authenticated port-forward below.
        $remoteRegistrySetup = @(
            'set -e',
            ("if docker container inspect {0} >/dev/null 2>&1; then docker start {0} >/dev/null 2>&1 || true; else docker pull registry:2 >/dev/null && docker run -d --restart unless-stopped --name {0} -p 127.0.0.1:5000:5000 -v {0}-data:/var/lib/registry registry:2 >/dev/null; fi" -f $RegistryName),
            ("docker container inspect -f '{{{{.State.Running}}}}' {0} | grep -qx true" -f $RegistryName)
        ) -join ' && '
        $code = Invoke-NativeStreaming -Exe $plinkExe -Arguments @(
            '-batch', '-ssh', '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost, $remoteRegistrySetup)
        if ($code -ne 0) {
            Stop-WithError 'Could not prepare the private deploy registry on the server. Re-run with -TransferMode Scp to use the legacy transfer.'
        }

        Ensure-PrivateRegistryTunnel
        Write-Ok ("Private registry is available through {0}" -f $RegistryLocalAddress)
    } else {
        Write-Step 'Using reliable full-image transfer'
        Write-Ok 'SCP mode selected; private registry is bypassed'
    }

    $deployed = @()

    foreach ($name in $targets) {
        $meta = $ServiceMap[$name]
        $legacyTarPath = $null

        Write-Host ''
        Write-Host ("  --- {0} " -f $name.ToUpper()).PadRight(60, '-') -ForegroundColor Magenta

        if ($SkipBuild) {
            Write-Step "$name : build (skipped)"
            $imageProbe = Invoke-NativeCapture -Exe $dockerExe -Arguments @('image', 'inspect', $meta.Image)
            if ($imageProbe.ExitCode -eq 0) {
                Write-Warn ("Reusing local image {0}" -f $meta.Image)
            } elseif ($TransferMode -eq 'Scp') {
                $legacyTarPath = Join-Path $BackendRoot $meta.Tar
                if (-not (Test-Path -LiteralPath $legacyTarPath -PathType Leaf)) {
                    Stop-WithError "-SkipBuild requires local image $($meta.Image) or $legacyTarPath."
                }
                Write-Warn ("Reusing existing archive {0}" -f $legacyTarPath)
            } else {
                Stop-WithError "-SkipBuild was passed but local image $($meta.Image) does not exist."
            }
        } else {
            Push-Location $BackendRoot
            try {
                $buildProperties = @()
                if ($name -eq 'api') {
                    $buildProperties += '/p:PastilApiRuntimeOnly=true'
                }

                $buildTimer = [System.Diagnostics.Stopwatch]::StartNew()
                Write-Step "$name : dotnet restore"
                # The containers are linux/amd64,
                # so publish for linux-x64 only: drops the win-*/osx native and
                # runtime-specific assemblies that can never load there.
                $code = Invoke-NativeStreaming -Exe $dotnetExe -Arguments (@('restore', $meta.Project, '-r', 'linux-x64') + $buildProperties)
                if ($code -ne 0) { Stop-WithError "dotnet restore failed for $name (exit code $code)" }
                $restoreSeconds = $buildTimer.Elapsed.TotalSeconds
                Write-Ok ('Restore complete in {0:N1}s' -f $restoreSeconds)

                # dotnet publish -o never deletes files, so stale assemblies, old
                # runtimes/ and language folders would otherwise pile up forever.
                $publishPath = Join-Path $BackendRoot $meta.PublishDir
                if (Test-Path -LiteralPath $publishPath) {
                    Remove-Item -LiteralPath $publishPath -Recurse -Force
                }

                Write-Step "$name : dotnet publish (Release)"
                $code = Invoke-NativeStreaming -Exe $dotnetExe -Arguments (@(
                    'publish', $meta.Project, '-c', 'Release', '-o', $meta.PublishDir,
                    '-r', 'linux-x64', '--self-contained', 'false',
                    '--no-restore', '/p:UseAppHost=false') + $buildProperties)
                if ($code -ne 0) { Stop-WithError "dotnet publish failed for $name (exit code $code)" }
                $publishEnd = $buildTimer.Elapsed.TotalSeconds
                Write-Ok ('Publish complete in {0:N1}s (including output cleanup)' -f ($publishEnd - $restoreSeconds))

                Write-Step "$name : docker build"
                $code = Invoke-NativeStreaming -Exe $dockerExe -Arguments @(
                    'build', '-f', $meta.Dockerfile, '-t', $meta.Image, '.')
                if ($code -ne 0) { Stop-WithError "docker build failed for $name (exit code $code)" }
                $buildTimer.Stop()
                Write-Ok ('Image built: {0} in {1:N1}s' -f $meta.Image, ($buildTimer.Elapsed.TotalSeconds - $publishEnd))
                Write-Ok ('{0} local build total: {1:N1}s (before transfer)' -f $name, $buildTimer.Elapsed.TotalSeconds)

            } finally {
                Pop-Location
            }
        }

        $localRegistryImage = "{0}/{1}" -f $RegistryLocalAddress, $meta.Image
        $remoteRegistryImage = "{0}/{1}" -f $RegistryRemoteAddress, $meta.Image

        if ($TransferMode -eq 'Registry') {
            Write-Step "$name : pushing changed image layers"
            Write-Host '      unchanged layers are skipped by the private registry...' -ForegroundColor DarkGray
            $code = Invoke-NativeStreaming -Exe $dockerExe -Arguments @('tag', $meta.Image, $localRegistryImage)
            if ($code -ne 0) { Stop-WithError "Could not tag $name for the private registry." }
            Ensure-PrivateRegistryTunnel
            $code = Invoke-NativeStreaming -Exe $dockerExe -Arguments @('push', $localRegistryImage)
            if ($code -ne 0) {
                $tunnelState = if ($script:RegistryTunnel -and -not $script:RegistryTunnel.HasExited) { 'still running' } else { 'exited' }
                $diagnostics = Get-RegistryTunnelDiagnostics
                if (-not $diagnostics) { $diagnostics = 'No diagnostic output was written by plink.' }
                Stop-WithError "Registry push failed for $name (exit code $code; tunnel $tunnelState): $diagnostics"
            }
            Write-Ok 'Changed layers uploaded'
        } else {
            $archiveDirectory = $null
            $tarPath = $legacyTarPath
            try {
                if (-not $tarPath) {
                    Write-Step "$name : docker save"
                    $archiveDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("pastil-image-{0}" -f [guid]::NewGuid().ToString('N'))
                    [void][System.IO.Directory]::CreateDirectory($archiveDirectory)
                    $tarPath = Join-Path $archiveDirectory $meta.Tar
                    $code = Invoke-NativeStreaming -Exe $dockerExe -Arguments @('save', '-o', $tarPath, $meta.Image)
                    if ($code -ne 0) { Stop-WithError "docker save failed for $name (exit code $code)" }
                    Write-Ok ("{0} written" -f $meta.Tar)
                }

                Write-Step "$name : uploading image"
                $tarSizeMb = [math]::Round((Get-Item -LiteralPath $tarPath).Length / 1MB, 1)
                Write-Host ("      transferring {0} MB, this is usually the slow part..." -f $tarSizeMb) -ForegroundColor DarkGray

                $remoteTarget = "{0}@{1}:{2}/{3}/{4}" -f $ServerUser, $ServerHost, $RemoteDir, $meta.RemoteSub, $meta.Tar
                $code = Invoke-NativeStreaming -Exe $pscpExe -Arguments @(
                    '-batch', '-pwfile', $pwFile, $tarPath, $remoteTarget)
                if ($code -ne 0) { Stop-WithError "Upload failed for $name (exit code $code)" }
                Write-Ok 'Upload complete'
            } finally {
                if ($archiveDirectory) {
                    try {
                        if ($tarPath) { [System.IO.File]::Delete($tarPath) }
                        [System.IO.Directory]::Delete($archiveDirectory, $false)
                    } catch {
                        Write-Warn ("Could not remove temporary archive directory {0}: {1}" -f $archiveDirectory, $_.Exception.Message)
                    }
                }
            }
        }

        Write-Step "$name : recreating container"

        $composeCommand = if ($name -eq 'monitor-agent' -or $name -eq 'api') {
            'docker compose -f docker-compose.yml -f pastil-monitoring.compose.yml'
        } else {
            'docker compose'
        }

        $remoteImageCommands = if ($TransferMode -eq 'Registry') {
            @(
                ("docker pull {0}" -f $remoteRegistryImage),
                ("docker tag {0} {1}" -f $remoteRegistryImage, $meta.Image)
            )
        } else {
            @(("docker load -i {0}/{1}" -f $meta.RemoteSub, $meta.Tar))
        }

        $remoteCommand = @('set -e', "cd '$RemoteDir'") + $remoteImageCommands + @(
            ("{0} up -d --no-deps --force-recreate {1}" -f $composeCommand, $name)
        ) -join ' && '

        $code = Invoke-NativeStreaming -Exe $plinkExe -Arguments @(
            '-batch', '-ssh', '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost, $remoteCommand)
        if ($code -ne 0) { Stop-WithError "Remote image activation / compose up failed for $name (exit code $code)" }
        Write-Ok 'Container recreated'

        Write-Step "$name : verifying"

        $status = Invoke-NativeCapture -Exe $plinkExe -Arguments @(
            '-batch', '-ssh', '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost,
            ("docker ps --filter name={0} --format '{{{{.Status}}}}'" -f $meta.Container))
        $statusText = $status.Text.Trim()

        if ($statusText -match '^Up ') {
            Write-Ok ("{0} is {1}" -f $meta.Container, $statusText)
            $deployed += $name
        } else {
            Write-Warn ("Unexpected container status: '{0}'" -f $statusText)
            Write-Host ''
            Write-Host '      Recent logs:' -ForegroundColor DarkGray
            $logs = Invoke-NativeCapture -Exe $plinkExe -Arguments @(
                '-batch', '-ssh', '-l', $ServerUser, '-pwfile', $pwFile, $ServerHost,
                ('docker logs {0} --tail 40' -f $meta.Container))
            foreach ($line in ($logs.Text -split "`r?`n")) {
                Write-Host ("      {0}" -f $line) -ForegroundColor DarkGray
            }
            Stop-WithError "$name container is not running. See logs above."
        }
    }

    $elapsed = (Get-Date) - $script:StartTime
    Write-Host ''
    Write-Host ("  Deployed {0} in {1:mm\:ss}." -f ($deployed -join ', '), $elapsed) -ForegroundColor Green
    Write-Host ''
    Write-Host '  Useful follow-ups:' -ForegroundColor DarkGray
    foreach ($name in $deployed) {
        Write-Host ("      plink -ssh {0}@{1} ""docker logs {2} --tail 100""" -f $ServerUser, $ServerHost, $ServiceMap[$name].Container) -ForegroundColor DarkGray
    }
    Write-Host ''

} finally {
    if ($script:RegistryTunnel -and -not $script:RegistryTunnel.HasExited) {
        try { Stop-Process -Id $script:RegistryTunnel.Id -Force -ErrorAction SilentlyContinue } catch { }
    }
    foreach ($path in $script:RegistryTunnelLogPaths) {
        Remove-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    }
    Remove-PasswordFile
}
