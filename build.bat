@echo off
:: SMB Mounter - Build Script (ASCII only, no Chinese)

echo ==========================================
echo    SMB Mounter - Build
echo ==========================================
echo.

:: Check dotnet SDK
where dotnet >nul 2>&1
if %errorlevel% neq 0 (
    echo [ERROR] .NET SDK not found!
    echo.
    echo Please install .NET 8 SDK first:
    echo   https://dotnet.microsoft.com/download/dotnet/8.0
    echo.
    echo Or run: winget install Microsoft.DotNet.SDK.8
    echo.
    pause
    exit /b 1
)

:: Show SDK version
echo [INFO] .NET SDK found:
dotnet --version
echo.

:: Restore
echo [1/3] Restoring NuGet packages...
dotnet restore --runtime win-x64
if %errorlevel% neq 0 (
    echo [ERROR] Restore failed
    pause
    exit /b 1
)

:: Build
echo.
echo [2/3] Building...
dotnet build -c Release --runtime win-x64
if %errorlevel% neq 0 (
    echo [ERROR] Build failed
    pause
    exit /b 1
)

:: Publish single file
echo.
echo [3/3] Publishing single-file executable...
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
if %errorlevel% neq 0 (
    echo [ERROR] Publish failed
    pause
    exit /b 1
)

echo.
echo ==========================================
echo    BUILD SUCCESS!
echo ==========================================
echo.
echo Output: publish\SmbMounter.exe
echo.

:: Show file size
for %%F in (publish\SmbMounter.exe) do (
    echo Size: %%~zF bytes
)
echo.

choice /c yn /n /m "Run now? [Y/N]: "
if errorlevel 2 goto :end

echo Starting SMB Mounter...
start "" "publish\SmbMounter.exe"

:end
echo.
pause
