@echo off
if /I not "%USERNAME%"=="WDAGUtilityAccount" exit /b 91
ver > C:\Results\os.txt
certutil -hashfile C:\MediaHub\MediaHub.Desktop.dll SHA256 > C:\Results\host-hash.txt
start "" /wait C:\MediaHub\MediaHub.Desktop.exe --smoke-profile --profile C:\CliProfile --report C:\Results\cli.json
if errorlevel 1 goto failed
start "" /wait C:\MediaHub\MediaHub.Desktop.exe --profile C:\GuiProfile --no-tray --exit-after-startup --report C:\Results\gui.json
if errorlevel 1 goto failed
start "" /wait C:\MediaHub\MediaHub.Desktop.exe --smoke-profile --profile C:\GuiProfile --report C:\Results\reopened.json
if errorlevel 1 goto failed
copy /y C:\GuiProfile\snapshots\*.png C:\Results\ > C:\Results\render-copy.txt
if exist "C:\Program Files\dotnet\dotnet.exe" (echo true> C:\Results\dotnet-installed.txt) else (echo false> C:\Results\dotnet-installed.txt)
echo {"passed":true,"scope":"Clean Windows Sandbox: direct published CLI, native GUI render, clean exit and profile reopen"}> C:\Results\result.json
exit /b 0
:failed
echo {"passed":false,"scope":"Clean Windows Sandbox","error":"Owned application returned failure"}> C:\Results\result.json
exit /b 2
