@echo off
setlocal
title Model Lite - Setup
echo ======================================================
echo   Model Lite  -  Revit 2022 / 2023 / 2024 / 2025 / 2026
echo   Created by Ahmed Abdelmoniem and Ahmed Elsayed
echo ======================================================
echo.

set "HERE=%~dp0"
set "FOUND="

if not exist "%HERE%bin" (
  echo [X] The "bin" folder is missing.
  echo     Download the ready package ModelLite.zip from:
  echo     https://github.com/ahmedefarajj-droid/model-lite/releases
  goto :fail
)

for %%V in (2022 2023 2024 2025 2026) do (
  if exist "C:\Program Files\Autodesk\Revit %%V\Revit.exe" (
    echo [+] Revit %%V found
    set "FOUND=1"
  )
)
if not defined FOUND (
  echo [X] No Revit 2022-2026 found in C:\Program Files\Autodesk.
  goto :fail
)
echo.

:waitrevit
tasklist /FI "IMAGENAME eq Revit.exe" 2>nul | find /I "Revit.exe" >nul
if not errorlevel 1 (
  echo [!] Revit is open. Save / Sync your work, CLOSE Revit, then press any key here.
  pause >nul
  goto :waitrevit
)

set "ERR="
for %%V in (2022 2023 2024 2025 2026) do (
  if exist "C:\Program Files\Autodesk\Revit %%V\Revit.exe" call :install %%V
)
if defined ERR goto :fail

echo.
echo [OK] Model Lite installed.
echo      Open Revit - you will find a new tab: "Model Lite".
echo      Hover any button to see what it does.
echo.
pause
exit /b 0

:install
set "V=%~1"
set "ADDINS=%APPDATA%\Autodesk\Revit\Addins\%V%"
set "OUT=%ADDINS%\ModelLite"
if not exist "%HERE%bin\%V%\ModelLite.dll" (
  echo [X] Revit %V%: bin\%V%\ModelLite.dll missing in this package.
  set "ERR=1"
  exit /b 0
)
if not exist "%OUT%" mkdir "%OUT%"
if not exist "%OUT%\icons" mkdir "%OUT%\icons"
if not exist "%OUT%\videos" mkdir "%OUT%\videos"
copy /Y "%HERE%bin\%V%\ModelLite.dll" "%OUT%\ModelLite.dll" >nul
if errorlevel 1 (
  echo [X] Revit %V%: could not replace ModelLite.dll - make sure Revit is closed.
  set "ERR=1"
  exit /b 0
)
copy /Y "%HERE%icons\*.png" "%OUT%\icons\" >nul
if exist "%HERE%videos\*.mp4" copy /Y "%HERE%videos\*.mp4" "%OUT%\videos\" >nul
copy /Y "%HERE%ModelLite.addin" "%ADDINS%\ModelLite.addin" >nul
echo [OK] Revit %V%
exit /b 0

:fail
echo.
echo Setup did not finish. Nothing in your models was changed.
pause
exit /b 1
