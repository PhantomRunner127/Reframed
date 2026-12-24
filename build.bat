@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0publish.ps1"
if errorlevel 1 (
    echo Build failed.
) else (
    echo Done. Output is in "%~dp0dist"
)
pause
