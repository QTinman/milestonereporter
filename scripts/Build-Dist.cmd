@echo off
rem Builds the tool into dist\XProtectCameraAudit, whatever the PowerShell execution policy is.
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Build-Dist.ps1" %*
exit /b %ERRORLEVEL%
