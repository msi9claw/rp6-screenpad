@echo off
cd /d "%~dp0"
RP6Pad.exe --screen auto
if errorlevel 1 pause
