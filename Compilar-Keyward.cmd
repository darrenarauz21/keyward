@echo off
setlocal
title Compilar Keyward

rem Lanzador de la compilacion. El progreso se ve en esta ventana y queda
rem tambien en build-log.txt, junto a este archivo.
rem
rem Se pueden pasar argumentos de build.ps1, por ejemplo:
rem   Compilar-Keyward.cmd -SkipTests
rem   Compilar-Keyward.cmd -ReadyToRun

cd /d "%~dp0"

rem Si dotnet no esta en PATH, se busca la instalacion por usuario.
where dotnet >nul 2>&1
if errorlevel 1 (
    if exist "%USERPROFILE%\.dotnet\dotnet.exe" set "PATH=%USERPROFILE%\.dotnet;%PATH%"
)

set "PATH=%USERPROFILE%\.dotnet\tools;%PATH%"

where dotnet >nul 2>&1
if errorlevel 1 (
    echo No se encontro dotnet. Instala el SDK de .NET 10 y vuelve a ejecutar.
    echo.
    pause
    exit /b 1
)

powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build\run-build.ps1" -LogPath "%~dp0build-log.txt" %*
set "RESULT=%ERRORLEVEL%"

echo.
if "%RESULT%"=="0" (
    echo Compilacion terminada correctamente.
) else (
    echo La compilacion fallo con codigo %RESULT%. Revisa el registro.
)

echo.
pause
endlocal
exit /b %RESULT%
