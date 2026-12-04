@echo off

rem deploy.bat      builds and deploys the 64-bit version to %LOCALAPPDATA%\Halloumi\Shuffler64
rem deploy.bat x86  builds and deploys the 32-bit version to %LOCALAPPDATA%\Halloumi\Shuffler (x32 also works)
set BUILD_PLATFORM=x64
set DEPLOY_DIR=%LOCALAPPDATA%\Halloumi\Shuffler64
if /i "%~1"=="x86" set BUILD_PLATFORM=x86
if /i "%~1"=="x32" set BUILD_PLATFORM=x86
if "%BUILD_PLATFORM%"=="x86" set DEPLOY_DIR=%LOCALAPPDATA%\Halloumi\Shuffler

for /f "usebackq tokens=*" %%i in (`"%PROGRAMFILES(X86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set MSBUILD=%%i

if not defined MSBUILD (
    echo Could not find MSBuild via vswhere. Is Visual Studio installed?
    pause
    exit /b 1
)

"%MSBUILD%" Halloumi.Shuffler.sln /p:Platform=%BUILD_PLATFORM% /p:Configuration=Release /m /nologo
if %errorlevel% neq 0 (
    echo Build failed.
    pause
    exit /b %errorlevel%
)

if not exist "%DEPLOY_DIR%" mkdir "%DEPLOY_DIR%"
robocopy "Halloumi.Shuffler\bin\%BUILD_PLATFORM%\Release\net48" "%DEPLOY_DIR%" /E /IS /IT /NFL /NDL /NJH /NJS

echo Deploy complete (%BUILD_PLATFORM%): %DEPLOY_DIR%
pause
