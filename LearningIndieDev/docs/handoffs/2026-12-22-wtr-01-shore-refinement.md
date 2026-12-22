# WTR-01 shoreline refinement

[Working state](../WORKING_STATE.md) | Status: awaiting visual approval

- Handoff schema: 1
- Handoff ID: 2026-12-22-wtr-01-shore-refinement
- Owner: Codex
- Branch: BevBranch
- Baseline commit: e21db141
- Date: 2026-12-22
- Supersedes: [first shore art pass](2026-12-22-1214-codex-wtr-01-recovered-sand-shore-art.md)

## Changes

- Soften the recovered sand palette across the 47 shore overlays, retaining
  its texture and shared-vertex shape contract.
- Add small seeded variations to basin contours and river banks. Add sparse
  water-edge highlights to the existing 15 water sprites while preserving
  their alpha and outer four pixels.
- Select roughly 75% of water-facing land cells for beach in seeded stretches.
  Remaining cells stay grass and still permit drinking beside water. A
  continuous beach has a minimum width of one board cell.
- Update the LibreSprite sheet and preserve original water sprites under
  `tools/ArtSources/WaterBase`. The prior art pass is in
  `artifacts/shore-refinement-20261222/before` for comparison.
- Increment the procedural-water generator version to 2. Procedural-water
  ruleset fingerprints change with the generation algorithm.

## Validation

The shore and water generators completed. The water sprites retained their
alpha and outer four pixels. The LibreSprite sheet round-tripped all 47 shore
tiles with zero visible pixel differences. The portable simulation self-test
passed.

The clean Unity suites passed 956 EditMode tests with 1 skipped and 139
PlayMode tests with 7 skipped, with zero failures. The graphical planner
checks passed 2/2 at 1920×1080.

- [EditMode results](../../artifacts/unity-tests-20261222-124240/EditMode-results.xml)
- [PlayMode results](../../artifacts/unity-tests-20261222-124240/PlayMode-results.xml)
- [Graphical results](../../artifacts/visual-evidence-20261222-125215/PlayMode-results.xml)
- [River board](../../artifacts/visual-evidence-20261222-125215/shore-board-river.png)
- [Island board](../../artifacts/visual-evidence-20261222-125215/shore-board-island.png)

## Review

Inspect the river and bounded island at play scale. Decide whether the beach
coverage, sand tone, and water edges read well. The work remains local and
uncommitted on BevBranch.
