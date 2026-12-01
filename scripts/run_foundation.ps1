$ErrorActionPreference = 'Stop'
$foundationRoot = Split-Path -Parent $PSScriptRoot
$foundationDotnet = Join-Path $foundationRoot 'dev-tools/dotnet/dotnet.exe'
if ($env:MEDIAHUB_DOTNET) { $foundationDotnet = $env:MEDIAHUB_DOTNET }
elseif (-not (Test-Path -LiteralPath $foundationDotnet)) {
    $foundationSdk = Get-Command dotnet -ErrorAction SilentlyContinue
    if (-not $foundationSdk) { throw 'Install the pinned .NET SDK or set MEDIAHUB_DOTNET.' }
    $foundationDotnet = $foundationSdk.Source
}
$foundationAssembly = Join-Path $foundationRoot 'src/MediaHub.Desktop/bin/Release/net10.0/MediaHub.Desktop.dll'
if (-not (Test-Path -LiteralPath $foundationAssembly)) { throw 'Run python scripts/build_foundation.py first.' }
& $foundationDotnet $foundationAssembly
exit $LASTEXITCODE
