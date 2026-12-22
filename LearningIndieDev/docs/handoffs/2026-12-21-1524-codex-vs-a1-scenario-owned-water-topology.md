# VS-A1 scenario-owned water topology

[Working state](../WORKING_STATE.md) | Status: in-progress

- Handoff schema: 1
- Handoff ID: 2026-12-21-1524-codex-vs-a1-scenario-owned-water-topology
- Owner: Codex
- Branch: BevBranch
- Baseline commit: c6a19d86
- Date: 2026-12-21
- Supersedes: none

## Summary

[VS-A1](https://trello.com/c/wsmjVY20) records the user's selection of
scenario-owned wrapping and bounded island maps. Existing shoreline detection
and water transition sampling now honor the scenario's wrapping setting at
screen edges. A bounded irregular island was checked through the Main Menu.

## Changes

- Record the durable topology decision in `PROJECT_CONTEXT.md` and the current
  verification state in `WORKING_STATE.md`.
- Detect shore water across a wrapped screen edge, including gaps in shaped
  land. Land movement through water remains blocked.
- Sample water transition masks across wrapped screen edges. Bounded maps
  continue to extend their local edge samples.
- Add tests for both axes, bounded and wrapped maps, water tiles and land
  gaps, checkpoint replay, and a bounded island launch.

## Decisions and assumptions

- Each scenario owns its wrapping setting. Island map presets for WTR-01 must
  be bounded. Ponds and lakes block land movement. Rivers may connect across
  opposite edges when the scenario wraps and a valid water connection exists.
- Land seams in shaped maps connect only the same landmass. Existing scenario
  defaults and explicit diagnostic overrides remain available. Replay data
  retains the original topology and generation inputs.

## Validation

- The full clean EditMode run passed 925 tests with 0 failures and 1 skipped
  out of 926. [Results](../../artifacts/unity-tests-20261221-153716/EditMode-results.xml)
- Shoreline and checkpoint regression passed 8/8. [Results](../../artifacts/unity-tests-20261221-153050/EditMode-results.xml)
- Terrain resolver tests passed 15/15. [Results](../../artifacts/unity-tests-20261221-153558/EditMode-results.xml)
- The bounded island Main Menu route passed 1/1 in graphical PlayMode at
  1920×1080. The capture was inspected. [Results](../../artifacts/visual-evidence-20261221-153617/PlayMode-results.xml)
  · [Island capture](../../artifacts/visual-evidence-20261221-153617/irregular-land-with-detached-island.png)
- A headless full PlayMode run exposed the Owl crop assertion's dependency on
  a graphics device (133 passed, 1 failed, 7 skipped). The test now checks the mapping headlessly and the crop
  when graphics are available. The focused headless and graphical reruns both
  passed 1/1. The full PlayMode suite was not rerun after this correction.
  [Headless](../../artifacts/unity-tests-20261221-153110/PlayMode-results.xml)
  · [Graphics](../../artifacts/visual-evidence-20261221-153640/PlayMode-results.xml)

## Risks and incomplete work

- [WTR-01](https://trello.com/c/AhPFXox7)'s procedural-water prototype was
  absent from the checkout and inspected Git refs. The river generator,
  gameplay shoreline integration, and river continuity checks remain open.
- The current water transition tests cover the existing shaped-map gaps.
  They do not establish procedural river continuity or final art quality.

## Next useful step

Locate the WTR-01 prototype or establish its implementation source. Verify
bounded island presets, valid wrapped river continuity, land passability,
shoreline behavior and deterministic replay during integration. Keep the
VS-A1 review open until the remaining water continuity evidence is available.
