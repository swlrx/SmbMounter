@echo off
:: SmbMounter - Build + Package Installer
:: Requires: .NET 8 SDK + Inno Setup 6

echo ==========================================
echo    SMB Mounter - Build and Package
echo ==========================================
echo.

:: ── Step 1: Build ──
echo [1/3] Publishing application...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if %errorlevel% neq 0 (
    echo [ERROR] Build failed
    pause
    exit /b 1
)
echo Build OK.
echo.

:: Copy icon to publish dir (for installer and runtime)
copy /Y app.ico publish\app.ico >nul 2>&1
echo Copied app.ico to publish\
echo.

:: ── Step 2: Package installer ──
echo [2/3] Building installer...

:: Check Inno Setup
where iscc >nul 2>&1
if %errorlevel% equ 0 (
    iscc setup.iss
    if %errorlevel% neq 0 (
        echo [WARN] Inno Setup compilation failed. EXE is ready in publish\
        echo        Install Inno Setup 6 to build installer: https://jrsoftware.org/isdl.php
        echo        After install, add ISCC to PATH or run: "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" setup.iss
        goto :done
    )
) else (
    echo [INFO] Inno Setup (ISCC) not found in PATH.
    echo.
    echo   The EXE is ready in: publish\SmbMounter.exe
    echo.
    echo   To build an installer, install Inno Setup 6:
    echo     https://jrsoftware.org/isdl.php
    echo.
    echo   Then run:
    echo     "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" setup.iss
    echo.
    goto :done
)

echo.
echo [3/3] Done!
echo.
echo Installer: publish\SmbMounter_Setup_*.exe
echo.

:: Show file sizes
for %%F in (publish\SmbMounter.exe) do echo App:     %%~zF bytes
for %%F in (publish\SmbMounter_Setup_*.exe) do echo Setup:   %%~zF bytes
echo.

:done
echo ==========================================
echo    Build complete!
echo    EXE: publish\SmbMounter.exe
echo ==========================================
echo.
pause
