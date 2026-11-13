@echo off
chcp 65001 >nul
rem Full BlueMoon import into STARFORGE. Options go through, e.g.: IMPORT_BLUEMOON.bat -Steps extract,import
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Tools\bm_import.ps1" %*
pause
