# Windows release pipeline

## Build a playtest package

Install the Windows Build Support module for the Unity version in `ProjectSettings/ProjectVersion.txt`. Close any Unity Editor using this checkout, then run the following from `LearningIndieDev` in PowerShell. Use a new output directory for each build.

```powershell
& .\tools\Build-WindowsRelease.ps1 `
  -UnityPath 'F:\Editor\6000.5.5f1\Editor\Unity.exe' `
  -OutputDirectory '.\artifacts\windows-release-001'
```

The script checks the editor version and Git revision, builds the enabled scenes for Windows x64, and creates `GalapagOS-Windows.zip`. The output directory also contains the unpacked player, `build-identity.json`, `build-result.json`, the tester guide and the Unity build log. The archive contains the player, identity, result and tester guide. Unity's optional `DoNotShip` build support files are kept in `build-support` outside the archive.

The release command requires the build inputs to be clean in Git. For a local investigation, pass `-AllowDirty` and keep the resulting `sourceDirty` flag visible when reporting results. The recorded revision then identifies the last commit, and the flag indicates that the build also included local changes. Build outputs must be outside `Assets`, `Packages` and `ProjectSettings`.

## Trace a playtest

The package identity records the build ID, game and Unity versions, source revision, dirty state and data format versions. The player writes a run JSON file under `Application.persistentDataPath/Diagnostics` when a run starts and when a Journey upgrade is applied. The report records the build identity, scenario, seed, species, genome and rules fingerprints, execution settings, and the ordered upgrade loadout. The rules fingerprint includes the simulation fingerprint and active execution settings. Each run uses its own ID. Later updates replace that run's report with the current loadout.

Use `README-PLAYTEST.md` in the package for the smoke route, controls, profile location and log locations. Keep raw crash dumps private because they may contain process memory. A Windows shutdown check should include both Quit to Desktop and the window close button, with a relaunch after each to verify the researcher profile.

## Unity version

The project is pinned to Unity 6000.5.5f1. On the Windows 10 validation machine, a minimal player and the game built with 6000.4.6f1 reproduced a shutdown crash. The equivalent 6000.5.5f1 probe and game candidate exited cleanly in the tested routes. This narrows the issue to the older player and host combination. The exact engine cause and coverage on other machines remain open. The Unity migration also raised the Android minimum SDK from 25 to 26.
