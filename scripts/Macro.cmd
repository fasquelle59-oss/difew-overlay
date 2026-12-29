@echo off
if "%~3"=="" (
    echo Usage: Macro.cmd profil.json tours resultat.json [graine [secondes_par_tour]]
    exit /b 2
)
set "DIFEW_BINARY=%~dp0DifewOverlay.exe"
if not exist "%DIFEW_BINARY%" set "DIFEW_BINARY=%~dp0..\publication\DifewOverlay-win-x64\DifewOverlay.exe"
if not "%~5"=="" (
    start "" /wait "%DIFEW_BINARY%" --macro "%~f1" "%~2" "%~f3" "%~4" "%~5"
) else if not "%~4"=="" (
    start "" /wait "%DIFEW_BINARY%" --macro "%~f1" "%~2" "%~f3" "%~4"
) else (
    start "" /wait "%DIFEW_BINARY%" --macro "%~f1" "%~2" "%~f3"
)
exit /b %errorlevel%
