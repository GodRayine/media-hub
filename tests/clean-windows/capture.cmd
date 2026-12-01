@echo off
whoami > C:\Results\guest-user.txt 2>&1
dir C:\MediaHubTest > C:\Results\guest-input.txt 2>&1
powershell.exe -NoProfile -File C:\MediaHubTest\inside.ps1 > C:\Results\guest-run.log 2>&1
echo %errorlevel% > C:\Results\guest-exit.txt
