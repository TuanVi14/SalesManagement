#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^[a-zA-Z0-9.-]+(?:\\[a-zA-Z0-9_]+|,[0-9]{1,5})?$')]
    [string]$SqlServer,

    [Parameter(Mandatory)]
    [ValidatePattern('^SalesManagement_T04_T05_[0-9]{14}$')]
    [string]$FixtureDatabase,

    [string]$PublishDirectory = (Join-Path $PSScriptRoot '../artifacts/publish/api')
)

$ErrorActionPreference = 'Stop'

if (-not $IsWindows -or [System.Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne 'X64') {
    throw 'The T05 deployment probe requires Windows x64.'
}

$publish = (Get-Item -LiteralPath $PublishDirectory).FullName
$api = Join-Path $publish 'SalesManagement.Api.exe'
foreach ($file in @($api, (Join-Path $publish 'SalesManagement.Api.runtimeconfig.json'),
        (Join-Path $publish 'appsettings.Deployment.json'), (Join-Path $publish 'Microsoft.Extensions.Hosting.WindowsServices.dll'))) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) {
        throw "Incomplete API publish. Missing $([IO.Path]::GetFileName($file))."
    }
}

$dotnet = (Get-Command dotnet.exe -CommandType Application).Source
$runtimes = & $dotnet --list-runtimes --arch x64
if ($LASTEXITCODE -ne 0 -or -not ($runtimes -match '^Microsoft\.AspNetCore\.App 10\.0\.\d+ ')) {
    throw 'ASP.NET Core Runtime 10 x64 is required.'
}
$curl = (Get-Command curl.exe -CommandType Application).Source

$process = $null
$rsa = $null
$certificate = $null
$temporaryFolder = [IO.Directory]::CreateTempSubdirectory('salesmanagement-t05-https-')
$pfx = Join-Path $temporaryFolder.FullName 'fixture.pfx'
$ca = Join-Path $temporaryFolder.FullName 'fixture.pem'
$config = Join-Path $temporaryFolder.FullName 'api.json'

try {
    $password = [guid]::NewGuid().ToString('N')
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    $request = [System.Security.Cryptography.X509Certificates.CertificateRequest]::new(
        'CN=localhost', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256,
        [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $san = [System.Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
    $san.AddDnsName('localhost')
    $request.CertificateExtensions.Add($san.Build())
    $now = [DateTimeOffset]::UtcNow
    $certificate = $request.CreateSelfSigned($now.AddMinutes(-2), $now.AddMinutes(30))
    [IO.File]::WriteAllBytes($pfx, $certificate.Export(
        [System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $password))
    [IO.File]::WriteAllText($ca, $certificate.ExportCertificatePem())

    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try {
        $listener.Start()
        $port = $listener.LocalEndpoint.Port
    } finally {
        $listener.Stop()
    }
    $baseUrl = "https://localhost:$port"
    @{
        AllowedHosts = 'localhost'
        Kestrel = @{
            Endpoints = @{ Lan = @{ Url = "https://127.0.0.1:$port" } }
            Certificates = @{ Default = @{ Path = $pfx; Password = $password } }
        }
        ConnectionStrings = @{
            SalesManagement = "Server=$SqlServer;Database=$FixtureDatabase;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
        }
        Auth = @{ SigningKeyBase64 = [Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $config -Encoding utf8

    $startInfo = [Diagnostics.ProcessStartInfo]::new($api)
    $startInfo.WorkingDirectory = $publish
    $startInfo.UseShellExecute = $false
    $startInfo.CreateNoWindow = $true
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    foreach ($key in @($startInfo.Environment.Keys -match '^(ASPNETCORE_|Kestrel(__|:)|ConnectionStrings(__|:)|Auth(__|:)|URLS$)')) {
        $null = $startInfo.Environment.Remove($key)
    }
    foreach ($argument in @('--environment', 'Deployment', '--DeploymentConfig', $config)) {
        $startInfo.ArgumentList.Add($argument)
    }
    $process = [Diagnostics.Process]::Start($startInfo)
    # Drain output without forwarding potentially sensitive startup details.
    $stdout = $process.StandardOutput.BaseStream.CopyToAsync([IO.Stream]::Null)
    $stderr = $process.StandardError.BaseStream.CopyToAsync([IO.Stream]::Null)

    $curlOptions = @('--disable', '--noproxy', '*', '--silent', '--fail', '--resolve', "localhost:${port}:127.0.0.1")
    $live = $null
    foreach ($attempt in 1..12) {
        if ($process.HasExited) { throw "Published API exited during startup (exit $($process.ExitCode))." }
        $live = & $curl @curlOptions --cacert $ca --max-time 2 "$baseUrl/health/live"
        if ($LASTEXITCODE -eq 0) { break }
        Start-Sleep -Milliseconds 400
    }
    if ($live -ne 'Healthy') { throw 'HTTPS liveness failed.' }
    Write-Output 'PASS Published API HTTPS liveness'

    $ready = & $curl @curlOptions --cacert $ca --max-time 8 "$baseUrl/health/ready"
    if ($LASTEXITCODE -ne 0 -or $ready -ne 'Healthy') { throw 'HTTPS readiness failed for the isolated SQL fixture.' }
    Write-Output 'PASS Published API HTTPS readiness'

    & $curl @curlOptions --max-time 3 "$baseUrl/health/live" | Out-Null
    if ($LASTEXITCODE -ne 60) { throw 'Default client did not report rejection of the untrusted certificate.' }
    Write-Output 'PASS Windows default trust rejects the temporary certificate'

    & $curl @curlOptions --cacert $ca --resolve "wrong-host.invalid:${port}:127.0.0.1" --max-time 3 `
        "https://wrong-host.invalid:$port/health/live" | Out-Null
    if ($LASTEXITCODE -ne 60) { throw 'Client did not report rejection of a certificate name mismatch.' }
    Write-Output 'PASS HTTPS client rejects a hostname outside the SAN'
} finally {
    try {
        if ($process) {
            if (-not $process.HasExited) {
                $process.Kill()
                $process.WaitForExit()
            }
            $process.Dispose()
        }
    } finally {
        if ($certificate) { $certificate.Dispose() }
        if ($rsa) { $rsa.Dispose() }
        foreach ($path in @($config, $pfx, $ca)) {
            if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
        }
        # Non-recursive: this invocation owns only the named fixture files.
        $temporaryFolder.Delete()
    }
}
