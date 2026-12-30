@echo off
title GlassIsland
rem Chay tu ban sao tam, vi trinh go se xoa ca tep nay
copy /y "%~dp0uninstall.ps1" "%TEMP%\glassisland-uninstall.ps1" >nul
set "GI=%~dp0"
(powershell -NoProfile -ExecutionPolicy Bypass -File "%TEMP%\glassisland-uninstall.ps1" -Target "%GI:~0,-1%" & del "%TEMP%\glassisland-uninstall.ps1" & echo. & pause & exit)
