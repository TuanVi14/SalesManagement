#Requires -Version 7.4
[CmdletBinding(SupportsShouldProcess, ConfirmImpact = 'High')]
param(
    [ValidateSet('Plan', 'Install', 'Start', 'Stop', 'Verify', 'Remove')]
    [string]$Action = 'Plan',
    [Parameter(Mandatory)][string]$PublishDirectory,
    [Parameter(Mandatory)][string]$ConfigPath,
    [Parameter(Mandatory)][uri]$ApiUrl,
    [Parameter(Mandatory)][ipaddress]$LanAddress,
    [Parameter(Mandatory)][string]$ClientScope,
    [Parameter(Mandatory)][string]$ExpectedSqlDataSource,
    [Parameter(Mandatory)][string]$ExpectedTestDatabase,
    [pscredential]$ServiceCredential
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$serviceName = 'SalesManagementApi'
$ruleName = 'SalesManagementApi-T05Test-LAN'
$ownerDescription = 'SalesManagement T05 acceptance test (manage-t05-test-service.ps1)'

function Resolve-LocalFileSystemPath([string]$Path, [string]$PathType) {
    if ($Path -notmatch '^[A-Za-z]:[\\/]' -or $Path.Contains('"') -or
        -not (Test-Path -LiteralPath $Path -PathType $PathType)) {
        throw "Supply an existing absolute local $PathType path."
    }

    return (Resolve-Path -LiteralPath $Path).ProviderPath
}

function Assert-RuleMatches($Rule) {
    if (-not $Rule) { return }

    $addresses = $Rule | Get-NetFirewallAddressFilter
    $ports = $Rule | Get-NetFirewallPortFilter
    $application = $Rule | Get-NetFirewallApplicationFilter
    if ($Rule.Description -ne $ownerDescription -or $Rule.Direction -ne 'Inbound' -or
        $Rule.Action -ne 'Allow' -or $Rule.Profile -ne 'Private' -or $Rule.Enabled -ne 'True' -or
        @($addresses.LocalAddress).Count -ne 1 -or $addresses.LocalAddress -ne $LanAddress.IPAddressToString -or
        @($addresses.RemoteAddress).Count -ne 1 -or $addresses.RemoteAddress -ne $ClientScope -or
        $ports.Protocol -ne 'TCP' -or @($ports.LocalPort).Count -ne 1 -or $ports.LocalPort -ne "$($ApiUrl.Port)" -or
        $application.Program -ne $executable) {
        throw 'The existing firewall rule does not match the requested managed test rule. Review it manually.'
    }
}

function Assert-ServiceMatches($Service) {
    if ($Service -and ($Service.PathName -cne $binaryPath -or $Service.Description -ne $ownerDescription)) {
        throw 'The existing service does not match the requested managed test service. Review it manually.'
    }
}

function Assert-TestConfiguration {
    try {
        $configuration = Get-Content -LiteralPath $configFile -Raw | ConvertFrom-Json -AsHashtable
        $sql = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($configuration.ConnectionStrings.SalesManagement)
        $endpoint = @($configuration.Kestrel.Endpoints.Values)
        $certificate = $endpoint[0]['Certificate'] ?? $configuration.Kestrel.Certificates.Default
        $listenUrl = [uri]$endpoint[0].Url
        $allowedHosts = $configuration.AllowedHosts -split ';' | ForEach-Object { $_.Trim() }
        $hasValidKey = [Convert]::FromBase64String($configuration.Auth.SigningKeyBase64).Length -ge 32
    } catch {
        throw 'Deployment configuration is missing or invalid. Check JSON, SQL, certificate and signing settings locally.'
    }

    if ($sql.InitialCatalog -ne $ExpectedTestDatabase -or $sql.DataSource -ne $ExpectedSqlDataSource -or
        -not $sql.IntegratedSecurity -or -not $sql.Encrypt -or $sql.TrustServerCertificate -or
        $sql.AttachDBFilename -or $sql.UserID -or $sql.Password -or $sql.FailoverPartner) {
        throw 'Use the specified dedicated SQL test database with Windows authentication and verified TLS.'
    }
    if ($endpoint.Count -ne 1 -or -not $listenUrl.IsAbsoluteUri -or $listenUrl.Scheme -ne 'https' -or
        $listenUrl.Port -ne $ApiUrl.Port -or $listenUrl.Host -notin @('0.0.0.0', $LanAddress.IPAddressToString) -or
        $allowedHosts -notcontains $ApiUrl.DnsSafeHost -or $allowedHosts -match '\*' -or -not $hasValidKey) {
        throw 'Match the server DNS hostname and API port in a single HTTPS endpoint with a valid signing key.'
    }
    if (-not $certificate -or [string]::IsNullOrWhiteSpace($certificate['Subject']) -or $certificate['Store'] -ne 'My' -or
        $certificate['Location'] -ne 'LocalMachine' -or $certificate['AllowInvalid'] -or $certificate['Path']) {
        throw 'Use a valid LocalMachine\My server certificate selected by subject.'
    }

    return $certificate.Subject
}

if (-not $IsWindows) { throw 'This script requires Windows.' }
if (-not $ApiUrl.IsAbsoluteUri -or $ApiUrl.Scheme -ne 'https' -or $ApiUrl.HostNameType -ne 'Dns' -or
    $ApiUrl.IsLoopback -or $ApiUrl.AbsolutePath -ne '/' -or $ApiUrl.UserInfo -or $ApiUrl.Query -or $ApiUrl.Fragment) {
    throw 'ApiUrl must be an HTTPS origin using the LAN DNS hostname.'
}
if ($LanAddress.AddressFamily -ne [System.Net.Sockets.AddressFamily]::InterNetwork -or
    [ipaddress]::IsLoopback($LanAddress) -or $LanAddress.GetAddressBytes()[0] -eq 0 -or $LanAddress.GetAddressBytes()[0] -ge 224) {
    throw 'LanAddress must be a concrete IPv4 LAN address.'
}
if ($ClientScope -notmatch '^(?<Address>(?:\d{1,3}\.){3}\d{1,3})(?:/(?<Prefix>[1-9]|[12][0-9]|3[0-2]))?$') {
    throw 'ClientScope must be a single IPv4 address or IPv4 CIDR approved for testing.'
}
$scopeAddress = [ipaddress]::Any
if (-not [ipaddress]::TryParse($Matches.Address, [ref]$scopeAddress) -or
    [ipaddress]::IsLoopback($scopeAddress) -or $scopeAddress.GetAddressBytes()[0] -eq 0 -or $scopeAddress.GetAddressBytes()[0] -ge 224) {
    throw 'ClientScope must use a concrete IPv4 LAN address or CIDR.'
}
# Firewall returns a single host as an address rather than /32.
$ClientScope = $ClientScope -replace '/32$', ''
if ($ExpectedTestDatabase -notmatch '^SalesManagement_T04_[A-Za-z0-9_]+$' -or
    [string]::IsNullOrWhiteSpace($ExpectedSqlDataSource)) {
    throw 'Supply an explicit SQL data source and a dedicated SalesManagement_T04_* database.'
}

$publishPath = Resolve-LocalFileSystemPath $PublishDirectory Container
$configFile = Resolve-LocalFileSystemPath $ConfigPath Leaf
$executable = Resolve-LocalFileSystemPath (Join-Path $publishPath 'SalesManagement.Api.exe') Leaf
$binaryPath = '"{0}" --environment Deployment --DeploymentConfig "{1}"' -f $executable, $configFile

if ($Action -in @('Plan', 'Install', 'Start', 'Verify')) {
    foreach ($file in @('SalesManagement.Api.dll', 'SalesManagement.Api.deps.json', 'SalesManagement.Api.runtimeconfig.json',
            'Microsoft.Extensions.Hosting.WindowsServices.dll', 'appsettings.Deployment.json')) {
        $null = Resolve-LocalFileSystemPath (Join-Path $publishPath $file) Leaf
    }
    if (-not (Get-Command dotnet -ErrorAction SilentlyContinue) -or
        -not (dotnet --list-runtimes | Where-Object { $_ -match '^Microsoft\.AspNetCore\.App 10\.' })) {
        throw 'Install the ASP.NET Core 10 runtime for the architecture of the API publish.'
    }
    $certificateSubject = Assert-TestConfiguration
}

if ($Action -eq 'Plan') {
    [pscustomobject]@{
        Service = $serviceName; BinaryPath = $binaryPath; StartupType = 'Automatic'
        FirewallRule = $ruleName; Profile = 'Private'; Protocol = 'TCP'; Port = $ApiUrl.Port
        LocalAddress = $LanAddress.IPAddressToString; RemoteAddress = $ClientScope; ApiUrl = $ApiUrl.AbsoluteUri
        TestDatabase = $ExpectedTestDatabase
    }
    return
}

if ($Action -ne 'Verify' -and -not $PSCmdlet.ShouldProcess($serviceName, "$Action T05 test service and managed firewall as applicable")) {
    return
}

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run from an elevated PowerShell 7 session after approval.'
}

$service = Get-CimInstance Win32_Service -Filter "Name='$serviceName'"
$rule = Get-NetFirewallRule -PolicyStore PersistentStore | Where-Object Name -eq $ruleName
Assert-ServiceMatches $service
Assert-RuleMatches $rule

if ($Action -in @('Install', 'Start', 'Verify')) {
    $resolvedAddresses = @([System.Net.Dns]::GetHostAddresses($ApiUrl.DnsSafeHost))
    if ($resolvedAddresses.Count -ne 1 -or -not $resolvedAddresses[0].Equals($LanAddress)) {
        throw 'The API hostname must resolve only to the approved server test IPv4 address.'
    }
    $network = Get-NetIPAddress -AddressFamily IPv4 -IPAddress $LanAddress.IPAddressToString
    if (-not (Get-NetConnectionProfile -InterfaceIndex $network.InterfaceIndex | Where-Object NetworkCategory -eq 'Private')) {
        throw 'The specified server IPv4 address must be on a Private profile.'
    }
    $privateFirewall = Get-NetFirewallProfile -PolicyStore ActiveStore -Name Private
    if ($privateFirewall.Enabled -ne 'True' -or $privateFirewall.DefaultInboundAction -ne 'Block') {
        throw 'The effective Private firewall must be enabled with a Block default inbound action.'
    }
}

if ($Action -in @('Install', 'Start')) {
    $serverCertificate = Get-ChildItem Cert:\LocalMachine\My | Where-Object {
        $_.HasPrivateKey -and $_.SubjectName.Name -like "*$certificateSubject*" -and
        $_.NotBefore -le [datetime]::Now -and $_.NotAfter -gt [datetime]::Now -and
        $_.MatchesHostname($ApiUrl.DnsSafeHost, $false, $false)
    }
    if (-not $serverCertificate) { throw 'No active server certificate with a private key and matching SAN was found.' }
}

switch ($Action) {
    Install {
        if ($service -and $service.StartMode -ne 'Auto') { throw 'Existing test service does not have Automatic startup.' }
        if (-not $service) {
            if (-not $ServiceCredential -or $ServiceCredential.UserName -notmatch '^[^\\]+\\[^\\]+$' -or
                ($ServiceCredential.UserName -split '\\')[-1] -in @('SYSTEM', 'LocalService', 'NetworkService', 'Administrator')) {
                throw 'Supply a pre-provisioned dedicated service credential in DOMAIN\User form.'
            }
            if (Get-NetTCPConnection -State Listen | Where-Object LocalPort -eq $ApiUrl.Port) {
                throw 'The requested API port is already listening.'
            }
            New-Service -Name $serviceName -BinaryPathName $binaryPath -Credential $ServiceCredential `
                -DisplayName 'SalesManagement API (T05 test)' -Description $ownerDescription -StartupType Automatic | Out-Null
        }
        try {
            if (-not $rule) {
                New-NetFirewallRule -PolicyStore PersistentStore -Name $ruleName -DisplayName $ruleName `
                    -Description $ownerDescription -Direction Inbound -Action Allow -Protocol TCP -LocalPort $ApiUrl.Port `
                    -Profile Private -LocalAddress $LanAddress.IPAddressToString -RemoteAddress $ClientScope `
                    -Program $executable | Out-Null
            }
        } catch {
            if (-not $service) { Remove-Service -Name $serviceName }
            throw 'Could not create the managed firewall rule. Inspect test service and rule state before retrying.'
        }
        Write-Output 'Managed service and firewall rule are installed. Run Start separately.'
    }
    Start {
        if (-not $service -or -not $rule) { throw 'Install the managed test service and firewall rule first.' }
        if ($service.State -ne 'Running') { Start-Service -Name $serviceName }
        Get-Service -Name $serviceName | Select-Object Name, Status, StartType
    }
    Verify {
        if (-not $service -or -not $rule -or $service.State -ne 'Running' -or $service.StartMode -ne 'Auto') {
            throw 'The managed service must be Running, Automatic and have the intended firewall rule.'
        }
        $activeRule = Get-NetFirewallRule -PolicyStore ActiveStore | Where-Object Name -eq $ruleName
        if (-not $activeRule) { throw 'The T05 firewall rule is not in the effective policy.' }
        Assert-RuleMatches $activeRule
        $scmListener = Get-NetTCPConnection -State Listen -OwningProcess $service.ProcessId |
            Where-Object { $_.LocalPort -eq $ApiUrl.Port -and $_.LocalAddress -in @('0.0.0.0', $LanAddress.IPAddressToString) }
        if (-not $scmListener) { throw 'The SCM service process does not own the expected IPv4 HTTPS listener.' }
        foreach ($relative in @('health/live', 'health/ready')) {
            $probe = [uri]::new($ApiUrl, $relative)
            $response = Invoke-RestMethod -Uri $probe -TimeoutSec 10 -MaximumRedirection 0 -NoProxy
            if ($response -ne 'Healthy') { throw "Unexpected status from $relative." }
        }
        Write-Output 'SCM Running and Automatic; HTTPS live/ready Healthy.'
    }
    Stop {
        if ($service -and $service.State -ne 'Stopped') { Stop-Service -Name $serviceName }
        Write-Output 'Test service is stopped or absent.'
    }
    Remove {
        if ($service -and $service.State -ne 'Stopped') { Stop-Service -Name $serviceName }
        if ($rule) { $rule | Remove-NetFirewallRule }
        if ($service) { Remove-Service -Name $serviceName }
        Write-Output 'Managed test service and firewall rule are removed or absent.'
    }
}
