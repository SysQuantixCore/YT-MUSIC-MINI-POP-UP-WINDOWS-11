@echo off
title Compilador - YT Music Mini (.NET 8.0)
color 0A

echo ========================================================
echo   COMPILANDO YT MUSIC MINI PLAYER (.NET 8.0 - WIN11)
echo ========================================================
echo.

dotnet --version >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERRO] SDK do .NET 8.0 nao encontrado!
    echo Instale o .NET 8.0 SDK antes de continuar.
    pause
    exit /b 1
)

echo [1/3] Limpando builds anteriores...
if exist "bin" rmdir /s /q "bin"
if exist "obj" rmdir /s /q "obj"
if exist "Release_App" rmdir /s /q "Release_App"

echo [2/3] Restaurando pacotes NuGet (WebView2)...
dotnet restore
if %errorlevel% neq 0 (
    echo [ERRO] Falha ao restaurar pacotes.
    pause
    exit /b 1
)

echo [3/3] Publicando executavel leve (Release x64)...
dotnet publish -c Release -r win-x64 -o Release_App /p:DebugType=None /p:DebugSymbols=false

if %errorlevel% neq 0 (
    echo [ERRO] Falha na compilacao.
    pause
    exit /b 1
)

echo.
echo ========================================================
echo   SUCESSO! Executavel gerado em: Release_App\YTMusicPopup.exe
echo ========================================================
echo.
pause
