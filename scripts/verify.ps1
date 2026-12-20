param(
    [string]$Dotnet = 'dotnet',
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$solution = Join-Path $PSScriptRoot '..\SalesManagement.sln'

& $Dotnet restore $solution
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $Dotnet build $solution --configuration $Configuration --no-restore
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& $Dotnet test $solution --configuration $Configuration --no-build --no-restore
exit $LASTEXITCODE
