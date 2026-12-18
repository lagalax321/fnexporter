@echo off
REM Double-clique pour compiler FNExporter.exe (necessite Git et le .NET SDK 8+)
where git >nul 2>nul || (echo Installe Git : https://git-scm.com & pause & exit /b 1)
where dotnet >nul 2>nul || (echo Installe le .NET SDK 8 : https://dotnet.microsoft.com/download & pause & exit /b 1)
cd /d "%~dp0"
if not exist "..\CUE4Parse" git clone --recursive https://github.com/FabianFG/CUE4Parse ..\CUE4Parse
dotnet publish -c Release -o dist
echo.
echo Termine : dist\FNExporter.exe
pause
