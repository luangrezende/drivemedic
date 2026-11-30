@echo off
rem Builds the app and the CLI; only if the build succeeds, closes the running copy and opens the new one.
rem Builds into build-temp\run because the running app locks its DLLs, then copies to artifacts\app.
setlocal
cd /d "%~dp0"
rem No trailing backslash: "...\run\" makes robocopy read \" as an escaped quote.
set "STAGE=%~dp0build-temp\run"
set "APP=%~dp0artifacts\app"

echo Building...
for %%P in (DriveMedic.Desktop DriveMedic.Cli) do (
  dotnet build src\%%P\%%P.csproj -c Release -nologo -v quiet "-p:OutDir=%STAGE%\\"
  if errorlevel 1 (
    echo.
    echo Building %%P failed. See the errors above. The running copy was left open.
    pause
    exit /b 1
  )
)

rem Full path: with Git on PATH, "find" may be the Unix find.
tasklist /FI "IMAGENAME eq DriveMedic.exe" 2>nul | "%SystemRoot%\System32\find.exe" /I "DriveMedic.exe" >nul
if not errorlevel 1 (
  echo Closing the running DriveMedic...
  taskkill /IM DriveMedic.exe /F >nul
  ping -n 3 127.0.0.1 >nul
)

echo Copying the new build...
robocopy "%STAGE%" "%APP%" /E /R:3 /W:1 /NFL /NDL /NJH /NJS /NP
if errorlevel 8 (
  echo.
  echo Could not copy to %APP%. See the robocopy error line above.
  pause
  exit /b 1
)

echo Opening DriveMedic...
start "" "%APP%\DriveMedic.exe"
endlocal
