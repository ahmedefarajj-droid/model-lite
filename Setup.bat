@echo off
setlocal
title Model Lite - Setup
set "AUTO="
if /i "%~1"=="/auto" set "AUTO=1"

echo ======================================================
echo   Model Lite  -  Revit 2022 / 2023 / 2024 / 2025 / 2026
echo   Created by Ahmed Abdelmoniem and Ahmed Elsayed
echo ======================================================
echo.

set "HERE=%~dp0"
set "VER="
if exist "%HERE%version.txt" set /p VER=<"%HERE%version.txt"
if not defined VER set "VER=dev"

if not exist "%HERE%bin" (
  echo [X] The "bin" folder is missing.
  echo     Download ModelLite.zip from:
  echo     https://github.com/ahmedefarajj-droid/model-lite/releases/latest
  goto :fail
)

rem Files downloaded from the internet are blocked by Windows, and Revit refuses to load a blocked DLL.
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%HERE%' -Recurse | Unblock-File" >nul 2>&1

set "FOUND="
set "ERR="
for %%V in (2022 2023 2024 2025 2026) do (
  if exist "C:\Program Files\Autodesk\Revit %%V\Revit.exe" (
    set "FOUND=1"
    call :install %%V
  )
)
if not defined FOUND (
  echo [X] No Revit 2022-2026 found in C:\Program Files\Autodesk.
  goto :fail
)
if defined ERR goto :fail

echo.
echo [OK] Model Lite %VER% installed.
tasklist /FI "IMAGENAME eq Revit.exe" 2>nul | find /I "Revit.exe" >nul
if not errorlevel 1 (
  echo      Revit is open: keep working. The new version loads the next time you open Revit.
) else (
  echo      Open Revit - you will find the "Model Lite" tab.
)
echo.
if not defined AUTO pause
exit /b 0

:install
set "V=%~1"
set "ADDINS=%APPDATA%\Autodesk\Revit\Addins\%V%"
set "ROOT=%ADDINS%\ModelLite"
set "OUT=%ROOT%\%VER%"
if not exist "%HERE%bin\%V%\ModelLite.dll" (
  echo [X] Revit %V%: bin\%V%\ModelLite.dll missing in this package.
  set "ERR=1"
  exit /b 0
)
rem Each version goes to its own folder, so a version Revit has loaded right now is never overwritten.
if not exist "%OUT%\icons" mkdir "%OUT%\icons"
if not exist "%OUT%\videos" mkdir "%OUT%\videos"
copy /Y "%HERE%bin\%V%\ModelLite.dll" "%OUT%\ModelLite.dll" >nul
if errorlevel 1 (
  echo [X] Revit %V%: could not copy ModelLite.dll
  set "ERR=1"
  exit /b 0
)
copy /Y "%HERE%icons\*.png" "%OUT%\icons\" >nul
if exist "%HERE%videos\*.mp4" copy /Y "%HERE%videos\*.mp4" "%OUT%\videos\" >nul
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-ChildItem -LiteralPath '%OUT%' -Recurse | Unblock-File" >nul 2>&1

rem Point Revit to the new version (read only when Revit starts).
(
  echo ^<?xml version="1.0" encoding="utf-8"?^>
  echo ^<RevitAddIns^>
  echo   ^<AddIn Type="Application"^>
  echo     ^<Name^>Model Lite^</Name^>
  echo     ^<Assembly^>ModelLite\%VER%\ModelLite.dll^</Assembly^>
  echo     ^<AddInId^>6F1C2A7E-3B4D-4E8A-9C21-5D7E8F90A1B3^</AddInId^>
  echo     ^<FullClassName^>ModelLite.App^</FullClassName^>
  echo     ^<VendorId^>AELS^</VendorId^>
  echo     ^<VendorDescription^>Created by Ahmed Abdelmoniem and Ahmed Elsayed^</VendorDescription^>
  echo   ^</AddIn^>
  echo ^</RevitAddIns^>
) > "%ADDINS%\ModelLite.addin"

rem Clean older versions. One that Revit is using now is skipped and removed next time.
for /d %%D in ("%ROOT%\*") do (
  if /i not "%%~nxD"=="%VER%" rmdir /S /Q "%%D" 2>nul
)
if exist "%ROOT%\ModelLite.dll" del /Q "%ROOT%\ModelLite.dll" 2>nul
echo [OK] Revit %V%
exit /b 0

:fail
echo.
echo Setup did not finish. Nothing in your models was changed.
if not defined AUTO pause
exit /b 1
