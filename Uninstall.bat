@echo off
for %%V in (2022 2023 2024 2025 2026) do (
  del /Q "%APPDATA%\Autodesk\Revit\Addins\%%V\ModelLite.addin" 2>nul
  rmdir /S /Q "%APPDATA%\Autodesk\Revit\Addins\%%V\ModelLite" 2>nul
)
echo Model Lite removed. If Revit is open, it disappears the next time you open Revit.
pause
