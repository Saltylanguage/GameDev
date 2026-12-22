# WTR-01 procedural water proof

[Working state](../WORKING_STATE.md) | Status: in-progress

- Handoff schema: 1
- Handoff ID: 2026-12-21-1844-codex-wtr-01-procedural-water-proof
- Owner: Codex
- Branch: BevBranch
- Baseline commit: c6a19d86
- Date: 2026-12-21
- Supersedes: none

## Summary

The first [WTR-01](https://trello.com/c/AhPFXox7) proof adds opt-in, seeded
water to scenario boards. Authors can choose a pond, lake, river, or bounded
island and preview the result in the Editor. The normal Main Menu route has
been checked with temporary Forest Edge variants. Production defaults remain
unchanged.

## Changes

- Generate water and cardinal shore before placing species. Water blocks
  movement, while shore is passable and provides drinking access.
- Validate rivers against the scenario's actual playable cells and seam
  connections. Reject a layout and seed that cut the channel.
- Add scenario settings and **Salty Game → Simulation → Procedural Water
  Preview** with a seed field, reroll, and population-fit warning.
- Preserve settings in ruleset fingerprints, checkpoint replay, and portable
  JSON. Add water rendering, cell inspection, and tests.

## Decisions and assumptions

- Follow the [VS-A1 decision](2026-12-21-1524-codex-vs-a1-scenario-owned-water-topology.md)
  for scenario-owned wrapping. Island presets require bounded scenarios.
- The water preset is disabled by default. The proof uses the existing water
  atlas and the existing grass family for shore.
- The working tree already contained VS-A7, VS-A1, Owl art, and design-document
  changes. Those remain local and were preserved. No commit or push was made.

## Validation

- [Focused procedural-water EditMode checks](../../artifacts/unity-tests-20261221-185906/EditMode-results.xml)
  passed 15/15, including shaped river rejection, wrapped continuity, and
  drinking at a remapped seam.
- [Graphical Main Menu checks](../../artifacts/visual-evidence-20261221-190853/PlayMode-results.xml)
  passed 2/2 at 1920×1080. The captures show the
  [wrapped river](../../artifacts/visual-evidence-20261221-190853/procedural-river.png)
  and [bounded island](../../artifacts/visual-evidence-20261221-190853/procedural-island.png).
- The final clean suites passed [942 EditMode](../../artifacts/unity-tests-20261221-185931/EditMode-results.xml)
  and [136 PlayMode](../../artifacts/unity-tests-20261221-185931/PlayMode-results.xml)
  checks with zero failures. One EditMode and seven PlayMode checks were skipped.
- The standalone CellSim Batch self-test passed, including procedural-water
  JSON and seeded-map round trips.

## Risks and incomplete work

- Player-facing start controls for choosing or rerolling water remain open.
- Shore uses the grass visual family. Distinct shore art and final transition
  review remain open. The captures show the current appearance.
- The [authoring guide](../PROCEDURAL_WATER_DESIGN.md) describes current scope.
  The WTR-01 card has not been moved or updated.

## Next useful step

Add the player-facing start controls to the existing launch flow, then review
shore art and verify the chosen production scenario with the same seed.
