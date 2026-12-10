# Model Lite

Revit add-in for opening and working with heavy, link-heavy models faster.
Works with Revit 2022, 2023, 2024, 2025 and 2026.

Created by Ahmed Abdelmoniem and Ahmed Elsayed.

## Install

1. Download `ModelLite.zip` from [Releases](../../releases/latest).
2. Unzip it and double-click `Setup.bat`.
3. Open Revit. You will find a new tab: **Model Lite**.

To update later, press **Update** on the Model Lite tab. To remove, run `Uninstall.bat`.

## Buttons

**Before opening**

| Button | What it does |
|---|---|
| Links Report | Lists every link of a model without opening it: Revit version, size, status, duplicates. Read only. |
| Unload Links | Non-workshared: makes a `_Lite.rvt` copy with chosen links unloaded (original not touched). Workshared: unloads the chosen links for you only (Unload for me) in your local. |
| Light Open | Opens a workshared model with only the worksets you need. Reuses your existing local. The central is not modified. |
| Reopen Last | Reopens your last Light Open with the same worksets. |

**While working**

| Button | What it does |
|---|---|
| Workset Explorer | Shows what each workset contains. Saved on your PC so Light Open can show it before opening. |
| Workset Check | Shows whether each link sits on its own workset. |
| Open View Lite | Opens a view with chosen links hidden before it is drawn (temporary). |
| 3D Box | 3D of the current plan's area (this level to the next) or of the selection, with the section box set first. |
| Lite View | Temporarily hides links in the active view. Press again to show them. |
| Links Panel | Unload for me / reload links. Teammates are not affected. |

**Families**

| Button | What it does |
|---|---|
| Family CAD Finder | Lists families with CAD inside them, heaviest first. Tick families and press Remove CAD: each one is backed up with its CAD, then the CAD is removed and the light family is loaded back. Changes the model. |
| Restore Family CAD | Loads the backed-up families back with their CAD. |

Hover any button in Revit for a short explanation and video. A full overview video is attached to each release.

## Safety

- Only Family CAD Finder > Remove CAD changes the model, after a preview and a confirmation, with a backup of every family. Nothing is synced by the tool.
- Temporary hide is never saved or synced.
- Unload Links writes only to a new copy (non-workshared) or to your own local (workshared, Unload for me - never synced by the tool).

## Build (for maintainers)

```
dotnet build ModelLite.csproj -c Release -p:RevitVersion=2024
```

Every push to `main` builds all Revit versions with GitHub Actions and publishes a release
named after the version in `src/AssemblyInfo.cs`. To ship a new version: raise that version,
write the notes in `CHANGELOG_LATEST.md`, and push.
