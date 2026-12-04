@echo off

rem PullAndBuild.bat      builds 64-bit
rem PullAndBuild.bat x86  builds 32-bit (x32 also works)
set BUILD_PLATFORM=x64
if /i "%~1"=="x86" set BUILD_PLATFORM=x86
if /i "%~1"=="x32" set BUILD_PLATFORM=x86

if exist "%PROGRAMFILES%\Git\bin\git.exe" (
	"%PROGRAMFILES%\Git\bin\git.exe" pull origin master
) else (
	"C:\Program Files (x86)\Git\bin\git.exe" pull origin master
)

for /f "usebackq tokens=*" %%i in (`"%PROGRAMFILES(X86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set MSBUILD=%%i

if not defined MSBUILD (
    echo Could not find MSBuild via vswhere. Is Visual Studio installed?
    pause
    exit /b 1
)

"%MSBUILD%" Halloumi.Shuffler.sln /p:Platform=%BUILD_PLATFORM% /p:Configuration=Release /m /nologo
pause
