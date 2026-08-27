# Local CI stand-in. GitHub Actions installs the SDK and must not skip.
# A machine with the `dotnet` host but no SDK (this laptop) is a named
# SKIP, not a passing test suite.
param()

$ErrorActionPreference = "Continue"
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Output "SKIP: dotnet host is not on PATH. GitHub CI installs 8.0.x and runs the same tests."
    exit 0
}

$sdks = & dotnet --list-sdks 2>$null
if (-not $sdks) {
    Write-Output "SKIP: .NET SDK is not installed (host is on PATH). GitHub CI installs 8.0.x."
    exit 0
}

$ErrorActionPreference = "Stop"
dotnet test tests/NetieSpace.Tests/NetieSpace.Tests.csproj --nologo --verbosity minimal
exit $LASTEXITCODE
