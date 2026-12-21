# GalapagOS Windows playtest

## Start the build

1. Extract the entire archive to a writable folder. Keep the player executable, its data folder and the other files together.
2. Run player/GalapagOS.exe. Create a researcher on the Main Menu, then select Continue.
3. Open Start, then Expedition Planner. Choose Forest Edge and Rabbit. Leave both test injections off and select Launch Expedition.
4. On the Living Woodland map, choose Creek Bend and a starting Mutation. Use the on-screen pause and speed controls to watch the simulation. At the phase break, choose a Mutation to continue.
5. Select End Run and confirm, then Return to Desktop. Use Main Menu Quit and Quit to Desktop. Relaunch and check that the researcher is still selected. Also test closing the Windows window with X.

## Controls

Use the mouse to select desktop apps, map nodes, choices and confirmation buttons. The simulation toolbar provides pause, speed, map, field notes and end controls. Follow the on-screen labels for each step.

## Build and run identity

The archive includes build-identity.json and build-result.json. A run writes its identity, scenario, seed, species, ordered upgrades and ruleset fingerprint to the Diagnostics folder under the player data directory. Send the matching run JSON with feedback. Local test builds may show sourceDirty as true and should be identified as such.

## Logs and saved data

On Windows, open %USERPROFILE%\AppData\LocalLow\DefaultCompany\LearningIndieDev. Player.log and Player-prev.log are the current and previous player logs when available. Diagnostics contains run JSON files. Researcher profiles are stored by Unity in the current user's registry under HKEY_CURRENT_USER\Software\DefaultCompany\LearningIndieDev.

Unity crash reports may appear under %TEMP%\DefaultCompany\LearningIndieDev\Crashes. Windows may also write dumps under %LOCALAPPDATA%\CrashDumps when local dumps are enabled. Crash dumps can contain memory from the process. Share them privately only when requested.

## Known issues and feedback

Windows shutdown was tested on one Windows 10 machine. Report any crash, unexpected exit, or missing profile after relaunch. Other Windows configurations and graphics drivers still need coverage.

Send the build identity, matching run JSON, Player.log, steps to reproduce, and what you expected to the playtest organizer. Include the scenario and seed if the run JSON is unavailable. Review logs for personal information before sharing.
