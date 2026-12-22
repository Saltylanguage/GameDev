# WTR-01 recovered sand shore art

[Working state](../WORKING_STATE.md) | Status: ready-for-review

- Handoff schema: 1
- Handoff ID: 2026-12-22-1214-codex-wtr-01-recovered-sand-shore-art
- Owner: Codex
- Branch: BevBranch
- Baseline commit: e21db141
- Date: 2026-12-22
- Supersedes: none

## Summary

The first [WTR-01](https://trello.com/c/AhPFXox7) shore pass uses the recovered
Desert sand texture to distinguish passable drinking shore from grass and water.
The live board renders the sand between the grass and water layers.

## Changes

- Preserve the original `Desert_Full` source outside the packed atlas.
- Generate 47 transparent 64px shore overlays from the current Grass shapes
  and the recovered sand texture. The authoring script can reproduce the files.
- Add shore vertex masks to the board snapshot and load the packed overlays
  through the existing Noesis terrain atlas. The grass base remains visible
  when shore sprites are unavailable.
- Add tile-contract, shared-edge, and resolver checks, and capture river and
  bounded-island boards in graphical PlayMode.

## Decisions and assumptions

- The historical 128px Desert masks use transparency and predate the current
  shared-vertex contract. The recovered full sand texture supplies the material.
- Shore changes presentation only. The simulation keeps its existing movement
  and drinking rules. The separate Desert biome remains optional.

## Validation

- Focused terrain EditMode checks passed 24/24.
  [Results](../../artifacts/unity-tests-20261222-120821/EditMode-results.xml)
- Three graphical planner checks passed at 1920×1080. The river and island
  boards were inspected. [Results](../../artifacts/visual-evidence-20261222-121200/PlayMode-results.xml) ·
  [River](../../artifacts/visual-evidence-20261222-121200/shore-board-river.png) ·
  [Island](../../artifacts/visual-evidence-20261222-121200/shore-board-island.png)
- Regenerating all 47 tiles produced identical file hashes. The portable
  Batch self-test passed.
- Full clean Unity suites passed 950 EditMode and 139 PlayMode tests with zero
  failures, and 1 and 7 skipped respectively.
  [EditMode](../../artifacts/unity-tests-20261222-121323/EditMode-results.xml) ·
  [PlayMode](../../artifacts/unity-tests-20261222-121323/PlayMode-results.xml)

## Risks and incomplete work

- Final human visual approval and any palette adjustments remain open. The
  first pass uses a bright sand palette from the recovered source.
- LibreSprite 1.3 was verified at `E:\LibreSprite\libresprite.exe`. An editable
  sheet, PNG preview, and portable manifest are in `tools/ArtSources/Shore`.
  The export/import helper round-tripped all 47 tiles with zero visible pixel
  differences. Manual edits should preserve the shared edges and be followed
  by the terrain and graphical checks.

## Next useful step

Review the shore at normal play scale and adjust the source palette or transition
art if needed. Keep scenario defaults unchanged until the visual review is complete.
