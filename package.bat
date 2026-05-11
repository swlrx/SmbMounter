@echo off
:: SmbMounter - Build + Package Installer
:: Requires: .NET 8 SDK + Inno Setup 6

echo ==========================================
echo    SMB Mounter - Build and Package
echo ==========================================
echo.

:: ── Step 1: Clean + Build ──
echo [1/3] Cleaning old build...
if exist publish rd /s /q publish
if exist bin rd /s /q bin
if exist obj rd /s /q obj
echo Clean done.
echo.

echo [1/3] Publishing application...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if %errorlevel% neq 0 (
    echo [ERROR] Build failed
    pause
    exit /b 1
)
echo Build OK.
echo.

:: Copy icon to publish dir
if exist app.ico (
    copy /Y app.ico publish\app.ico
    echo Copied app.ico to publish\
) else (
    echo [WARN] app.ico not found in current directory
)
echo.

:: ── Step 2: Check Inno Setup ──
echo [2/3] Building installer...

set "ISCC="
if exist "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" (
    set "ISCC=C:\Program Files (x86)\Inno Setup 6\ISCC.exe"
)
if exist "C:\Program Files\Inno Setup 6\ISCC.exe" (
    set "ISCC=C:\Program Files\Inno Setup 6\ISCC.exe"
)

if "%ISCC%"=="" (
    echo.
    echo [INFO] Inno Setup not found.
    echo.
    echo   The EXE is ready: publish\SmbMounter.exe
    echo.
    echo   To build an installer, download Inno Setup 6:
    echo     https://jrsoftware.org/isdl.php
    echo.
    echo   After install, run package.bat again.
    echo.
    goto :done
)

"%ISCC%" setup.iss
if %errorlevel% neq 0 (
    echo [WARN] Installer build failed. EXE is still ready in publish\
    goto :done
)

echo.
echo [3/3] Done!
echo.
dir /b publish\SmbMounter_Setup_*.exe 2>nul
echo.

:done
echo ==========================================
echo    Build complete!
echo    EXE: publish\SmbMounter.exe
echo ==========================================
echo.
pause
