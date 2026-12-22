# WTR-01 continuous coast

[Working state](../WORKING_STATE.md) | Status: awaiting visual approval

- Handoff schema: 1
- Handoff ID: 2026-12-22-wtr-01-continuous-coast
- Owner: Codex
- Branch: BevBranch
- Baseline commit: e21db141
- Date: 2026-12-22
- Supersedes: [shore refinement](2026-12-22-wtr-01-shore-refinement.md)

## Decision

The shoreline must connect around the water. Rivers, ponds and lakes use one
complete land-cell band. The outer ocean uses two where the landmass has an
interior. Narrow landmasses retain one band to leave room for plants. Diagonal
neighbors close corners. A shaped scenario receives its outer coast even without
a water preset.

## Implementation

- Classify ocean by water connected to the physical board boundary through
  non-playable space or the island preset. A generated river remains inland
  when it reaches a map edge. Enclosed non-playable holes receive a narrow band.
- Apply the shore to playable land using topology-aware neighbors. The second
  ocean band is walkable. Drinking requires adjacent water, including diagonal
  contact. Plants remain excluded from shore.
- Preserve shore terrain under starting creatures. Version 3 changes the
  procedural-water and shaped-map ruleset fingerprints.
- Allow natural shrub flourishes and habitat cover on shore so Forest Edge
  retains cover near water.
- Update the art preview helper to show continuous inland and ocean bands.

## Validation

The full Unity suites passed 960 EditMode and 139 PlayMode tests with zero
failures and 1 and 7 skipped. The graphical Planner checks passed 2/2 at
1920×1080. The river and island boards were inspected. The portable batch
self-test also passed.

The changed starting terrain shifts Forest Edge seed 10100's first Rest Stop
from 25 to 27 FD. The Second Wind Buy and Pass tests use seed 10103, with a
27 FD opening and a refund at tick 637. The natural-extinction test uses seed
10109 and ends at tick 168. The trinket price test skips the population refresh
to keep its affordability checks independent of placement capacity.

[EditMode results](../../artifacts/unity-tests-20261222-131421/EditMode-results.xml) ·
[PlayMode results](../../artifacts/unity-tests-20261222-134645/PlayMode-results.xml) ·
[Graphical results](../../artifacts/visual-evidence-20261222-135251/PlayMode-results.xml) ·
[River](../../artifacts/visual-evidence-20261222-135251/shore-board-river.png) ·
[Island](../../artifacts/visual-evidence-20261222-135251/shore-board-island.png)

## Review

Review the continuous outer coast and narrower river band at play scale.
Changes remain local and uncommitted on BevBranch.
