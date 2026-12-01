param([switch]$SystemProbe)
$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'WDAGUtilityAccount' -and -not ($SystemProbe -and [System.Security.Principal.WindowsIdentity]::GetCurrent().IsSystem)) { throw 'Only run inside disposable Windows Sandbox' }
$result = @{ passed=$false; scope='Clean Windows Sandbox: real per-user install22, update23, native GUI startup/reopen, Media/profile preservation and uninstall'; versions=@() }
if ($SystemProbe) { $result.scope += '. SYSTEM service session, not interactive user desktop. Per-user interaction must be qualified separately on host.' }
function Invoke-Owned([string]$exe,[string[]]$arguments) {
    $owned = Start-Process -FilePath $exe -ArgumentList $arguments -WindowStyle Hidden -PassThru
    if (-not $owned.WaitForExit(90000)) { throw ('Owned process timeout: ' + $exe) }
    if ($owned.ExitCode -ne 0) { throw ('Owned process failed: ' + $exe + ' code=' + $owned.ExitCode) }
}
try {
    $install = 'C:\Apps\MediaHub'
    $profile = 'C:\Profile'
    New-Item -ItemType Directory -Force -Path $profile | Out-Null
    Copy-Item -LiteralPath 'C:\MediaHubInput\profile.db' -Destination "$profile\profile.db"
    Invoke-Owned 'C:\MediaHubInput\MediaHub-2026.4.9.22-win-x64-setup.exe' @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/DIR=C:\Apps\MediaHub','/LOG=C:\Results\install22.log')
    New-Item -ItemType Directory -Force -Path "$install\Media\Keep", "$profile\covers", "$profile\subtitles" | Out-Null
    'owned media sentinel' | Set-Content -LiteralPath "$install\Media\Keep\keep.txt" -Encoding UTF8
    'owned cover sentinel' | Set-Content -LiteralPath "$profile\covers\keep.txt" -Encoding UTF8
    'owned subtitle sentinel' | Set-Content -LiteralPath "$profile\subtitles\keep.srt" -Encoding UTF8
    $before = @{}; foreach ($f in @("$install\Media\Keep\keep.txt","$profile\covers\keep.txt","$profile\subtitles\keep.srt")) { $before[$f]=(Get-FileHash -LiteralPath $f).Hash }
    Invoke-Owned "$install\MediaHub.Desktop.exe" @('--smoke-profile','--profile','C:\Profile','--report','C:\Results\installed22.json')
    Invoke-Owned 'C:\MediaHubInput\MediaHub-2026.4.9.23-win-x64-setup.exe' @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/DIR=C:\Apps\MediaHub','/LOG=C:\Results\update23.log')
    foreach ($f in $before.Keys) { if ((Get-FileHash -LiteralPath $f).Hash -ne $before[$f]) { throw ('Data changed: '+$f) } }
    $lease=New-Object System.Threading.Mutex($false,'Local\MediaHub.Desktop.Runtime')
    try {
        $blocked=Start-Process -FilePath 'C:\MediaHubInput\MediaHub-2026.4.9.23-win-x64-setup.exe' -ArgumentList @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/DIR=C:\Apps\MediaHub','/LOG=C:\Results\blocked.log') -WindowStyle Hidden -PassThru
        if (-not $blocked.WaitForExit(30000) -or $blocked.ExitCode -eq 0) { throw 'Setup did not refuse the running-app mutex' }
        $result.runningAppBlocked=$true; $result.blockedExitCode=$blocked.ExitCode
    } finally { $lease.Dispose() }
    Invoke-Owned "$install\MediaHub.Desktop.exe" @('--profile','C:\Profile','--no-tray','--exit-after-startup','--report','C:\Results\gui23.json')
    Invoke-Owned "$install\MediaHub.Desktop.exe" @('--smoke-profile','--profile','C:\Profile','--report','C:\Results\reopened23.json')
    foreach ($entry in @(@('installed22','2026.4.9.22'),@('gui23','2026.4.9.23'),@('reopened23','2026.4.9.23'))) {
        $report=Get-Content -LiteralPath ('C:\Results\'+$entry[0]+'.json') -Raw | ConvertFrom-Json
        if (-not $report.passed -or $report.version -ne $entry[1] -or $report.recoveredUnclean) { throw ('Invalid smoke: '+$entry[0]) }
    }
    $result.hostSha256=(Get-FileHash -LiteralPath "$install\MediaHub.Desktop.dll").Hash.ToLowerInvariant()
    $result.manifestSha256=(Get-FileHash -LiteralPath "$install\publish-manifest.json").Hash.ToLowerInvariant()
    Copy-Item -LiteralPath "$profile\profile.db" -Destination 'C:\Results\preserved-profile.db'
    Get-ChildItem -LiteralPath "$profile\snapshots" -Filter '*.png' -ErrorAction SilentlyContinue | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination 'C:\Results' }
    Invoke-Owned "$install\unins000.exe" @('/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/LOG=C:\Results\uninstall.log')
    foreach ($f in $before.Keys) { if ((Get-FileHash -LiteralPath $f).Hash -ne $before[$f]) { throw ('Data removed by uninstall: '+$f) } }
    if (Test-Path -LiteralPath "$install\MediaHub.Desktop.exe") { throw 'Uninstall left the owned executable' }
    $result.preservedMedia=$true; $result.preservedProfile=$true; $result.uninstallPreservedData=$true
    $result.dotnetInstalled=Test-Path -LiteralPath 'C:\Program Files\dotnet\dotnet.exe'
    $result.os=(Get-CimInstance Win32_OperatingSystem | Select-Object Caption,Version,BuildNumber)
    $result.passed=$true
} catch { $result.error=$_.Exception.Message }
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath 'C:\Results\result.json' -Encoding UTF8
