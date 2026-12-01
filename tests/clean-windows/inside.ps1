$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount') { throw 'This smoke runs only inside Windows Sandbox' }
$smokeResult = @{ passed = $false; scope = 'Clean Windows Sandbox: published CLI and native GUI startup, render, clean exit and profile reopen' }
try {
    $app = 'C:\MediaHub\MediaHub.Desktop.exe'
    function Invoke-Smoke([string[]]$smokeArgs) {
        $ownedProcess = Start-Process -FilePath $app -ArgumentList $smokeArgs -PassThru
        if (-not $ownedProcess.WaitForExit(30000)) { throw 'Owned smoke app startup timeout' }
        if ($ownedProcess.ExitCode -ne 0) { throw ('Smoke app exit code: ' + $ownedProcess.ExitCode) }
    }
    Invoke-Smoke @('--smoke-profile','--profile','C:\CliProfile','--report','C:\Results\cli.json')
    Invoke-Smoke @('--profile','C:\GuiProfile','--no-tray','--exit-after-startup','--report','C:\Results\gui.json')
    Invoke-Smoke @('--smoke-profile','--profile','C:\GuiProfile','--report','C:\Results\reopened.json')
    $cli = Get-Content -LiteralPath 'C:\Results\cli.json' -Raw | ConvertFrom-Json
    $gui = Get-Content -LiteralPath 'C:\Results\gui.json' -Raw | ConvertFrom-Json
    $reopened = Get-Content -LiteralPath 'C:\Results\reopened.json' -Raw | ConvertFrom-Json
    if (-not ($cli.passed -and $gui.passed -and $reopened.passed) -or $reopened.recoveredUnclean) { throw 'Smoke report failed' }
    if ($gui.runtimeDirectory.TrimEnd('\') -ne 'C:\MediaHub') { throw 'Unexpected external runtime' }
    $os = Get-CimInstance Win32_OperatingSystem
    $smokeResult.os = @{ caption = $os.Caption; version = $os.Version; build = $os.BuildNumber }
    $smokeResult.dotnetInstalled = Test-Path -LiteralPath 'C:\Program Files\dotnet\dotnet.exe'
    $smokeResult.version = $gui.version
    $smokeResult.hostSha256 = (Get-FileHash -LiteralPath 'C:\MediaHub\MediaHub.Desktop.dll' -Algorithm SHA256).Hash.ToLowerInvariant()
    $smokeResult.manifestSha256 = (Get-FileHash -LiteralPath 'C:\MediaHub\publish-manifest.json' -Algorithm SHA256).Hash.ToLowerInvariant()
    Get-ChildItem -LiteralPath 'C:\GuiProfile\snapshots' -Filter '*.png' | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination 'C:\Results' }
    $smokeResult.passed = $true
} catch { $smokeResult.error = $_.Exception.Message }
$smokeResult | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath 'C:\Results\result.json' -Encoding UTF8
