@echo off
setlocal
set "SCRIPT_DIR=%~dp0"
set "HOOK_DLL=%SCRIPT_DIR%AxureWriteMcp.dll"
if "%AXURE_WRITE_MCP_PORT%"=="" set "AXURE_WRITE_MCP_PORT=41515"

if not exist "%HOOK_DLL%" (
    echo [ERROR] Place AxureWriteMcp.dll next to this launcher.
    pause
    exit /b 1
)

if not defined AXURE_EXE if exist "%ProgramFiles%\Axure\Axure RP 11\Axure RP 11.exe" set "AXURE_EXE=%ProgramFiles%\Axure\Axure RP 11\Axure RP 11.exe"
if not defined AXURE_EXE if exist "%ProgramFiles(x86)%\Axure\Axure RP 11\Axure RP 11.exe" set "AXURE_EXE=%ProgramFiles(x86)%\Axure\Axure RP 11\Axure RP 11.exe"
if not defined AXURE_EXE if exist "%LOCALAPPDATA%\Programs\Axure\Axure RP 11\Axure RP 11.exe" set "AXURE_EXE=%LOCALAPPDATA%\Programs\Axure\Axure RP 11\Axure RP 11.exe"

if "%AXURE_EXE%"=="" (
    echo [ERROR] Could not find "Axure RP 11.exe" in standard directories.
    echo Set AXURE_EXE to the Axure RP 11.exe path and run the launcher again.
    pause
    exit /b 1
)

set "DOTNET_STARTUP_HOOKS=%HOOK_DLL%"
echo Starting Axure RP 11 with Read-Write MCP on http://127.0.0.1:%AXURE_WRITE_MCP_PORT%/mcp ...
start "" "%AXURE_EXE%"
