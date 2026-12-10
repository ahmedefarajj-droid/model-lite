@echo off
tasklist /FI "IMAGENAME eq Revit.exe" 2>nul | find /I "Revit.exe" >nul
if not errorlevel 1 (
  echo Close Revit first, then run Uninstall again.
  pause
  exit /b 1
)
for %%V in (2022 2023 2024 2025 2026) do (
  del /Q "%APPDATA%\Autodesk\Revit\Addins\%%V\ModelLite.addin" 2>nul
  rmdir /S /Q "%APPDATA%\Autodesk\Revit\Addins\%%V\ModelLite" 2>nul
)
echo Model Lite removed from Revit 2022-2026.
pause
